# PvP water pistol

The CompactSidearm slot uses the clear molded water pistol. The separate StockPistol retains its own art. The held model reads the avatar wardrobe tint and the existing equipment snapshot, including reload time and rounds. No extra network messages are required. The same model provides the settled pickup mesh.

The editable Blender scene and imported Generic FBX include the grip, bore and muzzle markers, stopper, refill bottle, desktop support-hand target, and fill and slosh morphs. Unity manually samples the authored refill clip against gameplay time. Partial refills begin at the current round count. Idle fill follows the magazine. Slosh uses two local morphs with no simulated fluid particles. The transparent barrel, molded grip, saturated liquid, orange trigger and blue stopper use distinct URP surfaces.

The weapon feedback listener routes accepted shots to the recorded pistol takes, muzzle flash, tracer and impact. Movement and fill select the slosh group. Reload phase selects the opening, pouring and seating cues. Audio source credits are in AudioSources/README.md.

Validation entry points: ArsenalExpansionChecks.RunPistolMotion exercises production draw, holster, depletion and reload; RunCosmeticWeapons checks tint, pickups and combat; CandyJuiceReloadChecks.Run exercises the standalone partial and interrupted pour. Desktop, separate-peer and headset evidence must be tracked separately.
