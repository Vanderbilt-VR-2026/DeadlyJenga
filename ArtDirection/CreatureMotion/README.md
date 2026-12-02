# Wildlife and map encounters

The 20 motion assets contain 250 named actions sampled from the evaluated Blender animation library. Each asset contains one material-colored mesh, the vertex positions for each sampled pose, and normalized Blender timeline cues. The Unity importer builds a shared mesh and one pose texture per action. The runtime interpolates poses on the GPU. The editable rig, material node graphs and control bones live in the authoring files. The runtime mesh uses vertex colors in a simplified lit shader.

Use Blender's background Python entry point `export_motion.py` with the source animation-library Animals directory, output directory and optional species names. Each input .blend has a matching .clips.json. Run `python ArtDirection/CreatureMotion/verify_motion.py` with NumPy to validate the packed assets and boss cues.

| Map | Wildlife | Map encounters |
| --- | --- | --- |
| Ragnarok | Copperwing bats | Surtr Swordfall |
| Gingerbread Kingdom | Lemon Peeps | Crumbquake Stomp |
| Ice Castle | Snowy owls and polar bears | Rimeback Rampage |
| Egyptian Cowboy | Crows, horses, camels and tumbleweeds | Khetri Skyfall and Calico Roundup |
| Existing island sea-life routes | Harbor gull, four dolphins and two whales | Existing map disaster profile |

World owns impact authority, GameSession selects allowed hazards and Presentation renders the replicated poses. The five boss prefabs reference the exact clip index, duration and contact phase used in the export. Calico has no attack marker. The ocean splash emitters follow the encounter timeline.

Validation entry point: `DeadlyJenga.DevTools.Editor.CreatureEncounterChecks.Run`. It enters Game in Demo, checks the local roster and map-specific catalog and launches the encounters. A damage receiver at the selected contact position witnesses strikes. Desktop visual fidelity, two-peer timing and Quest memory and frame time require independent runtime review before promotion.
