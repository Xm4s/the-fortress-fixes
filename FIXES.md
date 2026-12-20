# Bug fixes

## Dice and combat

1. **Dice lost item bonuses.** Many items add points to the faces of a die. In the goblin room, and in the first fight after you gained or lost a companion, the game rebuilt the dice from their starting faces and the bonuses were lost. Removing the item later took the points away again, so a face could drop to 0 or -1. The dice now keep their bonuses.
2. **The game crashed with the Tortured Dog or the Derelict Prisoner.** To avoid long streaks, the game rerolls a die that shows a shield for the third time in a row, until it shows a hit. The dice of these two companions have no hit faces, so the game rerolled them endlessly and crashed. For these dice the mod drops the shield rule. They still never show two empty faces in a row.
3. **A companion's sacrifice did not protect you.** When a companion sacrificed itself to block an attack, it died and you took the damage anyway. The sacrifice now blocks the attack.
4. **Critical hits.** The chance of a critical hit was 1% higher than the value shown, so even a crit of 0 gave 1%. The extra pip a crit removes went to a random enemy, and the crit was lost when that enemy had no pip of the die's colour. The chance now matches the value. The crit goes to a random enemy that has a pip of the die's colour, and when no enemy has one it removes any pip of a random enemy.
5. **Dice luck never counted.** Your rolls change your luck during a fight, and luck decides whether the next room is lucky or unlucky. The game reset it at the end of each fight, before the next room used it. Luck now carries over to the next room, also after Continue (quitting the game and loading the run again with Continue from the main menu).
6. **The Phoenix Paw froze the fight after a poison death.** It revived you, but the dice were never rolled again.
7. **The poison counter showed one turn more than was left.**
8. **Poison lasted 1 to 3 turns instead of 1 to 4.**
9. **End turn worked before the enemies appeared.** At the start of a fight the dice are rolled two seconds before the enemies show up. Ending the turn in that moment gave a free reroll and used up a turn of poison and of the special power. End turn, the special attack and reroll now wait for the enemies.
10. **Clicking reroll twice quickly counted some dice twice**, so a single shield could block two attacks.
11. **Winning during your turn skipped the end of the turn.** When you killed the last enemy, poison did not tick, the Cracked Flask did not take its health point, and food bonuses meant for the next turn carried over to the next fight. The turn now ends normally before the loot.
12. **The goblin roulette counted companion and relic dice.** Those dice are mostly empty faces, so the roulette almost always ended in a penalty. It now rolls only your three character dice.
13. **The thief's special power put dodge back to a wrong value.** When the power ended, the game restored the dodge you had when you activated it, undoing any change made meanwhile, such as a lucky room or an item gained or lost. After Continue the bonus applied twice. The bonus is now added once and removed exactly.
14. **Companion and relic dice could change position on the board after Continue.** Their order is now always the same.

## Items

15. **Used-up items came back after Continue.** Spent shields, sacrificed companions and eaten food returned with their full effect, and food healed you again.
16. **The vampire charged twice for some items**, such as Veinwater, Witch's Draft and their bottled and fermented versions.
17. **Offensive Scroll and Throwing Axe left a die changed after you lost them.** While you carry them, a shield face of a die becomes a 1-damage hit. When the item was gone, that face should have become a shield again, and it stayed a hit.
18. **The Spiked Shield buffed the wrong die after Continue.** Once its shield is used up, it gives +1 to the die of its slot's colour. After Continue the +1 went to the blue die, whatever the slot, and dropping the shield later took the point from the right die.
19. **Idols kept raising your score after you dropped them.**
20. **Dried Meat did not heal when it would bring your health to exactly 20.**
21. **Ironstrike left its faces marked as buffed** in the dice tooltip after you removed it.
22. **Guiding Light and Shard of Sun left their die on the board when destroyed**, and an enemy attack in the same turn could still try to use its shield.
23. **Shard of Sun kept its die after you healed between fights.** Its die appears at 5 health or less and leaves above 5, but the game checks only at the end of the enemies' turn. If you healed above 5 after a fight, the die was still there for the first roll of the next fight. It now leaves before that roll.
24. **Mandrake Soup buffed the Wits die**, while its description promises the Spirit die.
25. **The tooltip of the white dice, from companions and relics, showed invisible numbers.**
26. **Cracked Flask and Bleeding Wine could take a point from a die that never got it.** They add 1 to every die in play and take it back when removed. A companion or relic die that joined in between lost a point it never had, so a 1 could become a 0. They now act on your three character dice only.

## Drops, vampire, goblin, unlocks

27. **Four pairs of items shared the same id.** After Continue you could get the other item of the pair, and owning the Ladybug Pocketknife meant the Green Soul never dropped. Existing saves keep working.
28. **Souls still dropped for a colour already fully unlocked**, and two souls of the same colour in one run unlocked the same class twice.
29. **The vampire offered items of a single level** (a level 1-2 room always level 1), items you already had, and sometimes the same item twice.
30. **The forced drop and some summons always skipped one option.** If none of the enemies you killed dropped an item, the game makes one of them drop something anyway. Because of a counting error it never picked the last enemy you killed. The same error meant that the Silent Abbot never summoned one of his guards or one of his ghouls, and the Cruel Bailiff never summoned one of the creatures he calls. Now every enemy and every creature can be picked.

## Bosses and enemies

31. **The Cruel Bailiff's dog summon broke the enemy turn.** Item effects were skipped, the loot could be missing, and if the Bailiff died while the dice were rolling the turn froze.
32. **Stargaz could stay in the fight with no pips** if her companion died while she was draining it. She could not be hit and the fight never ended.
33. **Two summons in the same turn could add a fourth enemy** outside the three places on the board.

## Saving and rooms

34. **Continue did not bring back the room you were in.** The game saved only on entering a room, and on Continue it drew a new one. Quitting during a fight skipped it, the vampire and the goblin made new offers, and closing the game right after dying, before the game over screen, cancelled the death. The mod now saves the room you are in, and a death ends the run at once.
35. **Dying in the fey realm left the next floor in a wrong state.** The boss could come as the first fight of the floor, the intro videos went out of step for the rest of the run, and the lucky or unlucky room effect stayed on.
36. **Clicking "next room" twice after a boss skipped a floor.**

## Texts and data

37. **Ambrosia healed 9 and Warm Soup 6**, one more than their descriptions say. They now heal 8 and 5.
38. **Shard of Sun's description did not say when its die appears.** It now says at 5 health or less, in every language.
39. **Three companions had a damage penalty on an empty face** that the game never applies. The mod removes it from their data.
40. **Leviathan's Harvest said it lasts 4 turns**, while it lasts 5. The text now says 5.
