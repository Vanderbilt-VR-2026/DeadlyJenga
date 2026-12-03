# Seaside Souvenirs in the Marina lobby

The source is the Mayhem Marina Lobby Canopy Blender scene, SHA-256 `1c2d81862496686759fa37161a7ec036c0879b067ba982d3cbe8c04fc333ccf8`. The playable Unity asset is self-contained. To regenerate it with Blender 5.3, run `blender -b "<Canopy.blend>" -P export_studio.py -- "<project>/Assets/_DeadlyJenga/Presentation/Resources/MayhemMarina/Studio"`.

The normal Marina build uses the studio shell, open storefront, lettering, chandeliers, merchandise, dressed figures and fixtures. The original Unity pod track, moving suits and wardrobe interaction remain live. The local planting pass uses the Blender leaf and wood finishes. Distant planting uses its existing materials. The main sailcloth uses the existing Blender canopy mesh and shader.

The Unity finishes use tile samples from the Blender material graphs, with URP lighting at the shop practicals. The roof, windows, open doors and aisles use the attached shop's coordinates. Static floor, wall and fixture shapes are handed to the existing lobby floor API. `MayhemMarina.UseBlenderArt` selects the existing procedural fallback for comparisons before building.

The wood, enamel, marble and candy finishes use the Blender coat weight and roughness. The damask uses its procedural metallic thread mask. Four directional display lights follow the Blender shelf fixtures. Glass uses the room reflection and lets light into the cases. Run `bake_shop_reflection.py` with the same Blender source and output directory to regenerate the linear HDR panorama. Unity filters it for the shop's local reflection probe at import time.

For the focused review, run `DeadlyJenga.DevTools.Editor.MarinaBlenderArtCapture.RunShop`. Compare its 1440 × 900 storefront, entrance and checkout captures with Blender realism views 01, 02 and 06. The fixture also moves the survivor controller across the entrance and exercises the wardrobe and suit pods.

Review the exact feature revision in desktop Lobby Play Mode with `DeadlyJenga.DevTools.Editor.MarinaBlenderArtCapture.Run`. It exercises the entrance, counter collision, moving pods, wardrobe open/close and material binding, and captures the plaza, shop and local foliage. Full wardrobe outfit selection and persistence have a separate scenario in `WardrobeCloseoutChecks.Run`. Visual parity with Cycles, headset performance and shared-target integration require separate review.
