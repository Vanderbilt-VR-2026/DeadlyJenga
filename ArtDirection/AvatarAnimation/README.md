# Authoring avatar expressions

The Blender exporter and the Unity Editor menu exchange four normalized shape weights per frame in a fixed order. The order is BlinkLeft, BlinkRight, BrowLift, Smile. Shape names on the Unity mesh may have an importer prefix. A missing or ambiguous match stops conversion.

1. In Blender use a separate mesh object named Expression surface with the four relative shape keys above. Key their values from 0 to 1 in one action. Use the scene frame rate and whole first/last frames. Other objects can carry tracking poses for reference.
2. Run Blender in background on the saved file with `-P export_expression.py -- my-expression.json`. The exporter samples only the facial action. Its sample format has no bone, object path, event, root-motion or tracking fields.
3. Import the JSON and the single-mesh facial FBX in a Unity audition. Select both in the Project window and run **Deadly Jenga → Avatar → Create expression clip from selection**. The command writes a new .anim next to the JSON. Repeats keep previous clips.
4. Preview the clip on the facial renderer GameObject. All four curves address blend shapes on that renderer at the empty relative path. In a gameplay audition use a cosmetic leaf following the head attachment with the project's first-person visibility rules. Connecting an Animator to the player root or shipping a body clip is outside this workflow.

Use the separate full-body Blender rig for desktop/bot choreography. Its control hierarchy is for authoring only. A full-body action needs an explicit mapping to the game's procedural frame and separate testing before gameplay use. The expression converter is editor-only and doesn't install a controller, attach components, change wardrobe selection or register emotes.

The editor fixture entry point is DeadlyJenga.CandyPlayers.Editor.AvatarExpressionClips.VerifyBatch. It builds a small in-memory mesh, samples a generated expression on its cosmetic leaf and checks the bindings and moving transforms. A headset and a remote peer are separate acceptance checks for future playback integration.
