# Balance changes

These changes are active with `BalanceChanges = true`, the default. With `false` the game keeps its original rules, with the bug fixes in [FIXES.md](FIXES.md). The README explains how to change the setting.

## Characters

In the original game a tier 3 class dealt on average the same damage as tier 2, the Battle Mage beat every tier 3 class, and tier 3 had the smallest health die. Now the three colours follow the same progression, and each tier deals more damage than the one before and has less health.

| Class | Colour | Tier | Muscle (red) | Spirit (blue) | Wits (green) | Health die | Dodge | Crit | Special power |
|---|---|---|---|---|---|---|---|---|---|
| Fighter | red | 1 | strong d8 | normal d6 | normal d4 | 2d10 | 10 | 10 | none |
| Paladin | red | 2 | strong d8 | strong d6 | normal d6 | 2d8 | 12 | 12 | +30 dodge and crit, 5 turns |
| Berserker | red | 3 | strong d8 | strong d4 | normal d8 | 2d6 | 16 | 16 | +45 dodge and crit, 3 turns |
| Sorcerer | blue | 1 | normal d4 | strong d8 | normal d6 | 2d10 | 6 | 14 | none |
| Battle Mage | blue | 2 | normal d6 | strong d8 | strong d6 | 2d8 | 8 | 16 | +55 crit, 5 turns |
| Warlock | blue | 3 | normal d8 | strong d8 | strong d4 | 2d6 | 12 | 20 | +70 crit, 3 turns |
| Thief | green | 1 | normal d6 | normal d4 | strong d8 | 2d10 | 14 | 6 | none |
| Ranger | green | 2 | strong d6 | normal d6 | strong d8 | 2d8 | 16 | 8 | +55 dodge, 5 turns |
| Shadow Dancer | green | 3 | strong d4 | normal d8 | strong d8 | 2d6 | 20 | 12 | +70 dodge, 3 turns |

| Die | Hit faces |
|---|---|
| strong d8 | 4, 3, 2, 1, 1, 1 |
| normal d8 | 3, 3, 2, 1, 1, 1 |
| strong d6 | 3, 2, 1, 1 |
| normal d6 | 2, 2, 1, 1 |
| strong d4 | 3, 2 |
| normal d4 | 2, 1 |

Every die also has one shield face and one empty face.

With the game's reroll rules, the average damage per turn is 3.41 at tier 1, 3.78 at tier 2 and 4.32 at tier 3.

After each boss you roll the health die twice and heal the sum, so 2 to 20 health at tier 1, 2 to 16 at tier 2 and 2 to 12 at tier 3. The health die tooltip shows this range. In the original game a class with a d20 health die healed fully after every boss, and no class has a d20 now.

## Special powers

The special power of each class raises its own stats for a few turns, as in the table above. When the power ends the bonus is taken off exactly, so changes made in the meantime stay. In the original game the red and blue powers gave health or special bar for each enemy killed, while the green powers gave +70 and +100 dodge. The Shadow Dancer could not be hit for 3 turns and the Ranger almost, so the green powers were worth 3 to 5 times the others. The power descriptions are updated in every language.

## Luck

Each roll of your three character dice changes your luck. A 1 adds 0.5, a 2 takes away 0.5, a 3 takes away 1.5 and a 4 takes away 2.5. An empty face adds 1.5, and a shield changes nothing. Companion and relic dice do not count. Luck carries over from fight to fight until a room comes out lucky or unlucky, which uses it up, and it goes back to 0 on every new floor.

At the start of each fight the game rolls a d100. A roll of 1 to 5 always makes the room unlucky, and 96 to 100 always makes it lucky. Otherwise your luck, from dice and items, is added to the roll, and a total of 5 or less makes the room unlucky while 96 or more makes it lucky. A lucky room doubles your dodge and crit for that fight, and an unlucky room halves them. In the original game lucky rooms gave a fixed +10 dodge and +15 crit, and unlucky rooms -5 and -10.

## Critical hits

A critical hit removes one more pip after the normal hit. It takes a pip of the die's colour from the enemy you hit, or any pip of that enemy if it has none of that colour. If that enemy died from the hit, the crit goes to the nearest enemy on either side, preferring one with a pip of the die's colour.

## Companions

You can have at most two companions. With three companions and a relic that adds a die, seven dice are in play and the last one barely fits on screen. When you already have two, a new companion can drop only if its colour slot already holds one, so taking it replaces that companion.

A companion sacrifices itself only to stop a hit that would kill you, after dodge and shields have failed and when you have no Phoenix Paw ready. Each companion in turn has a 50% chance, and the sacrifice blocks the whole hit. In the original game a companion could sacrifice itself at random below 10 health.

The game rerolls a die that shows an empty face twice in a row. Companion dice are mostly empty faces, so with that rule they showed a useful face about one turn in two, far more often than their faces suggest. The Mysterious Cat, for example, hit on 53% of turns with hit faces making up 12% of its die. Now a companion's die is rerolled at most twice after an empty face, and the limit of two shields in a row does not apply to it. The Cat hits on 27% of turns and the Tortured Dog blocks on 34%. Character and relic dice keep the game's rules.

## Fey Key

The Fey Key opens the fey realm. Besides being a goblin roulette prize, it can drop from enemies and from the vampire as a level 2 to 4 item. It is used up when you enter the realm, and once used it never appears again in that run. The roulette then gives a random level 2 to 4 item instead.

## Poison

Food cures poison before it heals. Each point of healing removes one turn of poison, and the rest heals you. While you are poisoned, food can be offered even at full health. Dried Meat at the end of a fight removes a turn of poison instead of healing. Poison ends when you reach a new floor.

## Drops

A boss always drops an item. The other enemies in the fight keep their own chance of dropping nothing.

Enemy drops, the vampire, gift rooms and goblin prizes leave out healing items when your health is full and special bar items when the bar is full. Gift rooms and goblin prizes also leave out items you already have, as the vampire always does.

## Special bar

The special bar powers your special attack. It now gains 1 point for each enemy you kill and 1 point for each character die you leave unused when you end the turn, meaning a hit face you never clicked. In the original game ending the turn added all the damage left on every die in play, including companion dice and dice used only in part. Keeping a weak enemy alive and ending turns without using the dice, with shields taking the hits, filled the bar in a few turns, while normal play filled it slowly.
