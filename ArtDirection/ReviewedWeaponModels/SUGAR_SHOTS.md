# Sugar Shots gameplay review

The Guns branch `codex/sugar-four` targets `origin/Sprint_5` from `404d5c9dad529b76335de2705ba25921a01cf0e7`. The initial published checkpoint was `d0053b80adc55dc2d6ea9dcdb0c48f442848ba2a`. Use the follow-up containing this note for manual drops and demo loadouts. The branch is for review by the integration owner.

Evan approved just the four appended Core IDs and their four specification rows. Clients need the same equipment table. No new packet fields. The existing candy variant integer on actions represents a zero-based candy index for Diner Dash, Banana Split and Cherry Twist. Banana Split carries it through projectile flight and impact. Equipment and pickup state keep their existing round count.

The runtime meshes, icons and mono clips are included. To rebuild meshes use Blender 5.3 in background with `export_sugar_shots.py` and arguments after `--` for the directory containing the A through D Blender masters and the CandyPlayers Resources directory. Preserve the named subassemblies, globe order and frame-one pose. Recheck tint order in CandyArsenalEffects if the balls move.

| ID | Equipment | Visual review |
| --- | --- | --- |
| 30 | Maple Waffle Six | Six steps and a lift during reload |
| 31 | Diner Dash Long | Check full, partial, last pop, chime and full refill |
| 32 | Banana Split | Mint, cherry vanilla and strawberry advance, then an empty spoon |
| 33 | Cherry Twist Bonbon | Two bursts of eight endpoints with opposite foil turns |

Run `DeadlyJenga.DevTools.Editor.ArsenalExpansionChecks.RunSugarShots` for desktop Play Mode. Check the SugarShots report. Independently compare owner and peer with opposite hands, partial drops, re-equips, shot colors, impact audio, depleted pickups, and restoration after reload. Verify the transparent globe on Quest and profile its individual draws. A desktop pass does not establish physical fit, audio balance, independent networking or inclusion in a build.

The initial d0053b80 desktop run passed 64 checks with zero runtime errors. The follow-up adds manual drops, authored pickups and demo grants, with two additional drop assertions per item.
