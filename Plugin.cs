using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace FortressFixes
{
    [BepInPlugin("com.github.xm4s.thefortressfixes", "The Fortress Fixes", "1.0.0")]
    public class Plugin : BaseUnityPlugin
    {
        internal static ManualLogSource Log;
        internal static bool Balance;

        private void Awake()
        {
            Log = Logger;
            Balance = Config.Bind("General", "BalanceChanges", true,
                "Design changes: class dice and stats, dice luck, companions, fey key, poison, drops, special powers and special bar. " +
                "false keeps the original game's rules with the bug fixes only. Read when the game starts.").Value;
            var harmony = new Harmony("com.github.xm4s.thefortressfixes");
            foreach (Type t in AccessTools.GetTypesFromAssembly(typeof(Plugin).Assembly))
                if (Active(t)) harmony.CreateClassProcessor(t).Patch();
            if (Balance) ClassBalance.Apply();
            Log.LogInfo($"The Fortress Fixes loaded, balance changes {(Balance ? "on" : "off")}, {harmony.GetPatchedMethods().Count()} methods patched");
        }

        // [Balance] patches run only with the balance changes on, [Original] ones only with them off.
        // A nested patch class follows the classes it sits in.
        static bool Active(Type t)
        {
            for (; t != null; t = t.DeclaringType)
                if ((t.IsDefined(typeof(BalanceAttribute), false) && !Balance) || (t.IsDefined(typeof(OriginalAttribute), false) && Balance))
                    return false;
            return true;
        }
    }

    [AttributeUsage(AttributeTargets.Class)]
    sealed class BalanceAttribute : Attribute { }

    [AttributeUsage(AttributeTargets.Class)]
    sealed class OriginalAttribute : Attribute { }

    // Class balance: each family (red warriors, blue mages, green thieves) follows the same dice,
    // health die and dodge/crit progression across tiers 1-3 (class ids 0-2, 3-5, 6-8).
    static class ClassBalance
    {
        static List<ClassData> classes; // keeps the edited assets loaded across scene changes

        static readonly int[] D8Strong = { 4, 3, 2, 1, 1, 1 }, D8Normal = { 3, 3, 2, 1, 1, 1 },
            D6Strong = { 3, 2, 1, 1 }, D6Normal = { 2, 2, 1, 1 }, D4 = { 2, 1 }, D4Strong = { 3, 2 };

        // Per tier: primary colour, secondary (the d6 at tier 1), tertiary (the d4 at tier 1).
        // Tier 3 keeps the game's original colour swap: the big die moves to the tertiary colour.
        static readonly int[][][] Dice =
        {
            new[] { D8Strong, D6Normal, D4 },
            new[] { D8Strong, D6Strong, D6Normal },
            new[] { D8Strong, D4Strong, D8Normal },
        };
        static readonly int[] HealthDie = { 10, 8, 6 }; // rolled twice, see TwoDiceHeal
        static readonly (int dodge, int crit)[,] Stats =
        {
            { (10, 10), (6, 14), (14, 6) },
            { (12, 12), (8, 16), (16, 8) },
            { (16, 16), (12, 20), (20, 12) },
        };

        static (DICETYPE primary, DICETYPE secondary, DICETYPE tertiary, int column) Family(CLASSTYPE t) =>
            t == CLASSTYPE.WARRIOR ? (DICETYPE.STRENGTH, DICETYPE.MANA, DICETYPE.AGILITY, 0)
            : t == CLASSTYPE.MAGE ? (DICETYPE.MANA, DICETYPE.AGILITY, DICETYPE.STRENGTH, 1)
            : (DICETYPE.AGILITY, DICETYPE.STRENGTH, DICETYPE.MANA, 2);

        internal static void Apply()
        {
            classes = Resources.LoadAll<ClassData>("PlayerClass").ToList();
            // Sprites and icons depend on die colour and size: take them from a class that already has that die.
            var dieLooks = new Dictionary<(DICETYPE, int), Dice>();
            var iconLooks = new Dictionary<(DICETYPE, int), Sprite>();
            foreach (ClassData c in classes)
                foreach (Dice d in c.dices)
                {
                    dieLooks[(d.type, d.faces.Length)] = d;
                    foreach (ClassData.DiceIcons icon in c.diceIcons.Where(i => i.dicetype == d.type))
                        iconLooks[(d.type, d.faces.Length)] = icon.diceIcons;
                }

            foreach (ClassData c in classes)
            {
                int tier = c.id / 3;
                var (primary, secondary, tertiary, column) = Family(c.type);
                var faces = new Dictionary<DICETYPE, int[]>
                {
                    [primary] = Dice[tier][0], [secondary] = Dice[tier][1], [tertiary] = Dice[tier][2],
                };
                foreach (Dice d in c.dices)
                {
                    if (!faces.TryGetValue(d.type, out int[] hits)) continue;
                    int size = hits.Length + 2;
                    Dice look = dieLooks[(d.type, size)];
                    d.faces = hits.Select(v => new Dice.Face { type = FACETYPE.HIT, value = v })
                        .Append(new Dice.Face { type = FACETYPE.SHIELD, value = 1 })
                        .Append(new Dice.Face { type = FACETYPE.MISS, value = 0 })
                        .ToArray();
                    d.numFace = size;
                    d.sprite = look.sprite;
                    d.selectedSprite = look.selectedSprite;
                    d.criticalSprite = look.criticalSprite;
                    d.disabledSprite = look.disabledSprite;
                    d.shieldSprite = look.shieldSprite;
                    d.animator = look.animator;
                    for (int i = 0; i < c.diceIcons.Length; i++)
                        if (c.diceIcons[i].dicetype == d.type)
                            c.diceIcons[i].diceIcons = iconLooks[(d.type, size)];
                }
                c.healthDice = HealthDie[tier];
                (c.dodge, c.critical) = Stats[tier, column];
                Plugin.Log.LogInfo($"{c.name}: dice {string.Join(" ", c.dices.Select(d => $"{d.type} d{d.faces.Length}"))}, health 2d{c.healthDice}, dodge {c.dodge}, crit {c.critical}");
            }
        }
    }

    // After a boss the health die is rolled twice and summed (2d10 / 2d8 / 2d6). The game skipped
    // the roll for a d20 and gave full health; with healthDice now at most 10 that branch never runs.
    [Balance]
    [HarmonyPatch]
    static class TwoDiceHeal
    {
        static IEnumerable<MethodBase> TargetMethods() => new[]
        {
            AccessTools.Method(typeof(BossRoom1), nameof(BossRoom1.NextRoom)),
            AccessTools.Method(typeof(LichRoom), nameof(LichRoom.NextRoom)),
        };

        static readonly MethodInfo next = AccessTools.Method(typeof(System.Random), nameof(System.Random.Next), new[] { typeof(int), typeof(int) });

        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code) =>
            code.MethodReplacer(next, AccessTools.Method(typeof(TwoDiceHeal), nameof(Roll)));

        // The health die roll after a boss marks the passage to the next floor: it also cures poison and
        // resets dice luck.
        static int Roll(System.Random random, int min, int maxExclusive)
        {
            FightController fc = FightController.instance;
            if (fc.player.poisonTurn > 0)
            {
                fc.player.poisonTurn = 0;
                fc.poisonEnd?.Invoke();
            }
            DiceLuck.Reset();
            int a = random.Next(min, maxExclusive), b = random.Next(min, maxExclusive);
            int before = fc.player.currentHealth;
            Plugin.Log.LogInfo($"Health die: 2d{maxExclusive - 1} = {a} + {b} = {a + b}, health {before} -> {Math.Min(20, before + a + b)}");
            return a + b;
        }
    }

    // Poisoning enemies drew the duration with an exclusive upper bound: maxPoisonTurn 4 gave 1-3 turns.
    [HarmonyPatch]
    static class PoisonDurationInclusive
    {
        static IEnumerable<MethodBase> TargetMethods() => new[]
        {
            AccessTools.Method(typeof(SoulDrainAndPoison), nameof(SoulDrainAndPoison.SpecialAttack)),
            AccessTools.Method(typeof(InfectedEggSac), nameof(InfectedEggSac.SpecialAttack)),
            AccessTools.Method(typeof(BossMistressOfTheAbyss), nameof(BossMistressOfTheAbyss.SpecialAttack)),
        };

        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code)
        {
            foreach (CodeInstruction i in code)
            {
                yield return i;
                if (i.opcode == System.Reflection.Emit.OpCodes.Ldfld && i.operand is FieldInfo f && f.Name == "maxPoisonTurn")
                {
                    yield return new CodeInstruction(System.Reflection.Emit.OpCodes.Ldc_I4_1);
                    yield return new CodeInstruction(System.Reflection.Emit.OpCodes.Add);
                }
            }
        }
    }

    // The health die tooltip (text 270, "restore 1 to {0} Health") reads Player.healthDice, which
    // only feeds this tooltip: show the 2dN range, 2 to 2N.
    [Balance]
    [HarmonyPatch(typeof(Player), nameof(Player.SetPlayer))]
    static class HealthDieTooltipValue
    {
        static void Postfix(Player __instance) => __instance.healthDice = 2 * __instance.data.healthDice;
    }

    [Balance]
    [HarmonyPatch(typeof(LocalizationManager), nameof(LocalizationManager.GetText))]
    static class HealthDieTooltipText
    {
        // Every language has a single "1" in this text: the lower bound of the range.
        static void Postfix(int id, ref string __result)
        {
            if (id == 270 && __result != null) __result = __result.Replace("1", "2");
        }
    }

    // The game rebuilds the dice from the class's base faces in the goblin room and when a companion
    // changes the dice count, wiping item bonuses; removing the item then pushes faces below base.
    [HarmonyPatch(typeof(FightController), nameof(FightController.SetDiceInGame))]
    static class KeepDiceFaces
    {
        internal static Dictionary<Dice, List<Dice.Face>> saved;
        internal static bool newRun;

        static void Prefix(FightController __instance)
        {
            if (newRun)
            {
                newRun = false;
                saved = null;
                return;
            }
            saved = new Dictionary<Dice, List<Dice.Face>>();
            foreach (DiceScript d in __instance.dicesInGame)
                if (d != null && d.dice != null && !saved.ContainsKey(d.dice))
                    saved[d.dice] = new List<Dice.Face>(d.faces);
        }

        static void Postfix() => saved = null;
    }

    [HarmonyPatch(typeof(DiceScript), nameof(DiceScript.SetDice))]
    static class RestoreDiceFaces
    {
        static void Postfix(DiceScript __instance, Dice d)
        {
            if (KeepDiceFaces.saved != null && KeepDiceFaces.saved.TryGetValue(d, out List<Dice.Face> faces))
            {
                __instance.faces.Clear();
                __instance.faces.AddRange(faces);
            }
        }
    }

    // Shard of Sun adds its die at 5 health or less and removes it above 5, but checks only at the end of
    // the enemy turn: healed between fights, the die stayed for the first roll of the next fight.
    // SetDiceInGame prepares the dice and starts that roll.
    [HarmonyPatch(typeof(FightController), nameof(FightController.SetDiceInGame))]
    static class ShardOfSunLeavesWhenHealed
    {
        static readonly AccessTools.FieldRef<ShardOfSun, bool> used = AccessTools.FieldRefAccess<ShardOfSun, bool>("used");

        static void Prefix(FightController __instance)
        {
            if (__instance.player.currentHealth <= 5) return;
            foreach (GameObject item in Inventory.instance.GetInventory().ToList())
                if (item != null && item.GetComponent<ShardOfSun>() is ShardOfSun shard && used(shard))
                    shard.AttackEffect(); // above 5 health it removes the die
        }
    }

    // SetPlayer resets the dice for a new run or a loaded save: faces must start from base there.
    [HarmonyPatch(typeof(Player), nameof(Player.SetPlayer))]
    static class FreshDiceOnNewRun
    {
        static void Prefix() => KeepDiceFaces.newRun = true;
    }

    // After two shields in a row the auto-reroll accepts only a HIT face, so a die without HIT faces
    // (Cane Torturato, Prigioniero Derelitto) recurses until the stack overflows. Such dice drop the
    // shield limit and keep the "no two empty rolls in a row" rule, like the attack companions.
    [HarmonyPatch(typeof(DiceScript), nameof(DiceScript.LancioDado))]
    static class NoEndlessReroll
    {
        static readonly AccessTools.FieldRef<DiceScript, int> shieldStreak = AccessTools.FieldRefAccess<DiceScript, int>("seriesOdShield");
        static readonly AccessTools.FieldRef<DiceScript, int> emptyStreak = AccessTools.FieldRefAccess<DiceScript, int>("seriesOfEmpty");

        static void Prefix(DiceScript __instance)
        {
            if (__instance.faces.Any(f => f.type == FACETYPE.HIT)) return;
            shieldStreak(__instance) = 0;
            if (!__instance.faces.Any(f => f.type == FACETYPE.SHIELD)) emptyStreak(__instance) = 0;
        }
    }

    // A companion can sacrifice itself only against a lethal hit, with a 50% chance, and then blocks it
    // completely. The game sacrificed it at random (10% below 10 health) and still applied the hit.
    [Balance]
    [HarmonyPatch(typeof(CompanionItemBase), nameof(CompanionItemBase.DefenseEffect))]
    static class NoRandomSacrifice
    {
        static bool Prefix() => false;
    }

    // Enemy.Attack runs only for normal attacks that dodge, shield dice and shield items did not stop.
    [Balance]
    [HarmonyPatch(typeof(Enemy), nameof(Enemy.Attack))]
    static class CompanionBlocksLethalHit
    {
        const int SacrificeChance = 50;
        static readonly AccessTools.FieldRef<PhoenixPaw, bool> phoenixUsed = AccessTools.FieldRefAccess<PhoenixPaw, bool>("transformed");
        static readonly MethodInfo beforeSacrifice = AccessTools.Method(typeof(CompanionItemBase), "OnBeforeSacrifice");
        static readonly MethodInfo sacrifice = AccessTools.Method(typeof(CompanionItemBase), "SacrificeCompanion");

        static bool Prefix(Enemy __instance)
        {
            Player player = FightController.instance.player;
            if (player.currentHealth - __instance.damage > 0) return true;
            List<GameObject> inventory = Inventory.instance.GetInventory();
            if (inventory.Any(g => g != null && g.GetComponent<PhoenixPaw>() is PhoenixPaw paw && !phoenixUsed(paw))) return true;
            // Each companion in turn rolls its chance until one sacrifices itself.
            CompanionItemBase companion = inventory.Where(g => g != null).Select(g => g.GetComponent<CompanionItemBase>())
                .Where(c => c != null).ToList()
                .FirstOrDefault(c => UnityEngine.Random.Range(0, 100) < SacrificeChance);
            if (companion == null) return true;
            beforeSacrifice.Invoke(companion, null);
            sacrifice.Invoke(companion, null);
            AudioManager.instance.Play("Scudo");
            return false;
        }
    }

    // Dice luck: every roll of a class die moves luck by 1.5 - face value (empty counts 0, shield is
    // neutral), which keeps it about neutral on average. It carries over between fights until a room
    // turns out lucky or unlucky, survives save/quit, and starts at 0 each run. Companion and relic
    // dice do not count. The game reset it at the end of every fight, before the next room used it.
    // Kept in half points; Player.diceRollLuck holds the whole part for the game's own readers.
    static class DiceLuck
    {
        const string PrefsKey = "FortressFixes.DiceLuckHalfPoints";
        [ThreadStatic] static int rollDepth;
        static int halfPoints;
        static readonly MethodInfo spawnLuckBalls = AccessTools.Method(typeof(LuckManager), "SpawnLuckBalls");

        internal static float Value(Player p) => p.itemLuck + halfPoints / 2f;

        internal static void Reset() => Set(0);

        internal static int HalfPoints { get => halfPoints; set => Set(value); }

        static void Set(int value)
        {
            halfPoints = value;
            FightController fc = FightController.instance;
            if (fc?.player == null) return;
            fc.player.diceRollLuck = halfPoints / 2;
            fc.onLuckChange?.Invoke();
        }

        // The original calls (-2 on the max face, +2 on empty) are replaced by the formula.
        [Balance]
        [HarmonyPatch(typeof(LuckManager), nameof(LuckManager.AddDiceLuck))]
        static class NoOriginalDiceLuck
        {
            static bool Prefix() => false;
        }

        // LancioDado rerolls itself recursively: score only the face the outermost call ends on.
        [Balance]
        [HarmonyPatch(typeof(DiceScript), nameof(DiceScript.LancioDado))]
        static class ScoreRoll
        {
            static void Prefix() => rollDepth++;

            static void Finalizer(DiceScript __instance, Exception __exception)
            {
                if (--rollDepth > 0 || __exception != null) return;
                // In the goblin room the dice animation fires LancioDado by itself; the roulette makes its own roll.
                if (GameManager.instance.actualRoom is GoblinRoom) return;
                Player player = FightController.instance?.player;
                if (player == null || LuckManager.instance == null || !player.data.dices.Contains(__instance.dice)) return;
                Dice.Face face = __instance.selectedFace;
                int delta = face.type == FACETYPE.HIT ? 3 - 2 * face.value : face.type == FACETYPE.MISS ? 3 : 0;
                if (delta == 0) return;
                Set(halfPoints + delta);
                int balls = Math.Sign(delta) * ((Math.Abs(delta) + 1) / 2); // 0.5 -> 1 ball, 1.5 -> 2, 2.5 -> 3
                spawnLuckBalls.Invoke(LuckManager.instance, new object[] { balls, __instance.transform });
            }
        }

        // OnCombatEnd zeroes Player.diceRollLuck: put the carried value back.
        [Balance]
        [HarmonyPatch(typeof(LuckManager), nameof(LuckManager.OnCombatEnd))]
        static class KeepAfterFight
        {
            static void Postfix() => Set(halfPoints);
        }

        // Room luck roll: d100, 1-5 unlucky and 96-100 lucky whatever the luck (like 1 and 20 on a d20);
        // otherwise d100 + luck, unlucky at 5 or less, lucky at 96 or more. A lucky or unlucky room
        // spends the accumulated dice luck. A room rebuilt on Continue keeps its saved luck state with
        // either rules; with the balance changes off the game rolls, then its dice luck starts again from 0.
        [HarmonyPatch(typeof(LuckManager), nameof(LuckManager.OnCombatStart))]
        static class RoomRoll
        {
            static readonly AccessTools.FieldRef<LuckManager, bool> combatActive = AccessTools.FieldRefAccess<LuckManager, bool>("combatActive");
            static readonly MethodInfo lucky = AccessTools.Method(typeof(LuckManager), "ActivateLuckyRoom");
            static readonly MethodInfo unlucky = AccessTools.Method(typeof(LuckManager), "ActivateUnluckyRoom");
            static readonly MethodInfo setState = AccessTools.PropertySetter(typeof(LuckManager), nameof(LuckManager.CurrentRoomState));

            static bool Prefix(LuckManager __instance, out bool __state)
            {
                __state = !combatActive(__instance); // this call decides the room
                if (!__state) return false;
                if (RunState.forcedRoomLuck is LuckManager.RoomLuckState forced)
                {
                    combatActive(__instance) = true;
                    RunState.forcedRoomLuck = null;
                    if (forced == LuckManager.RoomLuckState.Lucky) lucky.Invoke(__instance, null);
                    else if (forced == LuckManager.RoomLuckState.Unlucky) unlucky.Invoke(__instance, null);
                    else setState.Invoke(__instance, new object[] { LuckManager.RoomLuckState.None });
                    return false;
                }
                if (!Plugin.Balance) return true;
                combatActive(__instance) = true;
                float luck = Value(FightController.instance.player);
                int roll = UnityEngine.Random.Range(1, 101);
                float total = roll + luck;
                bool isUnlucky = roll <= 5 || (roll < 96 && total <= 5);
                bool isLucky = !isUnlucky && (roll >= 96 || total >= 96);
                Plugin.Log.LogInfo($"Room luck: d100 {roll} + luck {luck} = {total} -> {(isLucky ? "lucky" : isUnlucky ? "unlucky" : "neutral")}");
                if (!isLucky && !isUnlucky)
                {
                    setState.Invoke(__instance, new object[] { LuckManager.RoomLuckState.None });
                    return false;
                }
                (isLucky ? lucky : unlucky).Invoke(__instance, null);
                Set(0);
                return false;
            }

            static void Postfix(bool __state)
            {
                Player player = FightController.instance?.player;
                if (!__state || Plugin.Balance || player == null) return;
                player.diceRollLuck = 0;
                FightController.instance.onLuckChange?.Invoke();
            }
        }

        // Luck tooltip (text 331, "Luck: {0}"): the value rounded to a whole number, halves away from zero
        // (-19.5 shows -20). The room roll keeps the exact value.
        [Balance]
        [HarmonyPatch(typeof(LocalizationManager), nameof(LocalizationManager.GetText))]
        static class Tooltip
        {
            static void Postfix(int id, ref string __result)
            {
                Player player = FightController.instance?.player;
                if (id != 331 || __result == null || player == null) return;
                int shown = (int)Math.Round(Value(player), MidpointRounding.AwayFromZero);
                __result = __result.Replace("{0}", shown.ToString());
            }
        }

        [Balance]
        [HarmonyPatch(typeof(GameManager), nameof(GameManager.SaveGame))]
        static class Save
        {
            static void Postfix()
            {
                PlayerPrefs.SetInt(PrefsKey, halfPoints);
                PlayerPrefs.Save();
            }
        }

        // SetPlayer zeroes dice luck: that is the new-run reset. When it runs inside a save load, restore it.
        [Balance]
        [HarmonyPatch(typeof(Player), nameof(Player.SetPlayer))]
        static class NewRunOrLoad
        {
            static void Postfix() => Set(SaveSystem.IsLoading ? PlayerPrefs.GetInt(PrefsKey, 0) : 0);
        }
    }

    // Critical hits. The chance is exactly the crit value (the game used crit + 1). The crit comes after
    // the normal hit and removes, in order of preference: a pip of the die's colour from the same enemy,
    // a random pip from the same enemy, a pip of the die's colour from an adjacent enemy, a random pip
    // from an adjacent enemy. The game picked a random enemy and lost the crit if it had no pip of that colour.
    // With the balance changes off the crit keeps the game's random target, among the enemies with a pip of
    // the die's colour, or a random pip of a random enemy when none has one.
    [HarmonyPatch(typeof(Enemy), nameof(Enemy.OnMouse))]
    static class Crit
    {
        static bool Prefix(Enemy __instance, bool crit)
        {
            if (crit) return true;
            FightController fc = FightController.instance;
            DiceScript die = FightController.diceSelected;
            if (die == null || FightController.damageToDeal <= 0) return false;
            DICETYPE colour = die.dice.type;
            if (!__instance.currentHealth.Any(p => colour == DICETYPE.ALL || p.type == colour)) return false;
            bool isCrit = UnityEngine.Random.Range(0, 100) < fc.player.currentCritical;
            __instance.TakeDamage(die.dice);
            die.DoDamage();
            FightController.damageToDeal--;
            if (isCrit) ApplyCrit(fc, __instance, colour);
            return false;
        }

        static bool Alive(FightController fc, Enemy e) => e != null && fc.enemiesInFight.Contains(e.gameObject) && e.currentHealth.Count > 0;

        static bool HasColour(Enemy e, DICETYPE colour) => colour == DICETYPE.ALL || e.currentHealth.Any(p => p.type == colour);

        static int Spot(FightController fc, Enemy e) => Array.IndexOf(fc.enemySpot, e.transform.parent?.gameObject);

        static void ApplyCrit(FightController fc, Enemy target, DICETYPE colour)
        {
            if (!Plugin.Balance)
            {
                List<Enemy> alive = fc.enemiesInFight.Select(g => g.GetComponent<Enemy>()).Where(e => Alive(fc, e)).ToList();
                if (alive.Count == 0) return;
                List<Enemy> withColour = alive.Where(e => HasColour(e, colour)).ToList();
                if (withColour.Count > 0) RemovePip(fc, withColour[UnityEngine.Random.Range(0, withColour.Count)], colour);
                else RemovePip(fc, alive[UnityEngine.Random.Range(0, alive.Count)], DICETYPE.ALL);
                return;
            }
            if (Alive(fc, target))
            {
                RemovePip(fc, target, HasColour(target, colour) ? colour : DICETYPE.ALL);
                return;
            }
            // Nearest living enemy on each side of the target's spot.
            int spot = Spot(fc, target);
            List<Enemy> living = fc.enemiesInFight.Select(g => g.GetComponent<Enemy>()).Where(e => Alive(fc, e) && e != target).ToList();
            Enemy left = living.Where(e => Spot(fc, e) < spot).OrderByDescending(e => Spot(fc, e)).FirstOrDefault();
            Enemy right = living.Where(e => Spot(fc, e) > spot).OrderBy(e => Spot(fc, e)).FirstOrDefault();
            List<Enemy> adjacent = new[] { left, right }.Where(e => e != null).ToList();
            if (adjacent.Count == 0) return;
            List<Enemy> sameColour = adjacent.Where(e => HasColour(e, colour)).ToList();
            if (sameColour.Count > 0) RemovePip(fc, sameColour[UnityEngine.Random.Range(0, sameColour.Count)], colour);
            else RemovePip(fc, adjacent[UnityEngine.Random.Range(0, adjacent.Count)], DICETYPE.ALL);
        }

        // DICETYPE.ALL = any pip, chosen at random.
        static void RemovePip(FightController fc, Enemy e, DICETYPE colour)
        {
            List<Dice> pips = e.currentHealth.Where(p => colour == DICETYPE.ALL || p.type == colour).ToList();
            Dice pip = pips[UnityEngine.Random.Range(0, pips.Count)];
            UnityEngine.Object.Instantiate(fc.critText, e.GetComponentInChildren<Canvas>().transform);
            e.TakeDamage(new Dice { type = pip.type });
        }
    }

    // Lucky rooms double dodge and crit, unlucky rooms halve them (rounded down), instead of the fixed
    // +10/+15 and -5/-10. The glory bonus and penalty stay as they are.
    [Balance]
    static class RoomLuckEffects
    {
        static int extraDodge, extraCrit;

        static void Adjust(int dodge, int crit)
        {
            FightController.instance.ChangeDodge(dodge);
            FightController.instance.ChangeCrit(crit);
            extraDodge += dodge;
            extraCrit += crit;
        }

        [HarmonyPatch(typeof(LuckManager), "ActivateLuckyRoom")]
        static class Lucky
        {
            static void Prefix(out (int dodge, int crit) __state) =>
                __state = (FightController.instance.player.currentDodge, FightController.instance.player.currentCritical);

            static void Postfix(LuckManager __instance, (int dodge, int crit) __state) =>
                Adjust(__state.dodge - __instance.luckyDodgeBonus, __state.crit - __instance.luckyCritBonus);
        }

        [HarmonyPatch(typeof(LuckManager), "ActivateUnluckyRoom")]
        static class Unlucky
        {
            static void Prefix(out (int dodge, int crit) __state) =>
                __state = (FightController.instance.player.currentDodge, FightController.instance.player.currentCritical);

            // After the game's -penalty the value is before - penalty; the target is before / 2.
            static void Postfix(LuckManager __instance, (int dodge, int crit) __state) =>
                Adjust(__state.dodge / 2 - __state.dodge + __instance.unluckyDodgePenalty,
                       __state.crit / 2 - __state.crit + __instance.unluckyCritPenalty);
        }

        // Dying or quitting in a lucky/unlucky room skips OnCombatEnd; the scene reload resets the player,
        // so the pending adjustment must not leak into the next run.
        [HarmonyPatch(typeof(Player), nameof(Player.SetPlayer))]
        static class NewRun
        {
            static void Prefix() => extraDodge = extraCrit = 0;
        }

        [HarmonyPatch(typeof(LuckManager), "RemoveCurrentRoomEffects")]
        static class Remove
        {
            static void Prefix()
            {
                if (extraDodge == 0 && extraCrit == 0) return;
                FightController.instance.ChangeDodge(-extraDodge);
                FightController.instance.ChangeCrit(-extraCrit);
                extraDodge = extraCrit = 0;
            }
        }
    }

    // With the balance changes on, rooms that hand out a consumable skip items already in the inventory, pure
    // healing when health is full and special-bar items when the bar is full. The floor-4 room lists only
    // healing food: when nothing in a room's list fits, it draws from the list the other rooms share.
    // With either rules a gift room rebuilt on Continue offers the saved gift.
    [HarmonyPatch(typeof(EmptyRoom), "StartLoot")]
    static class EmptyRoomUsefulItem
    {
        static readonly string[] HealOnly = { "StaleBread", "FruitBasket", "WarmSoup", "Ambrosia", "ImpJerky", "TallowBiscuits" };
        static readonly string[] SpecialOnly = { "VeinWater", "BottledVeinwater", "WitchsDraft", "FermentedWitchsDraft" };
        static readonly string[] SharedList =
        {
            "WarmSoup", "StaleBread", "FruitBasket", "BoneBroth", "BearStew", "MandrakeSoup", "Ashsalt", "BottledAshsalt",
            "ImpJerky", "BleedingWine", "TallowBiscuits", "VeinWater", "BottledVeinwater", "WitchsDraft", "FermentedWitchsDraft", "Ambrosia",
        };

        static bool Prefix(EmptyRoom __instance, ref IEnumerator __result)
        {
            __result = Run(__instance);
            return false;
        }

        // Healing at full health, or special power with the bar full.
        internal static bool Wasted(GameObject item)
        {
            FightController fc = FightController.instance;
            if (fc?.player == null) return false;
            bool poisoned = fc.player.poisonTurn > 0 && !fc.player.poisonImmunity; // food cures poison
            return (fc.player.currentHealth >= 20 && !poisoned && HealOnly.Contains(item.name))
                || (fc.specialAttackSlider.value >= fc.specialAttackSlider.maxValue && SpecialOnly.Contains(item.name));
        }

        static List<GameObject> Useful(IEnumerable<GameObject> items)
        {
            List<string> owned = Loot.InventoryIds();
            return items.Where(i => i != null)
                .Where(i => !owned.Contains(i.GetComponent<ObjectSettings>()?.Id))
                .Where(i => !Wasted(i))
                .ToList();
        }

        // Same as EmptyRoom.StartLoot, with the filtered pick.
        static IEnumerator Run(EmptyRoom room)
        {
            yield return new WaitForSeconds(3f);
            List<GameObject> pool = Plugin.Balance ? Useful(room.items) : room.items;
            if (pool.Count == 0 && Plugin.Balance)
            {
                UniqueIds.Ensure();
                pool = Useful(Resources.LoadAll<GameObject>("Items").Where(i => SharedList.Contains(i.name)));
            }
            if (pool.Count == 0) pool = room.items;
            GameObject item = pool[UnityEngine.Random.Range(0, pool.Count)];
            RunState.offersShown = true;
            if (RunState.TakeOffers(out List<SavedLoot> saved))
            {
                if (saved.Count == 0)
                {
                    FightController.instance.nextRoomButton.SetActive(value: true);
                    yield break;
                }
                item = RunState.ItemPrefab(saved[0].item);
            }
            UnityEngine.Object.Instantiate(room.lootPanelPrefab, LootManager.instance.lootSpot[2]).GetComponent<LootPanel>().CreateLoot(item);
            LootPanel panel = LootManager.instance.lootSpot[LootManager.instance.lootSpot.Length - 1].GetComponentInChildren<LootPanel>();
            if (panel != null)
            {
                panel.itemName.gameObject.tag = "CentralText";
                panel.itemDescription.gameObject.tag = "CentralText";
            }
            FightController.instance.nextRoomButton.SetActive(value: true);
            GameManager.instance.SaveGame(); // the gift is part of the room snapshot
        }
    }

    // An inventory slot keeps the id of an item that destroyed itself (spent shield, sacrificed companion,
    // consumed food, item smashed by a boss); SaveGame wrote it and the item came back on reload.
    [HarmonyPatch(typeof(GameManager), nameof(GameManager.SaveGame))]
    static class SaveOnlyLiveItems
    {
        static void Prefix()
        {
            List<string> live = Loot.InventoryIds();
            foreach (InventorySlotSaveUtility slot in Inventory.instance.inventorySlots)
            {
                if (string.IsNullOrEmpty(slot.id) || live.Contains(slot.id)) continue;
                // A just-taken item is in the slot before InstantEffect adds it to the inventory list.
                if (slot.GetComponentsInChildren<ObjectSettings>().Any(o => o.Id == slot.id)) continue;
                slot.id = null;
            }
        }
    }

    // OffensiveScroll and ThrowingAxe check "no other copy in the inventory" before giving the shield
    // face back, but remove themselves from the inventory only a frame later: the face never came back.
    [HarmonyPatch]
    static class ScrollAndAxeGiveShieldBack
    {
        static IEnumerable<MethodBase> TargetMethods() => new[]
        {
            AccessTools.Method(typeof(OffensiveScroll), nameof(OffensiveScroll.Drop)),
            AccessTools.Method(typeof(ThrowingAxe), nameof(ThrowingAxe.Drop)),
        };

        static void Prefix(MonoBehaviour __instance) => Inventory.instance.DeleteItem(__instance.gameObject);
    }

    // On load a spent SpikedShield applied its +1 before reading its slot colour, so to the MANA die.
    [HarmonyPatch(typeof(SpikedShield), nameof(SpikedShield.InstantEffect))]
    static class SpikedShieldColourFirst
    {
        static readonly MethodInfo setDiceType = AccessTools.Method(typeof(SpikedShield), "SetDiceTypeFromSlot");

        static void Prefix(SpikedShield __instance) => setDiceType.Invoke(__instance, null);
    }

    // Idols add a score multiplier when taken and never removed it when dropped.
    [HarmonyPatch(typeof(Idols), nameof(Idols.Drop))]
    static class IdolsRemoveMultiplier
    {
        static void Postfix(Idols __instance) => ScoreController.instance?.RemoveItemMultiplierBonus(__instance.scoreMultiplierBonus);
    }

    // DriedMeat skipped its end-of-fight heal exactly when it would bring health to 20. With the balance
    // changes on, while poisoned its point removes a poison turn instead of healing.
    [HarmonyPatch(typeof(DriedMeat), nameof(DriedMeat.EndFightEffect))]
    static class DriedMeatHealsToFull
    {
        static bool Prefix(DriedMeat __instance)
        {
            FightController fc = FightController.instance;
            Player player = fc.player;
            if (Plugin.Balance && player.poisonTurn > 0 && !player.poisonImmunity)
            {
                int poisonBefore = player.poisonTurn;
                player.poisonTurn = Math.Max(0, player.poisonTurn - __instance.value);
                if (player.poisonTurn == 0) fc.poisonEnd?.Invoke();
                else UnityEngine.Object.FindAnyObjectByType<PoisonEffectController>()?.UpdateTurn();
                Plugin.Log.LogInfo($"Dried meat: poison {poisonBefore} -> {player.poisonTurn} turns");
                return false;
            }
            int before = player.currentHealth;
            fc.ChangeCurrentHealth(Math.Min(__instance.value, 20 - player.currentHealth));
            Plugin.Log.LogInfo($"Dried meat: health {before} -> {player.currentHealth}");
            return false;
        }
    }

    // Ironstrike removed its +3 but left the faces marked as buffed.
    [HarmonyPatch(typeof(Ironstrike), nameof(Ironstrike.Drop))]
    static class IronstrikeClearsBuffMark
    {
        static void Prefix(out List<int> __state)
        {
            DiceScript die = FightController.instance.dicesInGame.Find(d => d.dice.type == DICETYPE.STRENGTH);
            __state = Enumerable.Range(0, die.faces.Count).Where(i => die.faces[i].type == FACETYPE.HIT).ToList();
        }

        static void Postfix(List<int> __state)
        {
            DiceScript die = FightController.instance.dicesInGame.Find(d => d.dice.type == DICETYPE.STRENGTH);
            foreach (int i in __state)
            {
                Dice.Face f = die.faces[i];
                f.buff = false;
                die.faces[i] = f;
            }
        }
    }

    // GuidingLight and ShardOfSun destroy their die on Drop but leave it in dicesOnBoard, where an enemy
    // attack in the same turn could still look for its shield face.
    [HarmonyPatch]
    static class RelicDieLeavesBoard
    {
        static IEnumerable<MethodBase> TargetMethods() => new[]
        {
            AccessTools.Method(typeof(GuidingLight), nameof(GuidingLight.Drop)),
            AccessTools.Method(typeof(ShardOfSun), nameof(ShardOfSun.Drop)),
        };

        static void Postfix(object __instance)
        {
            Dice die = (Dice)AccessTools.Field(__instance.GetType(), "d").GetValue(__instance);
            FightController.instance.dicesOnBoard.RemoveAll(s => s == null || s.dice == die);
        }
    }

    // Lethal poison tick + Phoenix Paw: the enemy-turn coroutine always ends with `yield break` after
    // CheckMorte, even when the player was revived, so dice were never rolled again and the fight hung.
    // The lethal tick sets health to 0 before raising poisonDamage: flag it there and resume the turn.
    static class PoisonDeathRevive
    {
        static bool lethalTick, deadOnEntry;
        static readonly AccessTools.FieldRef<FightController, bool> damaging = AccessTools.FieldRefAccess<FightController, bool>("damaging");

        [HarmonyPatch(typeof(PoisonEffectController), nameof(PoisonEffectController.FlashEffect))]
        static class Tick
        {
            static void Prefix() => lethalTick = FightController.instance.player.currentHealth <= 0;
        }

        [HarmonyPatch(typeof(FightController), nameof(FightController.CheckMorte))]
        static class Check
        {
            static void Prefix(FightController __instance) => deadOnEntry = __instance.player.currentHealth <= 0;

            static void Postfix(FightController __instance, bool __result)
            {
                if (!lethalTick || !deadOnEntry) return;
                lethalTick = false;
                if (!__result) __instance.StartCoroutine(Resume(__instance));
            }
        }

        static IEnumerator Resume(FightController fc)
        {
            yield return null; // let DamageCoroutine finish its yield break
            if (--fc.player.poisonTurn <= 0)
            {
                fc.player.poisonTurn = 0;
                fc.poisonEnd?.Invoke();
            }
            damaging(fc) = false;
            fc.enemiesInFight.AddRange(fc.enemiesToAdd);
            fc.enemiesToAdd.Clear();
            foreach (GameObject item in Inventory.instance.GetInventory().ToList())
                item?.GetComponent<IItem>()?.AttackEffect();
            fc.StartCoroutine("LancioDadi");
        }
    }

    // Class special powers. Each family boosts its own stat for the power's duration (5 turns at tier 2,
    // 3 at tier 3): green dodge +55 / +70, blue crit +55 / +70, red dodge and crit +30 / +45. The game's
    // powers (heal or special bar per kill for red and blue, +70 / +100 dodge for green) were far apart:
    // the green one made the player nearly or fully untouchable.
    // The boost is tracked as an amount and removed as an amount. The game restored the dodge snapshot
    // taken at activation (losing every change made meanwhile) and applied the boost twice on load.
    [Balance]
    static class PowerBoost
    {
        static readonly Dictionary<int, (int dodge, int crit)> Boost = new Dictionary<int, (int, int)>
        {
            [3] = (30, 30), [6] = (45, 45),   // Paladin, Berserker
            [4] = (0, 55),  [7] = (0, 70),    // Battle Mage, Warlock
            [5] = (55, 0),  [8] = (70, 0),    // Ranger, ShadowDancer
        };

        static int appliedDodge, appliedCrit;
        static bool applied;
        static readonly AccessTools.FieldRef<SpecialPowerManager, SpecialPowerData> power = AccessTools.FieldRefAccess<SpecialPowerManager, SpecialPowerData>("currentPower");
        static readonly AccessTools.FieldRef<SpecialPowerManager, int> originalDodge = AccessTools.FieldRefAccess<SpecialPowerManager, int>("originalDodge");

        static bool IsThief(SpecialPowerManager m) => power(m)?.powerType == SpecialPowerType.THIEF_DODGE_BOOST;

        [HarmonyPatch(typeof(SpecialPowerManager), "ApplySpecialPowerEffect")]
        static class Apply
        {
            static void Postfix(SpecialPowerManager __instance)
            {
                FightController fc = FightController.instance;
                Player player = fc.player;
                if (IsThief(__instance)) player.currentDodge -= power(__instance).value; // undo the game's own dodge boost
                if (!applied && Boost.TryGetValue(player.data.id, out var b))
                {
                    applied = true;
                    appliedDodge = b.dodge;
                    appliedCrit = b.crit;
                    player.currentDodge += b.dodge;
                    player.currentCritical += b.crit;
                }
                fc.onDodgeChange?.Invoke();
                fc.onCritChange?.Invoke();
            }
        }

        [HarmonyPatch(typeof(SpecialPowerManager), "DeactivateSpecialPower")]
        static class Deactivate
        {
            static void Prefix(SpecialPowerManager __instance)
            {
                FightController fc = FightController.instance;
                Player player = fc.player;
                if (IsThief(__instance)) originalDodge(__instance) = player.currentDodge - appliedDodge; // the game assigns it back
                else player.currentDodge -= appliedDodge;
                player.currentCritical -= appliedCrit;
                applied = false;
                appliedDodge = appliedCrit = 0;
                fc.onDodgeChange?.Invoke();
                fc.onCritChange?.Invoke();
            }
        }

        // The red and blue powers no longer act on kills.
        [HarmonyPatch(typeof(SpecialPowerManager), "OnEnemyDefeated")]
        static class NoOnKillEffect
        {
            static bool Prefix() => false;
        }

        // SetPlayer resets dodge and crit to the class values.
        [HarmonyPatch(typeof(Player), nameof(Player.SetPlayer))]
        static class Reset
        {
            static void Prefix()
            {
                applied = false;
                appliedDodge = appliedCrit = 0;
            }
        }

        // Power texts (302-307): keep the name and the first sentence, replace the effect sentence.
        [HarmonyPatch(typeof(LocalizationManager), nameof(LocalizationManager.GetText))]
        static class Texts
        {
            static readonly Dictionary<int, (int dodge, int crit, int turns)> Ids = new Dictionary<int, (int, int, int)>
            {
                [302] = (30, 30, 5), [305] = (45, 45, 3),
                [304] = (0, 55, 5),  [307] = (0, 70, 3),
                [303] = (55, 0, 5),  [306] = (70, 0, 3),
            };

            static string Effect(string lang, int dodge, int crit, int turns)
            {
                int n = Math.Max(dodge, crit);
                bool both = dodge > 0 && crit > 0;
                switch (lang)
                {
                    case "it": return $"+{n}% probabilità di {(both ? "Schivata e di Critico" : dodge > 0 ? "Schivata" : "Critico")} per {turns} turni.";
                    case "ru": return $"+{n}% шанс {(both ? "уклонения и крит. урона" : dodge > 0 ? "уклонения" : "крит. урона")} на {turns} {(turns == 3 ? "хода" : "ходов")}.";
                    case "de": return $"+{n}% {(both ? "Ausweichchance und Chance auf kritische Treffer" : dodge > 0 ? "Ausweichchance" : "Chance auf kritische Treffer")} für {turns} Runden.";
                    case "pt": return $"+{n}% de chance de {(both ? "Esquiva e de Crítico" : dodge > 0 ? "Esquiva" : "Crítico")} por {turns} turnos.";
                    default: return $"+{n}% {(both ? "Dodge and Crit" : dodge > 0 ? "Dodge" : "Crit")} chance for {turns} turns.";
                }
            }

            static void Postfix(int id, ref string __result)
            {
                if (__result == null || !Ids.TryGetValue(id, out var p)) return;
                int nl = __result.IndexOf('\n');
                if (nl < 0) return;
                string body = __result.Substring(nl + 1);
                string lang = body.Contains("turni") ? "it" : body.Contains("Runden") ? "de" : body.Contains("turnos") ? "pt"
                    : (body.Contains("хода") || body.Contains("ходов")) ? "ru" : "en";
                int end = body.IndexOfAny(new[] { '.', '!' });
                string flavour = end >= 0 ? body.Substring(0, end + 1) : "";
                __result = __result.Substring(0, nl + 1) + flavour + " " + Effect(lang, p.dodge, p.crit, p.turns);
            }
        }
    }

    // Cruel Bailiff's dog summon restarted the dice roll on the boss itself, which stopped the running
    // enemy turn (damaging stuck, item effects skipped, loot never shown) and froze the turn if the boss
    // died mid-roll. The summon now just adds the dogs; the enemy turn ends and rolls as usual.
    // Its random pick also never chose the last enemy of the list.
    [HarmonyPatch(typeof(BossCruelBailiff), "SummonDogs")]
    static class BailiffSummon
    {
        static bool Prefix(BossCruelBailiff __instance, ref IEnumerator __result)
        {
            __result = Run(__instance);
            return false;
        }

        static IEnumerator Run(BossCruelBailiff boss)
        {
            AudioManager.instance.Stop(boss.scriptable.audioAttack);
            AudioManager.instance.Play("Whistle");
            List<GameObject> dogs = FightController.instance.enemyPool.FindAll(g => g.GetComponent<Enemy>().scriptable.level == 2);
            yield return new WaitForSeconds(1f);
            FightController.instance.AddEnemy(dogs[UnityEngine.Random.Range(0, dogs.Count)]);
            AudioManager.instance.Play("Whistle");
            yield return new WaitForSeconds(1.5f);
            FightController.instance.AddEnemy(dogs[UnityEngine.Random.Range(0, dogs.Count)]);
        }
    }

    // The Silent Abbot's summons never picked the last guard or ghoul of their lists (Next(0, Count - 1)).
    [HarmonyPatch(typeof(BossTheSilentAbbot), nameof(BossTheSilentAbbot.SpecialAttack))]
    static class AbbotSummonAnyOfList
    {
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code)
        {
            List<CodeInstruction> list = code.ToList();
            for (int i = 0; i + 2 < list.Count; i++)
                if (list[i].operand is MethodInfo m && m.Name == "get_Count"
                    && list[i + 1].opcode == System.Reflection.Emit.OpCodes.Ldc_I4_1
                    && list[i + 2].opcode == System.Reflection.Emit.OpCodes.Sub)
                {
                    list[i + 1].opcode = System.Reflection.Emit.OpCodes.Nop;
                    list[i + 2].opcode = System.Reflection.Emit.OpCodes.Nop;
                }
            return list;
        }
    }

    // Stargaz drains her companion when she dies; if the player killed the companion during the second
    // half second, GetComponent on the destroyed object threw, and Stargaz stayed in the fight with no
    // pips, impossible to hit. Same coroutine, with the missing check.
    [HarmonyPatch(typeof(BossStargaz), "DrainLifeFromCompanion")]
    static class StargazDrain
    {
        static bool Prefix(BossStargaz __instance, GameObject companion, ref IEnumerator __result)
        {
            __result = Run(__instance, companion);
            return false;
        }

        static IEnumerator Run(BossStargaz boss, GameObject companion)
        {
            AudioManager.instance.Play("PotereRisucchio");
            ParticleManager.instance.InstantiateParticle(ParticleManager.instance.soulDrain, boss.transform.position, boss.drainOffset);
            yield return new WaitForSeconds(0.5f);
            if (companion == null)
            {
                boss.RemoveEnemy();
                yield break;
            }
            ParticleManager.instance.InstantiateParticle(ParticleManager.instance.soulDrain, companion.transform.position);
            yield return new WaitForSeconds(0.5f);
            if (companion == null)
            {
                boss.RemoveEnemy();
                yield break;
            }
            companion.GetComponent<Enemy>()?.RemoveEnemy();
            yield return new WaitForSeconds(0.3f);
            int pips = Mathf.Max(1, Mathf.CeilToInt(boss.scriptable.health.Count / 2f));
            boss.currentHealth.Clear();
            for (int i = 0; i < pips; i++) boss.currentHealth.Add(boss.scriptable.health[i]);
            int randomPips = Mathf.CeilToInt(boss.scriptable.randomHealths.Count / 2f);
            for (int j = 0; j < randomPips; j++)
            {
                EnemyScriptable.RandomHealth r = boss.scriptable.randomHealths[j];
                boss.currentHealth.Add(r.choice[UnityEngine.Random.Range(0, r.choice.Length)]);
            }
            boss.SetHealth();
            AudioManager.instance.Play("PotereRisucchio");
            ParticleManager.instance.InstantiateParticle(ParticleManager.instance.curaRicevuta, boss.transform.position, boss.healOffset);
        }
    }

    // A reroll click while the dice were still rolling started a second roll in parallel: some dice
    // landed twice on the board (a shield die blocking two attacks). Rerolls wait for the roll to finish.
    [HarmonyPatch(typeof(DiceRerollController), "OnRerollButtonClicked")]
    static class NoRerollWhileRolling
    {
        static bool Prefix()
        {
            return !RunState.rolling;
        }
    }

    // Special-bar drinks destroy themselves when drunk, but older saves can still list them in a slot:
    // loading must not drink them again (their bar increase is a coroutine the load fix cannot undo).
    [HarmonyPatch]
    static class DrinksNotReappliedOnLoad
    {
        static IEnumerable<MethodBase> TargetMethods() => new[]
        {
            AccessTools.Method(typeof(Veinwater), nameof(Veinwater.InstantEffect)),
            AccessTools.Method(typeof(WitchsDraft), nameof(WitchsDraft.InstantEffect)),
        };

        static bool Prefix(MonoBehaviour __instance, bool loading)
        {
            if (!loading) return true;
            DragDropManager.RemoveObject(__instance.GetComponent<ObjectSettings>());
            UnityEngine.Object.Destroy(__instance.gameObject);
            return false;
        }
    }

    // Per-turn save of the current room. Every SaveGame also writes a snapshot of the room (type, enemies
    // with their pips and spots, defeated enemies, rolled dice, room luck, poison, offers and loot on
    // screen, the encounter flags the room picker uses). SaveGame now also runs at the start of every
    // player turn, after a vampire purchase, after a goblin penalty and when loot appears. Continue
    // rebuilds that same room. The game itself saved only on entering a room and rolled a new room on
    // load, so quitting erased fights, deaths and penalties. A death now ends the run in the save at once.
    [Serializable] public class SavedEnemy
    {
        public string prefab, scriptable;
        public int spot, damage;
        public List<int> pips = new List<int>();
        public List<string> fields = new List<string>(); // "name=value" for the enemy class's own bool/int/float state (Lich phase, Abbot first turn...)
    }
    [Serializable] public class SavedDie { public int face = -1, damage; public bool onBoard; }
    [Serializable] public class SavedLoot { public int spot; public string item; public bool relic; }
    [Serializable] public class RoomSnapshot
    {
        public int floor, roomLevel, bossCounter, roomType, lastRoom, velik, poisonTurn, roomLuck, actualClass, totalScore, comboCount;
        public bool goblin, calvian, offersShown, enemyTurn;
        public List<SavedEnemy> enemies = new List<SavedEnemy>();
        public List<string> defeated = new List<string>();
        public List<SavedDie> dice = new List<SavedDie>();
        public List<SavedLoot> loot = new List<SavedLoot>();
    }

    static class RunState
    {
        const string Key = "FortressFixes.Room";
        internal static RoomSnapshot pending;            // read on Continue, consumed while the room is rebuilt
        internal static LuckManager.RoomLuckState? forcedRoomLuck;
        internal static bool offersShown;                // vampire / gift room already made its offers
        static readonly List<string> defeatedNames = new List<string>(); // destroyed enemies cannot be read back
        static bool runEnded;
        static bool restoringFight, lootRestored;
        internal static bool enemyTurnPending;           // between End turn and the next roll: no partial saves
        internal static bool rolling;                    // a dice roll is under way: faces are not final yet
        internal static bool transitioning;              // between rooms: the game's counters are ahead of actualRoom

        static bool Unconsumed(RoomSnapshot p) =>
            p != null && (p.enemies.Count > 0 || p.dice.Count > 0 || p.offersShown
                || (p.loot.Count > 0 && ((RoomType)p.roomType == RoomType.Fight || (RoomType)p.roomType == RoomType.Boss || (RoomType)p.roomType == RoomType.Goblin)));

        static readonly BindingFlags OwnFields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        static string Clean(string name) => name.Replace("(Clone)", "").Trim();

        internal static GameObject ItemPrefab(string name)
        {
            UniqueIds.Ensure();
            return Resources.LoadAll<GameObject>("Items").Concat(Resources.LoadAll<GameObject>("Relics")).FirstOrDefault(p => p.name == name);
        }

        static GameObject EnemyPrefab(string name) =>
            FightController.instance.enemyPool.FirstOrDefault(p => p.name == name)
            ?? Resources.FindObjectsOfTypeAll<Enemy>().Where(e => !e.gameObject.scene.IsValid()).Select(e => e.gameObject).FirstOrDefault(g => g.name == name);

        static bool IsFightRoom(RoomType t) => t == RoomType.Fight || t == RoomType.Boss;

        internal static void Capture()
        {
            GameManager gm = GameManager.instance;
            FightController fc = FightController.instance;
            if (gm?.actualRoom == null || fc?.player == null || SaveSystem.CurrentSave.actualRoomLevel == 0) return;
            if (transitioning)
            {
                // Mid room change the save no longer matches actualRoom: let Continue use the game's own room pick.
                PlayerPrefs.DeleteKey(Key);
                PlayerPrefs.Save();
                return;
            }
            if (Unconsumed(pending)) return; // the rebuilt room is not complete yet: keep its snapshot
            SaveData save = SaveSystem.CurrentSave;
            var s = new RoomSnapshot
            {
                floor = gm.floorLevel, roomLevel = gm.actualRoomLevel, bossCounter = gm.bossLevelCounter,
                roomType = (int)gm.actualRoom.roomType, lastRoom = (int)gm.lastRoom,
                goblin = gm.goblinEncounter, calvian = gm.calvianEncounter, velik = gm.velikEncounter,
                poisonTurn = fc.player.poisonTurn, offersShown = offersShown, enemyTurn = enemyTurnPending,
                actualClass = save.actualClass, totalScore = save.totalScore, comboCount = save.comboCount,
                roomLuck = (int)(LuckManager.instance != null ? LuckManager.instance.CurrentRoomState : LuckManager.RoomLuckState.None),
            };
            foreach (GameObject go in fc.enemiesInFight.Concat(fc.enemiesToAdd))
            {
                Enemy e = go != null ? go.GetComponent<Enemy>() : null;
                if (e == null || e.currentHealth.Count == 0) continue;
                var se = new SavedEnemy
                {
                    prefab = Clean(go.name),
                    scriptable = e.scriptable != null ? e.scriptable.name : null,
                    damage = e.damage,
                    spot = Array.IndexOf(fc.enemySpot, go.transform.parent != null ? go.transform.parent.gameObject : null),
                    pips = e.currentHealth.Select(p => (int)p.type).ToList(),
                };
                for (Type t = e.GetType(); t != typeof(Enemy) && t != null; t = t.BaseType)
                    foreach (FieldInfo f in t.GetFields(OwnFields))
                        if (f.FieldType == typeof(bool) || f.FieldType == typeof(int) || f.FieldType == typeof(float))
                            se.fields.Add(f.Name + "=" + Convert.ToString(f.GetValue(e), System.Globalization.CultureInfo.InvariantCulture));
                s.enemies.Add(se);
            }
            Transform[] spots = LootManager.instance.lootSpot;
            for (int i = 0; i < spots.Length; i++)
            {
                LootPanel panel = spots[i].GetComponentInChildren<LootPanel>();
                ObjectSettings item = panel != null ? panel.GetComponentInChildren<ObjectSettings>() : null;
                if (item != null) s.loot.Add(new SavedLoot { spot = i, item = Clean(item.gameObject.name), relic = panel.prefabPath == "Relics" });
            }
            if (IsFightRoom(gm.actualRoom.roomType) && (s.enemies.Count > 0 || s.loot.Count > 0))
            {
                s.defeated = new List<string>(defeatedNames);
                if (s.enemies.Count > 0 && !rolling)
                    s.dice = fc.dicesInGame.Select(d => new SavedDie
                    {
                        face = d.faces.IndexOf(d.selectedFace),
                        damage = d.nDamage,
                        onBoard = fc.dicesOnBoard.Contains(d),
                    }).ToList();
            }
            // Unity's JsonUtility silently drops lists of the mod's own classes: use Newtonsoft (shipped with the game).
            PlayerPrefs.SetString(Key, Newtonsoft.Json.JsonConvert.SerializeObject(s));
            PlayerPrefs.Save();
        }

        internal static bool TakeOffers(out List<SavedLoot> offers)
        {
            offers = null;
            if (pending == null || !pending.offersShown) return false;
            offers = pending.loot;
            pending.offersShown = false;
            return true;
        }

        [HarmonyPatch(typeof(GameManager), nameof(GameManager.SaveGame))]
        static class SaveSnapshot
        {
            static void Postfix() => Capture();
        }

        // Continue: read the snapshot that belongs to this save.
        [HarmonyPatch(typeof(GameManager), "LoadGameCoroutine")]
        static class ReadOnLoad
        {
            static void Prefix()
            {
                pending = null;
                string json = PlayerPrefs.GetString(Key, "");
                if (string.IsNullOrEmpty(json)) return;
                RoomSnapshot s;
                try { s = Newtonsoft.Json.JsonConvert.DeserializeObject<RoomSnapshot>(json); }
                catch (Exception e) { Plugin.Log.LogWarning("Room snapshot unreadable: " + e.Message); return; }
                SaveData save = SaveSystem.CurrentSave;
                if (s == null || s.floor != save.floorLevel || s.roomLevel != save.actualRoomLevel || s.bossCounter != save.bossLevelCounter
                    || s.actualClass != save.actualClass || s.totalScore != save.totalScore || s.comboCount != save.comboCount)
                {
                    Plugin.Log.LogInfo($"Room snapshot ignored: it is for floor {s?.floor} room {s?.roomLevel}, the save is at floor {save.floorLevel} room {save.actualRoomLevel}");
                    return;
                }
                Plugin.Log.LogInfo($"Room snapshot read: {(RoomType)s.roomType}, {s.enemies.Count} enemies, {s.dice.Count} dice, {s.loot.Count} items");
                pending = s;
                save.enemyInLevel.Clear(); // the snapshot replaces the game's own enemy list
            }
        }

        // Leaving the restored room: the snapshot has been used up.
        [HarmonyPatch(typeof(GameManager), nameof(GameManager.SelectNextRoom))]
        static class NewRoom
        {
            static void Prefix()
            {
                if (GameManager.instance.actualRoom == null) return;
                pending = null;
                offersShown = false;
                lootRestored = false;
                enemyTurnPending = false;
            }
        }

        [HarmonyPatch(typeof(GameManager), "ChangeRoomCoroutine")]
        static class RebuildRoom
        {
            static bool Prefix(GameManager __instance, ref IEnumerator __result)
            {
                transitioning = true;
                if (pending == null || __instance.actualRoom != null) return true;
                __result = Run(__instance, pending);
                return false;
            }

            static IEnumerator Run(GameManager gm, RoomSnapshot p)
            {
                yield return null;
                UnityEngine.Object.Destroy(GameObject.FindGameObjectWithTag("DialoguePanel"));
                foreach (string tag in new[] { "Dialogue", "DialogueTitle" })
                {
                    TMPro.TextMeshProUGUI t = GameObject.FindGameObjectWithTag(tag)?.GetComponent<TMPro.TextMeshProUGUI>();
                    if (t != null) t.text = "";
                }
                yield return new WaitForSeconds(3f);
                var type = (RoomType)p.roomType;
                GameObject prefab = type == RoomType.Boss
                    ? gm.bossRoomsPrefab.Find(r => r.GetComponent<BaseRoom>().lvl == gm.floorLevel)
                    : gm.roomsPrefab.Find(r => r.GetComponent<BaseRoom>().roomType == type && r.GetComponent<BaseRoom>().lvl == gm.floorLevel);
                if (prefab == null)
                {
                    Plugin.Log.LogWarning($"Room snapshot: no {type} room for floor {gm.floorLevel}, picking a new room");
                    pending = null;
                    gm.SelectNextRoom();
                    yield break;
                }
                gm.lastRoom = (RoomType)p.lastRoom;
                gm.goblinEncounter = p.goblin;
                gm.calvianEncounter = p.calvian;
                gm.velikEncounter = p.velik;
                FightController fc = FightController.instance;
                if (p.poisonTurn > 0)
                {
                    fc.player.poisonTurn = p.poisonTurn;
                    fc.poisoned?.Invoke();
                }
                offersShown = false;
                gm.actualRoom = UnityEngine.Object.Instantiate(prefab.GetComponent<BaseRoom>());
                LevelNumberController.instance.UpdateLevelCounter();
                gm.actualRoom.SetupRoom();
                Plugin.Log.LogInfo($"Room snapshot: rebuilt {type}, {p.enemies.Count} enemies, {p.loot.Count} items on screen");
            }
        }

        // Enemies of a fight in progress, or the loot of a fight already won.
        [HarmonyPatch(typeof(FightController), nameof(FightController.SetEnemyToFight))]
        static class RebuildFight
        {
            static bool Prefix(FightController __instance)
            {
                RoomSnapshot p = pending;
                if (p == null || (p.enemies.Count == 0 && p.loot.Count == 0)) return true;
                FightController fc = __instance;
                restoringFight = true;
                fc.enemiesInFight.Clear();
                fc.enemiesDefeated.Clear();
                defeatedNames.Clear();
                defeatedNames.AddRange(p.defeated);
                foreach (string name in p.defeated)
                {
                    Enemy dead = EnemyPrefab(name)?.GetComponent<Enemy>();
                    if (dead != null) fc.enemiesDefeated.Add(dead);
                }
                if (p.enemies.Count > 0)
                {
                    foreach (GameObject item in Inventory.instance.GetInventory().ToList())
                        item?.GetComponent<IItem>()?.StartFightEffect();
                    foreach (SavedEnemy se in p.enemies)
                    {
                        GameObject prefab = EnemyPrefab(se.prefab);
                        if (prefab == null || se.spot < 0) continue;
                        GameObject go = UnityEngine.Object.Instantiate(prefab, fc.enemySpot[se.spot].transform);
                        Enemy e = go.GetComponent<Enemy>();
                        EnemyScriptable data = Resources.FindObjectsOfTypeAll<EnemyScriptable>().FirstOrDefault(x => x.name == se.scriptable)
                            ?? prefab.GetComponent<Enemy>().scriptable;
                        e.SetEnemyData(data);
                        e.damage = se.damage;
                        foreach (string kv in se.fields)
                        {
                            int eq = kv.IndexOf('=');
                            FieldInfo f = null;
                            for (Type t = e.GetType(); f == null && t != typeof(Enemy) && t != null; t = t.BaseType)
                                f = t.GetField(kv.Substring(0, eq), OwnFields);
                            if (f != null) f.SetValue(e, Convert.ChangeType(kv.Substring(eq + 1), f.FieldType, System.Globalization.CultureInfo.InvariantCulture));
                        }
                        e.currentHealth.Clear();
                        foreach (int t in se.pips) e.currentHealth.Add(new Dice { type = (DICETYPE)t });
                        e.SetHealth();
                        fc.enemiesInFight.Add(go);
                    }
                    LootManager.instance.SetLooting(loot: false);
                    fc.level++;
                    forcedRoomLuck = (LuckManager.RoomLuckState)p.roomLuck;
                    LuckManager.instance?.OnCombatStart();
                }
                else
                {
                    LootManager.instance.SetLooting(loot: true);
                    fc.DsiableUI();
                    foreach (SavedLoot l in p.loot)
                    {
                        GameObject panel = UnityEngine.Object.Instantiate(l.relic ? LootManager.instance.relicPrefab : LootManager.instance.lootPrefab, LootManager.instance.lootSpot[l.spot]);
                        GameObject item = ItemPrefab(l.item);
                        if (item != null) panel.GetComponent<LootPanel>().CreateLoot(item);
                    }
                    fc.nextRoomButton.SetActive(value: true);
                    lootRestored = true;
                }
                p.enemies.Clear();
                p.loot.Clear();
                if (fc.enemiesInFight.Count == 0) GameManager.instance.SaveGame();
                return false;
            }
        }

        // LancioDadi rolls the dice at the start of each player turn: put back the saved roll when
        // rebuilding a fight, otherwise save the new turn.
        [HarmonyPatch(typeof(FightController), nameof(FightController.LancioDadi))]
        static class TurnSave
        {
            static void Postfix(FightController __instance, ref IEnumerator __result) => __result = Wrap(__instance, __result);

            static IEnumerator Wrap(FightController fc, IEnumerator roll)
            {
                int luckBefore = DiceLuck.HalfPoints, rollLuckBefore = fc.player.diceRollLuck;
                DiceOrder.Apply(fc); // before the roll's first step, which starts walking dicesInGame
                rolling = true;
                while (roll.MoveNext()) yield return roll.Current;
                WaitForEnemies.AfterRoll(fc);
                // Each die picks its face from an animation event (DiceScript.LancioDado), which turns its
                // Animator off; LancioDadi itself ends before the last animations do.
                float waited = 0f;
                while (waited < 3f && fc.dicesInGame.Any(d => d != null && d.GetComponent<Animator>().enabled))
                {
                    waited += Time.deltaTime;
                    yield return null;
                }
                rolling = false;
                enemyTurnPending = false;
                if (lootRestored)
                {
                    fc.DsiableUI(); // a rebuilt boss room with its loot on screen still rolls the dice
                    yield break;
                }
                RoomSnapshot p = pending;
                if (p != null && p.dice.Count > 0 && p.dice.All(sd => sd.damage == 0 && !sd.onBoard) && !p.enemyTurn)
                    p.dice.Clear(); // saved mid-roll by an older version: keep the fresh roll
                if (p != null && p.dice.Count > 0)
                {
                    // Enemies of a rebuilt FightRoom arrive two seconds after the dice: wait for them.
                    while (fc.enemiesInFight.Count == 0 && pending == p && p.enemies.Count > 0) yield return null;
                    for (int i = 0; i < fc.dicesInGame.Count && i < p.dice.Count; i++)
                    {
                        SavedDie sd = p.dice[i];
                        DiceScript d = fc.dicesInGame[i];
                        if (sd.face < 0 || sd.face >= d.faces.Count) continue;
                        ShowFace(d, d.faces[sd.face], sd);
                        if (!sd.onBoard) fc.dicesOnBoard.Remove(d);
                    }
                    bool enemyTurn = p.enemyTurn;
                    p.dice.Clear();
                    if (Plugin.Balance) DiceLuck.HalfPoints = luckBefore;
                    else
                    {
                        fc.player.diceRollLuck = rollLuckBefore; // the replayed roll scored the dice luck a second time
                        fc.onLuckChange?.Invoke();
                    }
                    if (enemyTurn) fc.EndTurn(); // quit during the enemy phase: replay it from the start
                    else GameManager.instance.SaveGame();
                    yield break;
                }
                GameManager gm = GameManager.instance;
                if (gm.actualRoom != null && IsFightRoom(gm.actualRoom.roomType) && fc.enemiesInFight.Count > 0 && fc.player.currentHealth > 0 && !SaveSystem.IsLoading)
                    gm.SaveGame();
            }

            static void ShowFace(DiceScript d, Dice.Face face, SavedDie saved)
            {
                d.selectedFace = face;
                UnityEngine.UI.Button button = d.GetComponent<UnityEngine.UI.Button>();
                switch (face.type)
                {
                    case FACETYPE.HIT when saved.damage > 0:
                        d.image.sprite = d.dice.sprite;
                        d.nDamage = saved.damage;
                        d.diceText.color = d.dice.type == DICETYPE.ALL ? Color.black : Color.white;
                        d.diceText.text = saved.damage.ToString();
                        button.interactable = true;
                        break;
                    case FACETYPE.SHIELD when saved.onBoard:
                        d.image.sprite = d.dice.shieldSprite;
                        d.nDamage = 0;
                        d.diceText.text = "";
                        button.interactable = false;
                        break;
                    default:
                        d.nDamage = 0;
                        d.Disable();
                        break;
                }
            }
        }

        // A new fight: forget the previous fight's kills and save as soon as the enemies are there (in a
        // FightRoom they arrive two seconds after the first dice roll, so the turn-start save misses them).
        [HarmonyPatch(typeof(FightController), nameof(FightController.SetEnemyToFight))]
        static class FightStarted
        {
            static void Prefix()
            {
                if (!restoringFight) defeatedNames.Clear();
            }

            static void Postfix(FightController __instance)
            {
                restoringFight = false;
                if (__instance.enemiesInFight.Count > 0 && !SaveSystem.IsLoading) GameManager.instance.SaveGame();
            }
        }

        [HarmonyPatch(typeof(Enemy), nameof(Enemy.RemoveEnemy))]
        static class Killed
        {
            static void Prefix(Enemy __instance)
            {
                if (FightController.instance.enemiesInFight.Contains(__instance.gameObject)) defeatedNames.Add(Clean(__instance.gameObject.name));
            }
        }

        // End turn: save the turn as it stands, then no save until the next roll. Quitting during the enemy
        // phase replays that phase on Continue instead of skipping the remaining attacks.
        [HarmonyPatch(typeof(FightController), nameof(FightController.EndTurn))]
        static class EnemyPhase
        {
            static void Prefix()
            {
                if (enemyTurnPending) return;
                enemyTurnPending = true;
                endTurnSave = true;
                try { GameManager.instance.SaveGame(); }
                finally { endTurnSave = false; }
            }
        }

        static bool endTurnSave;

        [HarmonyPatch(typeof(GameManager), nameof(GameManager.SaveGame))]
        static class NoSaveDuringEnemyPhase
        {
            static bool Prefix() => !enemyTurnPending || endTurnSave;
        }

        // A room is set up: the room change is over.
        [HarmonyPatch(typeof(BaseRoom), nameof(BaseRoom.SetupRoom))]
        static class RoomReady
        {
            static void Prefix() => transitioning = false;
        }

        // The fey key special level moves the counters and saves while a Boss room is still current.
        [HarmonyPatch]
        static class SpecialLevelTransition
        {
            static IEnumerable<MethodBase> TargetMethods() => new[]
            {
                AccessTools.Method(typeof(SpecialLevelManager), nameof(SpecialLevelManager.EnterSpecialLevel)),
                AccessTools.Method(typeof(SpecialLevelManager), "ExitToTargetFloor"),
            };

            static void Prefix() => transitioning = true;
        }

        // After a death the run is closed: no later save (e.g. Exit from the pause menu on the game-over
        // screen) may write it back. The game-over buttons reset health to 20 before saving the new run.
        [HarmonyPatch(typeof(GameManager), nameof(GameManager.SaveGame))]
        static class NoSaveWhileDead
        {
            static bool Prefix() => !(runEnded && FightController.instance.player.currentHealth <= 0);
        }

        [HarmonyPatch(typeof(Player), nameof(Player.SetPlayer))]
        static class Alive
        {
            static void Prefix()
            {
                runEnded = false;
                enemyTurnPending = false;
                transitioning = false;
                rolling = false;
            }
        }

        // Extra save points outside the turn start.
        [HarmonyPatch(typeof(BaseItem), nameof(BaseItem.OnItemTaken))]
        static class SaveAfterPurchase
        {
            static void Postfix()
            {
                if (GameManager.instance.isVampiro) GameManager.instance.SaveGame();
            }
        }

        // Goblin: save after a penalty (paid health) and once the prize is on screen. A win not yet
        // claimed is not saved: quitting there goes back to the previous save.
        [HarmonyPatch(typeof(GoblinRoom), "EvaluateRoll")]
        static class SaveAfterRoulette
        {
            static readonly FieldInfo state = AccessTools.Field(typeof(GoblinRoom), "_state");

            static void Postfix(GoblinRoom __instance)
            {
                if (Convert.ToInt32(state.GetValue(__instance)) == 3 /* Penalty */ && FightController.instance.player.currentHealth > 0)
                    GameManager.instance.SaveGame();
            }
        }

        [HarmonyPatch(typeof(GoblinRoom), "ClaimPrize")]
        static class SaveGoblinPrize
        {
            static void Postfix() => GameManager.instance.SaveGame();
        }

        [HarmonyPatch(typeof(GoblinRoom), "Start")]
        static class RebuildGoblinPrize
        {
            static void Postfix(GoblinRoom __instance)
            {
                RoomSnapshot p = pending;
                if (p == null || (RoomType)p.roomType != RoomType.Goblin || p.loot.Count == 0) return;
                foreach (SavedLoot l in p.loot)
                {
                    GameObject item = ItemPrefab(l.item);
                    if (item != null) UnityEngine.Object.Instantiate(__instance.lootPanelPrefab, LootManager.instance.lootSpot[l.spot]).GetComponent<LootPanel>().CreateLoot(item);
                }
                __instance.actionButton.gameObject.SetActive(false);
                p.loot.Clear();
            }
        }

        [HarmonyPatch(typeof(LootManager), "InstantiateLootBox")]
        static class SaveWhenLootAppears
        {
            static void Postfix(ref IEnumerator __result) => __result = Wrap(__result);

            static IEnumerator Wrap(IEnumerator inner)
            {
                while (inner.MoveNext()) yield return inner.Current;
                if (FightController.instance.player.currentHealth > 0) GameManager.instance.SaveGame();
            }
        }

        // A death ends the run in the save at once (outside the fey key special level, where death only
        // sends the player back). The game cleared the run only from the game-over buttons.
        [HarmonyPatch(typeof(FightController), nameof(FightController.CheckMorte))]
        static class DeathEndsRun
        {
            static void Prefix(out bool __state) => __state = SpecialLevelManager.instance != null && SpecialLevelManager.instance.IsActive;

            static void Postfix(bool __result, bool __state)
            {
                if (!__result || __state) return;
                runEnded = true;
                SaveData save = SaveSystem.CurrentSave;
                save.floorLevel = 0;
                save.actualRoomLevel = 0;
                save.bossLevelCounter = 0;
                save.redSlotItem = save.blueSlotItem = save.greenSlotItem = save.relicItem = "";
                save.enemyInLevel.Clear();
                save.isInSpecialLevel = false;
                SaveSystem.Save();
                PlayerPrefs.DeleteKey(Key);
                PlayerPrefs.Save();
                pending = null;
            }
        }
    }

    // The fey key opens the special level: it is used up on entering, freeing its slot. The game consumed
    // it only on the way out (ExitToTargetFloor), which still runs and finds nothing left to remove.
    [Balance]
    [HarmonyPatch(typeof(SpecialLevelManager), nameof(SpecialLevelManager.EnterSpecialLevel))]
    static class FeyKeyUsedOnEntry
    {
        static readonly MethodInfo consume = AccessTools.Method(typeof(SpecialLevelManager), "ConsumeKeyItem");

        static void Prefix(SpecialLevelManager __instance)
        {
            consume.Invoke(__instance, null);
            FeyKeyUsed.Value = true;
        }
    }

    // Once the fey key has opened the special level it cannot be obtained again in the same run.
    // Kept in the game's preferences (the save file has no field for it); a new run clears it.
    static class FeyKeyUsed
    {
        const string PrefsKey = "FortressFixes.FeyKeyUsed";

        internal static bool Value
        {
            get => PlayerPrefs.GetInt(PrefsKey, 0) == 1;
            set { PlayerPrefs.SetInt(PrefsKey, value ? 1 : 0); PlayerPrefs.Save(); }
        }

        // GameManager.Start without a run in the save is the start of a new run (SetPlayer also runs on
        // Continue, from FightController.Awake, before the save is loaded).
        [HarmonyPatch(typeof(GameManager), "Start")]
        static class NewRun
        {
            static void Prefix()
            {
                if (SaveSystem.CurrentSave.actualRoomLevel == 0) Value = false;
            }
        }
    }

    // Killing the last enemy during the player's turn skipped the enemy phase, and with it the end-of-turn
    // effects: the poison tick and the items' AttackEffect (Cracked Flask's -1 health, the expiry of
    // "next turn" food buffs, Shard of Sun's check). The turn now closes before the loot.
    [HarmonyPatch(typeof(Enemy), nameof(Enemy.RemoveEnemy))]
    static class CloseTurnOnVictory
    {
        static readonly AccessTools.FieldRef<FightController, bool> damaging = AccessTools.FieldRefAccess<FightController, bool>("damaging");

        static void Postfix()
        {
            FightController fc = FightController.instance;
            if (fc.enemiesInFight.Count > 0 || fc.enemiesToAdd.Count > 0 || damaging(fc)) return;
            Player player = fc.player;
            if (player.poisonTurn > 0 && player.poisonImmunity)
            {
                player.poisonTurn = 0;
                fc.poisonEnd?.Invoke();
            }
            else if (player.poisonTurn > 0)
            {
                fc.poisonDamage?.Invoke(); // raised before the health loss, so the counter and revive patches read it as a normal tick
                player.currentHealth = Math.Max(0, player.currentHealth - 1);
                fc.damage();
                AudioManager.instance.Play("DannoSubito");
                if (--player.poisonTurn == 0) fc.poisonEnd?.Invoke();
                fc.CheckMorte();
            }
            if (player.currentHealth > 0)
                foreach (GameObject item in Inventory.instance.GetInventory().ToList())
                    item?.GetComponent<IItem>()?.AttackEffect();
            if (player.currentHealth <= 0) LootManager.instance.SetLooting(loot: true); // dead: no loot
        }
    }

    // Dice order: the class dice in class order, then the extra dice by the slot of the item that gives
    // them (red, blue, green companion, then relic). The game appended extra dice in the order they
    // arrived, so the board order, and the saved roll, changed between a run and its reload.
    static class DiceOrder
    {
        static readonly PropertyInfo companionDice = AccessTools.Property(typeof(CompanionItemBase), "CompanionDice");
        static readonly FieldInfo guidingDie = AccessTools.Field(typeof(GuidingLight), "d");
        static readonly FieldInfo shardDie = AccessTools.Field(typeof(ShardOfSun), "d");

        static int Key(FightController fc, DiceScript d)
        {
            int classIndex = Array.IndexOf(fc.player.data.dices, d.dice);
            if (classIndex >= 0) return classIndex;
            foreach (GameObject item in Inventory.instance.GetInventory())
            {
                if (item == null) continue;
                object owned = item.GetComponent<CompanionItemBase>() is CompanionItemBase c ? companionDice.GetValue(c)
                    : item.GetComponent<GuidingLight>() is GuidingLight g ? guidingDie.GetValue(g)
                    : item.GetComponent<ShardOfSun>() is ShardOfSun s ? shardDie.GetValue(s) : null;
                if (owned == d.dice)
                {
                    InventorySlotSaveUtility slot = item.GetComponentInParent<InventorySlotSaveUtility>();
                    return 10 + (int)(slot != null ? slot.slotType : SlotType.relic);
                }
            }
            return 100;
        }

        // Called right before a roll starts iterating dicesInGame (the roll walks the list across frames,
        // so the list must not change once it has started). Leaves the list alone when already in order.
        internal static void Apply(FightController fc)
        {
            List<DiceScript> sorted = fc.dicesInGame.Where(d => d != null)
                .Select((d, i) => (d, i)).OrderBy(x => Key(fc, x.d)).ThenBy(x => x.i).Select(x => x.d).ToList();
            if (sorted.SequenceEqual(fc.dicesInGame)) return;
            fc.dicesInGame.Clear();
            fc.dicesInGame.AddRange(sorted);
            for (int i = 0; i < sorted.Count; i++) sorted[i].transform.SetSiblingIndex(i);
        }
    }

    // Goblin roulette, two shields and one hit: the prize is the fey key. Once the key has been used this
    // run, that prize becomes a random item of level 2 to 4 the player does not have.
    [Balance]
    [HarmonyPatch(typeof(GoblinRoom), "ClaimPrize")]
    static class GoblinPrizeAfterFeyKey
    {
        static readonly FieldInfo roll = AccessTools.Field(typeof(GoblinRoom), "_currentRoll");

        static bool Prefix(GoblinRoom __instance)
        {
            if (!FeyKeyUsed.Value) return true;
            FACETYPE[] faces = (FACETYPE[])roll.GetValue(__instance);
            if (faces.Count(f => f == FACETYPE.SHIELD) != 2 || faces.Count(f => f == FACETYPE.HIT) != 1) return true;
            LootPanel panel = UnityEngine.Object.Instantiate(__instance.lootPanelPrefab, LootManager.instance.lootSpot[1]).GetComponent<LootPanel>();
            Loot.Create(panel, UnityEngine.Random.Range(2, 5), null, Loot.InventoryIds(), feyKeyAnyLevel: false);
            __instance.actionButton.gameObject.SetActive(false);
            return false;
        }
    }

    // Shard of Sun's description does not say when its die appears: add the threshold (health 5 or less).
    [HarmonyPatch(typeof(LocalizationManager), nameof(LocalizationManager.GetText))]
    static class ShardOfSunThreshold
    {
        static readonly (string marker, string addition)[] Languages =
        {
            ("facce", " quando hai 5 di Salute o meno"),
            ("Die", " when your Health is 5 or less"),
            ("Würfel", " wenn du 5 LP oder weniger hast"),
            ("кость", " когда у вас 5 ОЗ или меньше"),
            ("dado", " quando sua Vida for 5 ou menos"),
        };

        static void Postfix(int id, ref string __result)
        {
            if (id != 123 || __result == null) return;
            int end = __result.LastIndexOf("</color>", StringComparison.Ordinal);
            if (end < 0) return;
            foreach (var (marker, addition) in Languages)
            {
                if (!__result.Contains(marker)) continue;
                string head = __result.Substring(0, end).TrimEnd();
                bool dot = head.EndsWith(".");
                if (dot) head = head.Substring(0, head.Length - 1);
                __result = head + addition + (dot ? "." : "") + __result.Substring(end);
                return;
            }
        }
    }

    // Leaving the fey key special level by dying went out as from a Fight room: the boss counter started
    // the next floor at 1, the intro-video skip flag stayed set (videos out of step for the rest of the
    // run) and the room luck state stayed open. Both exits now leave the state a win leaves.
    [HarmonyPatch(typeof(SpecialLevelManager), "ExitToTargetFloor")]
    static class SpecialLevelCleanExit
    {
        static void Postfix()
        {
            GameManager gm = GameManager.instance;
            gm.bossLevelCounter = 0;   // ChangeRoomCoroutine has already counted the room it is leaving
            gm.lastRoom = RoomType.Boss;
            FightController.instance.enemiesInFight.Clear(); // RestorePlayerState destroyed them without removing them
            LuckManager.instance?.OnCombatEnd();
        }
    }

    // One room change per room: a second click on "next room" (or an item taken plus a click) started a
    // second room change; after a boss it advanced two floors.
    [HarmonyPatch]
    static class LeaveRoomOnce
    {
        static readonly HashSet<int> left = new HashSet<int>();

        static IEnumerable<MethodBase> TargetMethods() =>
            new[] { typeof(BossRoom1), typeof(EmptyRoom), typeof(FightRoom), typeof(LichRoom), typeof(GoblinRoom), typeof(SanctuaryRoom), typeof(VampiroRoom), typeof(StartRoom) }
                .Select(t => AccessTools.DeclaredMethod(t, nameof(BaseRoom.NextRoom)));

        static bool Prefix(BaseRoom __instance) => left.Add(__instance.GetInstanceID());
    }

    // Summoners checked "fewer than 3 enemies" without the enemies already being summoned this turn, so
    // two summons in one turn could put a fourth enemy outside the three spots. The checks now count
    // the pending summons too (the Cruel Bailiff summons two dogs and needs two free spots).
    [HarmonyPatch]
    static class SummonOnlyWithRoom
    {
        static IEnumerable<MethodBase> TargetMethods() => new[]
        {
            AccessTools.Method(typeof(Undead), nameof(Undead.SpecialAttack)),
            AccessTools.Method(typeof(HealAndSummoner), nameof(HealAndSummoner.SpecialAttack)),
            AccessTools.Method(typeof(BossTheSilentAbbot), nameof(BossTheSilentAbbot.SpecialAttack)),
            AccessTools.Method(typeof(BossCruelBailiff), nameof(BossCruelBailiff.SpecialAttack)),
        };

        static int Occupied(List<GameObject> enemies) => enemies.Count + FightController.instance.enemiesToAdd.Count;

        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code, MethodBase original)
        {
            List<CodeInstruction> list = code.ToList();
            bool bailiff = original.DeclaringType == typeof(BossCruelBailiff);
            for (int i = 1; i + 1 < list.Count; i++)
            {
                bool countOfEnemies = list[i].operand is MethodInfo m && m.Name == "get_Count"
                    && list[i - 1].operand is FieldInfo f && f.Name == nameof(FightController.enemiesInFight);
                bool limit = list[i + 1].opcode == System.Reflection.Emit.OpCodes.Ldc_I4_3
                    || (bailiff && list[i + 1].opcode == System.Reflection.Emit.OpCodes.Ldc_I4_1);
                if (countOfEnemies && limit)
                {
                    list[i].opcode = System.Reflection.Emit.OpCodes.Call;
                    list[i].operand = AccessTools.Method(typeof(SummonOnlyWithRoom), nameof(Occupied));
                }
            }
            return list;
        }
    }

    // Safety net: a summon with all three spots taken is dropped instead of placed outside the spots.
    [HarmonyPatch(typeof(FightController), nameof(FightController.AddEnemy))]
    static class NoFourthEnemy
    {
        static bool Prefix(FightController __instance) => __instance.enemySpot.Any(s => s.transform.childCount == 0);
    }

    // In a fight room the dice are rolled two seconds before the enemies appear: End turn, the special
    // attack and the reroll stay off until the enemies are there.
    static class WaitForEnemies
    {
        static bool waiting;

        internal static void AfterRoll(FightController fc)
        {
            GameManager gm = GameManager.instance;
            if (gm.actualRoom == null || gm.actualRoom.roomType != RoomType.Fight || fc.enemiesInFight.Count > 0) return;
            waiting = true;
            fc.nextButton.GetComponent<UnityEngine.UI.Button>().interactable = false;
            fc.specialAttackButton.interactable = false;
            fc.rerollButton.interactable = false;
        }

        [HarmonyPatch(typeof(FightController), nameof(FightController.SetEnemyToFight))]
        static class EnemiesHere
        {
            static void Postfix(FightController __instance)
            {
                if (!waiting || __instance.enemiesInFight.Count == 0) return;
                waiting = false;
                __instance.nextButton.GetComponent<UnityEngine.UI.Button>().interactable = true;
                __instance.specialAttackSlider.GetComponent<SpecialAttackUI>()?.CheckButton();
                DiceRerollController.instance?.UpdateRerollButton();
            }
        }
    }

    // Food cures poison first: each point of healing removes one poison turn, the rest heals. No item in
    // the game removes poison otherwise.
    [Balance]
    [HarmonyPatch]
    static class FoodCuresPoison
    {
        static IEnumerable<MethodBase> TargetMethods() => new[]
        {
            AccessTools.Method(typeof(StaleBread), nameof(StaleBread.InstantEffect)),
            AccessTools.Method(typeof(ImpJerky), nameof(ImpJerky.InstantEffect)),
            AccessTools.Method(typeof(BearStew), nameof(BearStew.InstantEffect)),
            AccessTools.Method(typeof(BoneBroth), nameof(BoneBroth.InstantEffect)),
        };

        static FieldInfo HealField(object item) => AccessTools.Field(item.GetType(), item is ImpJerky ? "healtValue" : "value");

        static void Prefix(object __instance, bool loading, out int? __state)
        {
            __state = null;
            FightController fc = FightController.instance;
            if (loading || fc.player.poisonTurn <= 0 || fc.player.poisonImmunity) return;
            FieldInfo heal = HealField(__instance);
            int value = (int)heal.GetValue(__instance);
            int cured = Math.Min(value, fc.player.poisonTurn);
            if (cured <= 0) return;
            __state = value;
            heal.SetValue(__instance, value - cured);
            fc.player.poisonTurn -= cured;
            if (fc.player.poisonTurn == 0) fc.poisonEnd?.Invoke();
            else UnityEngine.Object.FindAnyObjectByType<PoisonEffectController>()?.UpdateTurn();
        }

        static void Postfix(object __instance, int? __state)
        {
            if (__state != null) HealField(__instance).SetValue(__instance, __state.Value);
        }
    }

    // Special bar charge: +1 per enemy killed, and +1 per class die left unused (a HIT face never clicked)
    // when the turn is passed. The game charged the full remaining damage of every die on the board, so
    // keeping a weak enemy alive and passing turns filled the bar quickly.
    [Balance]
    static class SpecialBarCharge
    {
        // Runs after the other EndTurn prefixes (the turn snapshot must keep the real remaining damage).
        [HarmonyPatch(typeof(FightController), nameof(FightController.EndTurn))]
        static class UnusedDice
        {
            [HarmonyPriority(Priority.Last)]
            static void Prefix(FightController __instance)
            {
                foreach (DiceScript d in __instance.dicesOnBoard)
                {
                    bool classDie = __instance.player.data.dices.Contains(d.dice);
                    bool unused = d.selectedFace.type == FACETYPE.HIT && d.nDamage > 0 && d.nDamage == d.selectedFace.value;
                    d.nDamage = classDie && unused ? 1 : 0; // EndTurn charges one point per remaining damage
                }
            }
        }

        [HarmonyPatch(typeof(Enemy), nameof(Enemy.RemoveEnemy))]
        static class Kill
        {
            static void Prefix(Enemy __instance)
            {
                FightController fc = FightController.instance;
                if (!fc.enemiesInFight.Contains(__instance.gameObject) || fc.specialAttackSlider.value >= fc.specialAttackSlider.maxValue) return;
                GameObject point = UnityEngine.Object.Instantiate(fc.specialPointPrefab, GameObject.FindGameObjectWithTag("MainCanvas").transform);
                point.transform.position = __instance.transform.position;
                point.GetComponent<FloatingPoints>().targetUI = fc.specialAttackButton.transform;
            }
        }
    }

    // Cracked Flask and Bleeding Wine give +1 to the HIT faces of every die in play when taken and take
    // 1 from every die in play when removed. A companion or relic die that entered play in between lost
    // a point it never had (a face going from 1 to 0). Both now act on the class dice only, which are
    // always in play: while they run, the other dice are taken out of the list they walk.
    [HarmonyPatch]
    static class ClassDiceOnlyBuff
    {
        static IEnumerable<MethodBase> TargetMethods() => new[]
        {
            AccessTools.Method(typeof(CrackedFlask), nameof(CrackedFlask.InstantEffect)),
            AccessTools.Method(typeof(CrackedFlask), nameof(CrackedFlask.Drop)),
            AccessTools.Method(typeof(BleedingWine), nameof(BleedingWine.InstantEffect)),
            AccessTools.Method(typeof(BleedingWine), nameof(BleedingWine.Drop)),
        };

        static void Prefix(out List<(int index, DiceScript die)> __state)
        {
            FightController fc = FightController.instance;
            __state = fc.dicesInGame.Select((d, i) => (i, d)).Where(x => x.d != null && !fc.player.data.dices.Contains(x.d.dice)).ToList();
            foreach (var x in __state) fc.dicesInGame.Remove(x.die);
        }

        static Exception Finalizer(Exception __exception, List<(int index, DiceScript die)> __state)
        {
            FightController fc = FightController.instance;
            foreach (var x in __state.OrderBy(x => x.index)) fc.dicesInGame.Insert(Math.Min(x.index, fc.dicesInGame.Count), x.die);
            return __exception;
        }
    }

    // Bleeding Wine's description (text 95) says "each die": it now acts on the character's dice only.
    [HarmonyPatch(typeof(LocalizationManager), nameof(LocalizationManager.GetText))]
    static class BleedingWineText
    {
        static readonly (string from, string to)[] Replacements =
        {
            ("Each die gains", "Each character die gains"),
            ("Ogni dado guadagna", "Ogni dado del personaggio guadagna"),
            ("к каждой кости на", "к каждой кости персонажа на"),
            ("Jeder Würfel erhält", "Jeder Würfel des Charakters erhält"),
            ("Cada dado ganha", "Cada dado do personagem ganha"),
        };

        static void Postfix(int id, ref string __result)
        {
            if (id != 95 || __result == null) return;
            foreach (var (from, to) in Replacements) __result = __result.Replace(from, to);
        }
    }

    // Log every item that leaves the inventory, to trace items that disappear.
    [HarmonyPatch(typeof(Inventory), nameof(Inventory.DeleteItem))]
    static class LogItemRemoved
    {
        static void Prefix(GameObject itemToDelete)
        {
            if (itemToDelete != null && Inventory.instance.GetInventory().Contains(itemToDelete))
                Plugin.Log.LogInfo($"Item removed from inventory: {itemToDelete.name.Replace("(Clone)", "").Trim()}");
        }
    }

    // Companion dice: after an empty roll they are rerolled at most twice (the class and relic dice keep
    // the game's rules: reroll until not empty, at most two shields in a row). With the game's rules a
    // companion die, mostly empty faces, showed its useful face about one turn in two.
    [Balance]
    [HarmonyPatch(typeof(DiceScript), nameof(DiceScript.LancioDado))]
    static class CompanionDiceTwoRerolls
    {
        static readonly PropertyInfo companionDice = AccessTools.Property(typeof(CompanionItemBase), "CompanionDice");
        static readonly AccessTools.FieldRef<DiceScript, int> shieldStreak = AccessTools.FieldRefAccess<DiceScript, int>("seriesOdShield");
        static readonly AccessTools.FieldRef<DiceScript, int> emptyStreak = AccessTools.FieldRefAccess<DiceScript, int>("seriesOfEmpty");

        static bool IsCompanionDie(DiceScript d) =>
            Inventory.instance.GetInventory().Any(g => g != null && g.GetComponent<CompanionItemBase>() is CompanionItemBase c && companionDice.GetValue(c) == d.dice);

        static bool Prefix(DiceScript __instance)
        {
            DiceScript d = __instance;
            if (d.faces.Count == 0 || !IsCompanionDie(d)) return true;
            Dice.Face face = d.faces[UnityEngine.Random.Range(0, d.faces.Count)];
            for (int i = 0; i < 2 && face.type == FACETYPE.MISS && emptyStreak(d) >= 1; i++)
                face = d.faces[UnityEngine.Random.Range(0, d.faces.Count)];
            if (face.type == FACETYPE.MISS && FightController.instance.player.sistersBlessing && UnityEngine.Random.Range(0, 100) <= 50)
            {
                AudioManager.instance.Play("AttivazioneReliquia");
                face = d.faces[UnityEngine.Random.Range(0, d.faces.Count)];
            }
            d.selectedFace = face;
            d.GetComponent<Animator>().enabled = false;
            d.diceText.color = Color.black; // companion dice are white
            d.image.sprite = d.dice.sprite;
            UnityEngine.UI.Button button = d.GetComponent<UnityEngine.UI.Button>();
            switch (face.type)
            {
                case FACETYPE.HIT:
                    shieldStreak(d) = 0;
                    emptyStreak(d) = 0;
                    button.interactable = true;
                    d.nDamage = face.value;
                    d.diceText.text = face.value.ToString();
                    break;
                case FACETYPE.SHIELD:
                    shieldStreak(d)++;
                    emptyStreak(d) = 0;
                    button.interactable = false;
                    d.diceText.text = "";
                    d.image.sprite = d.dice.shieldSprite;
                    break;
                default:
                    d.diceText.text = "";
                    d.nDamage = 0;
                    d.nShield = 0;
                    emptyStreak(d)++;
                    shieldStreak(d) = 0;
                    d.Disable();
                    break;
            }
            return false;
        }
    }

    // White dice (companions, relics) are drawn with black numbers on the board, but the dice tooltip
    // always used the prefab's white text, so their face values were invisible.
    [HarmonyPatch(typeof(DiceTooltipUI), nameof(DiceTooltipUI.Show), new[] { typeof(DiceScript), typeof(Vector3) })]
    static class WhiteDieTooltip
    {
        static void Postfix(DiceTooltipUI __instance, DiceScript dice)
        {
            if (dice.dice.type != DICETYPE.ALL) return;
            foreach (Transform face in __instance.facesContainer)
            {
                TMPro.TextMeshProUGUI value = face.Find("Value")?.GetComponent<TMPro.TextMeshProUGUI>();
                if (value != null) value.color = Color.black;
            }
        }
    }

    // Poison counter: on each poison tick the game refreshes the counter before decrementing poisonTurn,
    // so it showed one turn too many. The tick's FlashEffect runs just before UpdateTurn: show the
    // value after this tick.
    static class PoisonCounter
    {
        static bool tick;

        [HarmonyPatch(typeof(PoisonEffectController), nameof(PoisonEffectController.FlashEffect))]
        static class Tick
        {
            static void Prefix() => tick = true;
        }

        [HarmonyPatch(typeof(PoisonEffectController), nameof(PoisonEffectController.UpdateTurn))]
        static class Show
        {
            static readonly AccessTools.FieldRef<PoisonEffectController, TMPro.TextMeshProUGUI> turn =
                AccessTools.FieldRefAccess<PoisonEffectController, TMPro.TextMeshProUGUI>("turn");

            static void Postfix(PoisonEffectController __instance)
            {
                if (!tick) return;
                tick = false;
                turn(__instance).text = Math.Max(0, FightController.instance.player.poisonTurn - 1).ToString();
            }
        }
    }

    // Companion dice data: three empty faces carry a 1-damage malus the game never applies (malus
    // only fires on HIT faces). Cleared so the data says what the game does.
    static class CompanionDiceData
    {
        internal static void Clean(IEnumerable<GameObject> prefabs)
        {
            PropertyInfo companionDice = AccessTools.Property(typeof(CompanionItemBase), "CompanionDice");
            foreach (CompanionItemBase c in prefabs.Select(p => p.GetComponent<CompanionItemBase>()).Where(c => c != null))
            {
                Dice d = (Dice)companionDice.GetValue(c);
                if (d == null) continue;
                for (int i = 0; i < d.faces.Length; i++)
                    if (d.faces[i].type == FACETYPE.MISS) d.faces[i].malusDamage = 0;
            }
        }
    }

    // The goblin roulette counts every die in play, but its prizes are written for the three class
    // dice: companion dice, mostly empty faces, turned almost every roll into a penalty.
    [HarmonyPatch(typeof(GoblinRoom), "RollCoroutine")]
    static class GoblinRollsClassDice
    {
        static readonly FieldInfo state = AccessTools.Field(typeof(GoblinRoom), "_state");
        static readonly FieldInfo currentRoll = AccessTools.Field(typeof(GoblinRoom), "_currentRoll");
        static readonly MethodInfo resetAllRows = AccessTools.Method(typeof(GoblinRoom), "ResetAllRows");
        static readonly MethodInfo evaluateRoll = AccessTools.Method(typeof(GoblinRoom), "EvaluateRoll");

        static bool Prefix(GoblinRoom __instance, ref IEnumerator __result)
        {
            __result = Run(__instance);
            return false;
        }

        // Companion dice and relic dice (Guiding Light, Shard of Sun): everything that is not a class die.
        static IEnumerable<DiceScript> ExtraDice(FightController fc) =>
            fc.dicesInGame.Where(d => d != null && !fc.player.data.dices.Contains(d.dice)).ToList();

        // Only the dice the roulette uses are shown in the goblin room.
        [HarmonyPatch(typeof(GoblinRoom), "Start")]
        static class HideExtraDice
        {
            static void Postfix()
            {
                foreach (DiceScript d in ExtraDice(FightController.instance)) d.gameObject.SetActive(false);
            }
        }

        [HarmonyPatch(typeof(GoblinRoom), nameof(GoblinRoom.NextRoom))]
        static class ShowExtraDice
        {
            static void Prefix()
            {
                foreach (DiceScript d in ExtraDice(FightController.instance)) d.gameObject.SetActive(true);
            }
        }

        // Same as GoblinRoom.RollCoroutine, on the class dice only.
        static IEnumerator Run(GoblinRoom room)
        {
            FightController fc = FightController.instance;
            List<DiceScript> dice = fc.dicesInGame.Where(d => fc.player.data.dices.Contains(d.dice)).ToList();
            state.SetValue(room, Enum.ToObject(state.FieldType, 1)); // GoblinState.Rolling
            room.actionButton.SetDisabled();
            resetAllRows.Invoke(room, null);
            AudioManager.instance.Play("Dado");
            foreach (DiceScript d in dice) d.diceText.text = "";
            foreach (DiceScript d in dice)
            {
                Animator animator = d.GetComponent<Animator>();
                animator.enabled = true;
                switch (d.dice.type)
                {
                    case DICETYPE.AGILITY: animator.Play("Green", 0, 0f); break;
                    case DICETYPE.STRENGTH: animator.Play("Red", 0, 0f); break;
                    case DICETYPE.MANA: animator.Play("Blue", 0, 0f); break;
                    case DICETYPE.ALL: animator.Play("White", 0, 0f); break;
                }
                yield return new WaitForSeconds(0.2f);
            }
            yield return new WaitForSeconds(1.2f);
            var random = new System.Random();
            var roll = new FACETYPE[dice.Count];
            for (int i = 0; i < dice.Count; i++)
            {
                DiceScript d = dice[i];
                d.GetComponent<Animator>().enabled = false;
                Dice.Face face = d.selectedFace = d.faces[random.Next(0, d.faces.Count)];
                roll[i] = face.type;
                switch (face.type)
                {
                    case FACETYPE.HIT:
                        d.image.sprite = d.dice.sprite;
                        d.diceText.text = face.value.ToString();
                        break;
                    case FACETYPE.SHIELD:
                        d.image.sprite = d.dice.shieldSprite;
                        d.diceText.text = "";
                        break;
                    case FACETYPE.MISS:
                        d.image.sprite = d.dice.disabledSprite;
                        d.diceText.text = "";
                        break;
                }
                d.GetComponent<UnityEngine.UI.Button>().interactable = false;
            }
            currentRoll.SetValue(room, roll);
            yield return new WaitForSeconds(0.35f);
            evaluateRoll.Invoke(room, null);
        }
    }

    // Soul picks the class to unlock from the list loaded at run start, so a second soul of the same
    // colour in one run unlocks the same class again.
    [HarmonyPatch(typeof(Soul), nameof(Soul.StartFightEffect))]
    static class SoulReadsSave
    {
        static void Prefix()
        {
            Player p = FightController.instance?.player;
            if (p == null) return;
            p.classUnlocked.Clear();
            p.classUnlocked.AddRange(SaveSystem.CurrentSave.classUnlocked.Distinct());
        }
    }

    // Four pairs of items share an id (obj100-obj103). The second of each pair, in the order
    // ItemDatabase loads them, gets its own id, so existing saves keep resolving to the same item.
    static class UniqueIds
    {
        static List<GameObject> prefabs; // also keeps the edited prefabs loaded across scene changes

        internal static void Ensure()
        {
            if (prefabs != null) return;
            prefabs = Resources.LoadAll<GameObject>("Items").Concat(Resources.LoadAll<GameObject>("Relics")).ToList();
            CompanionDiceData.Clean(prefabs);
            // Two foods healed one point more than their description says (Ambrosia +8, Warm Soup +5).
            foreach (GameObject p in prefabs)
            {
                StaleBread food = p.GetComponent<StaleBread>();
                if (food == null) continue;
                if (p.name == "Ambrosia") food.value = 8;
                if (p.name == "WarmSoup") food.value = 5;
            }
            foreach (GameObject c in prefabs.Where(p => p.GetComponent<CompanionItemBase>() != null))
                Plugin.Log.LogInfo($"Companion {c.name}: slots {string.Join(", ", c.GetComponent<ObjectSettings>().AllowedPanels ?? new string[0])}");
            var seen = new HashSet<string>();
            foreach (GameObject go in prefabs)
            {
                ObjectSettings s = go.GetComponent<ObjectSettings>();
                if (s == null) continue;
                string id = s.Id.Trim().ToLower();
                if (seen.Add(id)) continue;
                string unique = id + "_" + go.name.Replace(" ", "").ToLower();
                s.Id = unique;
                seen.Add(unique);
                Plugin.Log.LogInfo($"{go.name}: id {id} -> {unique}");
            }
        }
    }

    [HarmonyPatch(typeof(ItemDatabase), nameof(ItemDatabase.Init))]
    static class UniqueIdsBeforeDatabase
    {
        static void Prefix() => UniqueIds.Ensure();
    }

    static class Loot
    {
        const string FeyKeyId = "CHIAVE_SPECIALE";
        static readonly MethodInfo instantiateItem = AccessTools.Method(typeof(LootPanel), "InstantiateItem");

        // At most two companions: with two, a companion drops only if it would replace one of them, i.e.
        // a companion already sits in the slot of its colour.
        static readonly Dictionary<string, SlotType> CompanionSlot = new Dictionary<string, SlotType>(StringComparer.OrdinalIgnoreCase)
        {
            ["PrigionieroDerelitto"] = SlotType.red, ["CaneTorturato"] = SlotType.red,
            ["TeschioPosseduto"] = SlotType.blue, ["FollettoLibero"] = SlotType.blue,
            ["GattoMisterioso"] = SlotType.green, ["GoblinMeschino"] = SlotType.green,
        };

        static bool CompanionAllowed(GameObject prefab)
        {
            if (prefab.GetComponent<CompanionItemBase>() == null) return true;
            List<CompanionItemBase> owned = Inventory.instance.GetInventory().Where(g => g != null)
                .Select(g => g.GetComponent<CompanionItemBase>()).Where(c => c != null).ToList();
            if (owned.Count < 2) return true;
            if (!CompanionSlot.TryGetValue(prefab.name.Replace(" ", ""), out SlotType colour)) return false;
            return owned.Any(c => c.GetComponentInParent<InventorySlotSaveUtility>() is InventorySlotSaveUtility slot && slot.slotType == colour);
        }

        internal static List<string> InventoryIds() => Inventory.instance.GetInventory()
            .Where(g => g != null)
            .Select(g => g.GetComponent<ObjectSettings>()?.Id)
            .Where(id => !string.IsNullOrEmpty(id))
            .ToList();

        static bool ColourComplete(CLASSTYPE type)
        {
            GameManager gm = GameManager.instance;
            List<int> classes = type == CLASSTYPE.WARRIOR ? gm.redClass : type == CLASSTYPE.THIEF ? gm.greenClass : gm.blueClass;
            return classes.All(SaveSystem.CurrentSave.classUnlocked.Contains);
        }

        // Same rules as LootPanel.CreateLoot, plus no unlock items for a colour already complete. With the
        // balance changes on, also: no healing at full health or special power with the bar full, at most
        // two companions, no fey key once used, and the fey key joins levels 2-4 when feyKeyAnyLevel is set.
        internal static void Create(LootPanel panel, int level, ICollection<ITEMTYPE> excludedTypes, ICollection<string> excludedIds, bool feyKeyAnyLevel)
        {
            UniqueIds.Ensure();
            List<GameObject> pool = Resources.LoadAll<GameObject>(panel.prefabPath)
                .Where(o =>
                {
                    BaseItem item = o.GetComponent<BaseItem>();
                    if (item == null) return false;
                    bool isKey = o.GetComponent<ObjectSettings>()?.Id == FeyKeyId;
                    return item.itemLevel == level || (Plugin.Balance && feyKeyAnyLevel && isKey && level >= 2 && level <= 4);
                })
                .Where(o => !(o.GetComponent<Soul>() is Soul soul && ColourComplete(soul.classToUnlock)))
                .Where(o => !Plugin.Balance || !(FeyKeyUsed.Value && o.GetComponent<ObjectSettings>()?.Id == FeyKeyId))
                .Where(o => !Plugin.Balance || CompanionAllowed(o))
                .ToList();
            List<GameObject> allowed = pool
                .Where(o => excludedTypes == null || !excludedTypes.Contains(o.GetComponent<IItem>().GetITEMTYPE()))
                .Where(o => excludedIds == null || !excludedIds.Contains(o.GetComponent<ObjectSettings>()?.Id))
                .Where(o => !Plugin.Balance || !EmptyRoomUsefulItem.Wasted(o))
                .ToList();
            if (allowed.Count == 0) allowed = pool; // the game falls back to excluded items too
            if (allowed.Count == 0)
            {
                Debug.LogWarning("NESSUN ITEM DISPONIBILE DOPO I FILTRI");
                return;
            }
            instantiateItem.Invoke(panel, new object[] { allowed[UnityEngine.Random.Range(0, allowed.Count)] });
        }
    }

    // Enemy drops.
    [HarmonyPatch(typeof(LootPanel), nameof(LootPanel.CreateLoot), new[] { typeof(int), typeof(List<string>) })]
    static class EnemyLoot
    {
        static bool Prefix(LootPanel __instance, int level, List<string> itemIdsToExclude)
        {
            Loot.Create(__instance, level, null, itemIdsToExclude, feyKeyAnyLevel: true);
            return false;
        }
    }

    // Goblin prizes: the roulette already has its own fey key prize, so no extra key here. Items already
    // owned are left out with the balance changes on.
    [HarmonyPatch(typeof(LootPanel), nameof(LootPanel.CreateLoot), new[] { typeof(int), typeof(List<ITEMTYPE>) })]
    static class GoblinLoot
    {
        static bool Prefix(LootPanel __instance, int level, List<ITEMTYPE> itemToExclude)
        {
            Loot.Create(__instance, level, itemToExclude, Plugin.Balance ? Loot.InventoryIds() : null, feyKeyAnyLevel: false);
            return false;
        }
    }

    // A boss always drops something; the other enemies keep their own no-loot chance.
    [Balance]
    [HarmonyPatch(typeof(LootManager), nameof(LootManager.GetLootTier))]
    static class BossAlwaysDrops
    {
        static void Prefix(Enemy enemy, ref bool forceLoot)
        {
            if (enemy != null && enemy.scriptable != null && enemy.scriptable.isBoss) forceLoot = true;
        }
    }

    // When no enemy drops loot the game forces one, but its random pick never chose the last enemy.
    [HarmonyPatch(typeof(LootManager), nameof(LootManager.Loot))]
    static class ForcedLootAnyEnemy
    {
        static readonly AccessTools.FieldRef<LootManager, bool> looting = AccessTools.FieldRefAccess<LootManager, bool>("looting");
        static readonly MethodInfo lootBox = AccessTools.Method(typeof(LootManager), "InstantiateLootBox");

        static bool Prefix(LootManager __instance, List<Enemy> enemiesDefeated)
        {
            looting(__instance) = true;
            FightController.instance.DsiableUI();
            List<LootManager.LootTier> tiers = enemiesDefeated
                .Select(e => __instance.GetLootTier(e))
                .Where(t => t != LootManager.LootTier.None)
                .ToList();
            if (tiers.Count == 0)
                tiers.Add(__instance.GetLootTier(enemiesDefeated[UnityEngine.Random.Range(0, enemiesDefeated.Count)], forceLoot: true));
            __instance.StartCoroutine((IEnumerator)lootBox.Invoke(__instance, new object[] { tiers }));
            return false;
        }
    }

    // Loading a save re-runs every equipped item's InstantEffect, so food healed and restored special
    // power a second time on top of the saved values.
    [HarmonyPatch]
    static class LoadKeepsSavedHealthAndPower
    {
        static IEnumerable<MethodBase> TargetMethods() =>
            typeof(BaseItem).Assembly.GetTypes()
                .Where(t => typeof(IItem).IsAssignableFrom(t))
                .Select(t => t.GetMethod("InstantEffect", BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly, null, new[] { typeof(bool) }, null))
                .Where(m => m != null && !m.IsAbstract);

        static void Prefix(bool loading, out (int health, float power)? __state)
        {
            FightController fc = FightController.instance;
            __state = loading && fc != null ? (fc.player.currentHealth, fc.specialAttackSlider.value) : ((int, float)?)null;
        }

        static void Postfix((int health, float power)? __state)
        {
            if (__state == null) return;
            FightController fc = FightController.instance;
            fc.player.currentHealth = __state.Value.health;
            fc.specialAttackSlider.value = __state.Value.power;
            fc.onHealthChange?.Invoke();
        }
    }

    // The vampire drew levels with an exclusive upper bound (a 1-2 room only ever offered level 1),
    // ignored the inventory and could offer the same item twice.
    [HarmonyPatch(typeof(VampiroRoom), "StartLoot")]
    static class VampireLoot
    {
        static bool Prefix(VampiroRoom __instance, ref IEnumerator __result)
        {
            __result = Run(__instance);
            return false;
        }

        static IEnumerator Run(VampiroRoom room)
        {
            yield return new WaitForSeconds(3f);
            RunState.offersShown = true;
            if (RunState.TakeOffers(out List<SavedLoot> saved))
            {
                foreach (SavedLoot o in saved)
                    UnityEngine.Object.Instantiate(room.lootPanelPrefab, LootManager.instance.lootSpot[o.spot]).GetComponent<LootPanel>().CreateLoot(RunState.ItemPrefab(o.item));
                FightController.instance.nextRoomButton.SetActive(value: true);
                GameManager.instance.SaveGame();
                yield break;
            }
            List<string> ids = Loot.InventoryIds();
            var noFood = new List<ITEMTYPE> { ITEMTYPE.FOOD };
            foreach (int spot in new[] { 1, 2 })
            {
                LootPanel panel = UnityEngine.Object.Instantiate(room.lootPanelPrefab, LootManager.instance.lootSpot[spot]).GetComponent<LootPanel>();
                int level = UnityEngine.Random.Range(room.itemLevelRange.x, room.itemLevelRange.y + 1);
                Loot.Create(panel, level, noFood, ids, feyKeyAnyLevel: true);
                string got = panel.GetComponentInChildren<ObjectSettings>()?.Id;
                if (!string.IsNullOrEmpty(got)) ids.Add(got);
            }
            FightController.instance.nextRoomButton.SetActive(value: true);
            GameManager.instance.SaveGame(); // the offers are part of the room snapshot
        }
    }

    // Six items call Damage() twice in InstantEffect, so the vampire charged their price twice.
    [HarmonyPatch(typeof(BaseItem), nameof(BaseItem.Damage))]
    static class ChargeOnce
    {
        static readonly HashSet<int> paid = new HashSet<int>();

        static bool Prefix(BaseItem __instance) => !GameManager.instance.isVampiro || paid.Add(__instance.GetInstanceID());
    }

    // The mandrake soup prefab uses the BoneBroth script, which buffs the Wits die (AGILITY);
    // its description promises the Spirit die (MANA).
    [HarmonyPatch]
    static class MandrakeBuffsSpirit
    {
        const int MandrakeNameId = 86;
        [ThreadStatic] static bool mandrake;

        static IEnumerable<MethodBase> TargetMethods() => new[]
        {
            AccessTools.Method(typeof(BoneBroth), nameof(BoneBroth.InstantEffect)),
            AccessTools.Method(typeof(BoneBroth), nameof(BoneBroth.AttackEffect)),
        };

        static void Prefix(BoneBroth __instance) => mandrake = __instance.itemNameId == MandrakeNameId;

        static void Finalizer() => mandrake = false;

        // The die lookups in BoneBroth are compiler-generated lambdas `d => d.dice.type == AGILITY`.
        [HarmonyPatch]
        static class DieLookup
        {
            static IEnumerable<MethodBase> TargetMethods() =>
                AccessTools.GetDeclaredMethods(AccessTools.Inner(typeof(BoneBroth), "<>c"))
                    .Where(m => m.ReturnType == typeof(bool) && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType == typeof(DiceScript));

            static bool Prefix(DiceScript __0, ref bool __result)
            {
                if (!mandrake) return true;
                __result = __0.dice.type == DICETYPE.MANA;
                return false;
            }
        }
    }

    // Original rules (balance changes off). A companion that sacrifices itself blocks the hit:
    // DamageCoroutine checks the companion for null right after DefenseEffect, but Destroy runs at the end
    // of the frame, so the game always applied the hit as well.
    [Original]
    static class SacrificeBlocksHit
    {
        static bool defending, blocked;

        [HarmonyPatch(typeof(CompanionItemBase), nameof(CompanionItemBase.DefenseEffect))]
        static class Defense
        {
            static void Prefix() => defending = true;

            static void Finalizer() => defending = false;
        }

        [HarmonyPatch(typeof(CompanionItemBase), "SacrificeCompanion")]
        static class Sacrifice
        {
            static void Postfix()
            {
                if (defending) blocked = true;
            }
        }

        // DamageCoroutine calls Attack in the same frame, right after DefenseEffect.
        [HarmonyPatch(typeof(Enemy), nameof(Enemy.Attack))]
        static class Hit
        {
            static bool Prefix()
            {
                if (!blocked) return true;
                blocked = false;
                AudioManager.instance.Play("Scudo");
                return false;
            }
        }
    }

    // Original rules (balance changes off). The dice luck of a fight decides the next room: OnCombatEnd
    // zeroed it before the next OnCombatStart read it, so it never counted. It now starts again from 0
    // once a room has used it (see DiceLuck.RoomRoll). The save file has no field for it: it is kept in the
    // game's preferences so that Continue does not lose it.
    [Original]
    static class DiceLuckReachesNextRoom
    {
        const string PrefsKey = "FortressFixes.DiceRollLuck";

        static void Set(int value)
        {
            Player player = FightController.instance?.player;
            if (player == null) return;
            player.diceRollLuck = value;
            FightController.instance.onLuckChange?.Invoke();
        }

        [HarmonyPatch(typeof(LuckManager), nameof(LuckManager.OnCombatEnd))]
        static class KeepAfterFight
        {
            static void Prefix(out int __state) => __state = FightController.instance?.player?.diceRollLuck ?? 0;

            static void Postfix(int __state) => Set(__state);
        }

        [HarmonyPatch(typeof(GameManager), nameof(GameManager.SaveGame))]
        static class Save
        {
            static void Postfix()
            {
                PlayerPrefs.SetInt(PrefsKey, FightController.instance?.player?.diceRollLuck ?? 0);
                PlayerPrefs.Save();
            }
        }

        // SetPlayer zeroes dice luck: that is the new-run reset. When it runs inside a save load, restore it.
        [HarmonyPatch(typeof(Player), nameof(Player.SetPlayer))]
        static class NewRunOrLoad
        {
            static void Postfix()
            {
                if (SaveSystem.IsLoading) Set(PlayerPrefs.GetInt(PrefsKey, 0));
            }
        }
    }

    // Original rules (balance changes off). The thief's dodge power is taken back by difference: the game
    // restored a snapshot of the dodge taken on activation, which wiped every change made meanwhile, and on
    // load InitializeSpecialPower runs twice, applying the boost twice with the snapshot left at 0.
    [Original]
    static class ThiefDodgeByDifference
    {
        static bool applied;
        static readonly AccessTools.FieldRef<SpecialPowerManager, SpecialPowerData> power = AccessTools.FieldRefAccess<SpecialPowerManager, SpecialPowerData>("currentPower");
        static readonly AccessTools.FieldRef<SpecialPowerManager, int> originalDodge = AccessTools.FieldRefAccess<SpecialPowerManager, int>("originalDodge");

        static bool IsThief(SpecialPowerManager m) => power(m)?.powerType == SpecialPowerType.THIEF_DODGE_BOOST;

        [HarmonyPatch(typeof(SpecialPowerManager), "ApplySpecialPowerEffect")]
        static class Apply
        {
            static void Postfix(SpecialPowerManager __instance)
            {
                if (!IsThief(__instance)) return;
                if (applied)
                {
                    FightController.instance.player.currentDodge -= power(__instance).value;
                    FightController.instance.onDodgeChange?.Invoke();
                }
                applied = true;
            }
        }

        [HarmonyPatch(typeof(SpecialPowerManager), "DeactivateSpecialPower")]
        static class Deactivate
        {
            static void Prefix(SpecialPowerManager __instance)
            {
                if (!IsThief(__instance)) return;
                originalDodge(__instance) = FightController.instance.player.currentDodge - power(__instance).value; // the game assigns it back
                applied = false;
            }
        }

        [HarmonyPatch(typeof(Player), nameof(Player.SetPlayer))]
        static class Reset
        {
            static void Prefix() => applied = false;
        }
    }

    // Original rules (balance changes off). Leviathan's Harvest (text 304) says it lasts 4 turns; its data says 5.
    [Original]
    [HarmonyPatch(typeof(LocalizationManager), nameof(LocalizationManager.GetText))]
    static class BattleMagePowerTurns
    {
        static readonly (string from, string to)[] Replacements =
        {
            ("4 turns", "5 turns"), ("4 turni", "5 turni"), ("4 хода", "5 ходов"), ("4 Runden", "5 Runden"), ("4 turnos", "5 turnos"),
        };

        static void Postfix(int id, ref string __result)
        {
            if (id != 304 || __result == null) return;
            foreach (var (from, to) in Replacements) __result = __result.Replace(from, to);
        }
    }
}
