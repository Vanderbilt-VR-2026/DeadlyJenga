# Water pistol refill

The editable Blender scene includes the bottle, hinged stopper, stream and reservoir morph. The FBX contains their sampled motion. The optional CandyJuiceReload prefab creates the animated view in Play Mode.

Mount the prefab on the weapon presentation socket. Call SetColors(player, juice) on a color change. Pass normalized ammo to ShowIdle on ordinary updates. During an accepted reload, call ShowReload(startFill, targetFill, elapsedSeconds) with the same start/target throughout. Duration returns the visual duration. When gameplay supplies a different duration, multiply normalized gameplay progress by the visual duration. On cancellation call ShowIdle with the authoritative remaining ammo. The support hand can track SupportHandGrip using SupportHandWeight. The hand target is authored on the bottle.

This is a presentation prefab. The current PvP weapon selection, gameplay input, ammo accounting, networking and character hand solver are independent. The FBX transfer check imports the result into a fresh Blender scene. The targeted Unity Play Mode entry is DeadlyJenga.DevTools.Editor.CandyJuiceReloadChecks.Run.
