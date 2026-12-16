# Cloud City developer preview

## Launch

Open the Home scene in Unity 6000.3.23f1. Press Play and choose **Cloud City** below **Developer Mode**. This starts an offline local visit in Home. It leaves the normal Marina and match maps alone. Escape, gamepad Start or the left XR menu button returns home.

Use normal survivor controls. The teal parcel off the arrival lane gives a vault target. The pink stack behind it has a higher climb face. Approach a seat, counter, tap, ride or car door and look toward it. Use E, gamepad X or XR select to enter or leave. Drive with WASD or the left stick. Seats reserved for residents are unavailable.

## Source

- `codex/cloud-city-social` targets `origin/Sprint_5` from `404d5c9dad529b76335de2705ba25921a01cf0e7`.
- Evan approved the single new Core contract `ICloudCityEntry.EnterCloudCity()`. No new scene registration, packages, networking or player motor changes.
- GameSession / Session owns local visit state, loaded physical meshes, roads, active stations, schedules and collision. Presentation / Visuals owns Home entry, lighting, rendering, visitor poses and positional sound. DevTools / Editor owns the Play Mode fixture.
- The two CloudSocial Resources directories hold the compact mesh, motion, route, pose and audio assets. They are sufficient to run the visit. Editing the original Blender authoring files does not refresh them automatically. A new export must keep the binary reader and section count synchronized.
- Source history includes `81ca147b8bda6893c018d698c9c86ef2dc5ac238` (initial route), `070d3cc55dfcfae9ad3ab127b9722c794ccdcd9f` (cars and first successful visit) and `9b604510cf02820fbe3403e6a2ac0cbe1a79f744` (actions, superseded due to a test helper compile error).

## Validation

Use the editor batch method `DeadlyJenga.DevTools.Editor.CloudSocialChecks.RunBatch`. Review `Logs/Validation/CloudSocial.txt` and the City PNGs. The fixture invokes the Home button, uses synthetic input and drives the actual survivor motor. It positions the player at known obstacles for reproducible tests.

The initial Home → city → Home run on `070d3cc55dfcfae9ad3ab127b9722c794ccdcd9f` passed. Revisions `6bc5a862c7f6d3152b9fa0d81afa9cb8e2687647` and `af35ef8ddcb498d4a497fd65e2950f78e31a0309` retained traversal but failed the added virtual keyboard tests. The latter confirmed both station prompts and key state. The following revision uses explicit editor focus routing in a try/finally and separates desktop jump from station use.

The combined test passed on `cf33238986772392841d5eac857902bb7e4faaf1`. The activity capture showed the regular player overlapping the visitor. The successor hides the regular avatar during use, follows the visitor and car on desktop and leaves headset tracking in control for XR.

The rerun at `14258cff083d48ada32e4540523a644bffa55247` passed with the full visitor body active. The stairs still crowded the desktop camera at the tap. The final camera change samples both sides of the visitor to choose an unobstructed angle at interaction start.

Tested and verified on origin at `ed9b9d358c094fb2d43cafab3b7a691ae9920125` (following commit documents the result only). Unity desktop batch exited 0. Home entry was interactable. City load took 26.45 seconds on the shared editor. Grounded arrival, 227 resident colliders, 27 audio sources with clips, tap use and release, Hole Shot entry and exit, 2.30 m forward walk, vault and climb states and return to Home passed. The climb check detects actual grip, not every ledge or an enforced stationary finish. The activity capture showed one complete visitor. Five views were generated. The tap and car tests cover a sample of a much larger interaction set.

This is a developer checkpoint, outside the integrated sprint and release packages. The north castle site is empty as authored. The visitor rig and Unity materials approximate the authoring scene. Check driving around the course, every ride, storefront and household, multiplayer isolation, frame costs and memory on target hardware before promotion. No physical headset run, APK, independent multiplayer check or full Game scene regression is included in this preview.

## Apricot sky

Verified on origin/codex/cloud-city-social at d6de51f3b490aacd9504d492c19a796918e16c32, following 7c68e5396665d520ded8cf755d4b2790951d6c38. The developer visit uses an 8192 × 4096 baked panorama, with the sun aligned to the existing directional light. No Core or gameplay changes. Desktop Editor Play Mode via CloudSocialChecks.RunBatch confirmed the active 8192 × 4096 ASTC 8x8 texture, shader, population, tap, car, walking, vault, climb and Home return. Inspect City-sky and City-sun in the validation outputs. The Standalone override requests BC7. Native builds, memory and physical Quest remain unverified. This remains a developer preview.

## Bonbon Heights

Verified on origin/codex/cloud-city-social at 19e98210719c6cb33e6d709135b72fa48a4aeb4e, following the sky handoff at 67759c4e8a0fdf6af611591b23e2e030f7549215. Replaces the smooth banks in b1d3b949 and fixes the UV and animation regressions at abc935d3 and 9f130ef5. Presentation and DevTools only. Look northwest from the north cream walk. Four curved district cutouts, two banks of cloud relief meshes with baked lighting and a 3D tram form distant scenery without colliders. Keep the cloud textures and the skyline shader variants together.

CloudSocialChecks.RunBatch passed in desktop Play Mode. It verified all four textures, both cloud UV channels, seven renderers, no colliders, tram and mist displacement (2.38 m and 0.19 m), Home visit and return, walking, vault, climb, tap and car use. Review City-kingdom-north, City-kingdom-promenade and City-kingdom-detail in validation outputs. Some views are occluded by foreground shops. This is a scenic backdrop designed for island viewing. Validate stereo, transparent overdraw and frame time on Quest before promotion. No release package or integration claimed.

## Two more neighboring cities

On codex/cloud-city-social, based on origin/Sprint_5 58d42c010f1ff3b408642394ef80d06d0e8024b2. Tested and verified on origin at b093893e1533888c9f1ce5b0ca95feed9d0cb20f, superseding the partially obstructed b5985754 placement. Look southwest from the promenade near (-59, 2.68, -60) for Sorbet Pier (223 m from origin), and northeast from the gardens for Prism City (415 m). Bonbon Heights remains northwest. These are scenic cloud islands with curved artwork and animated 3D balloon and airship. Painted rides are static. No Core or gameplay changes.

CloudSocialChecks.RunBatch passed in desktop Play Mode. Both islands have five renderers, validated textures, no colliders and sampled geometry within camera range with a 110 m allowance. Balloon and airship moved 0.83 m and 4.06 m during the check. Bonbon, Home entry and return, vehicle, tap, walking, vault and climb passed. Review City-pier-terrace, City-pier-detail, City-prism-walk and City-prism-detail. Buildings block some views. Pending shared integration, Quest stereo, frame time and package verification.

## Moving horizon

Verified on origin/codex/cloud-city-social at 181284d5733aec9cef994fbb1431572bd71c164d following b73b231b4e7cd71644dd4e075c70e2a9cfa1212c. The viewing directions above describe arrival. All three scenic islands turn together around Cloud City at 0.5 degrees per second while remaining oriented toward the center. Sorbet Pier, Bonbon Heights and Prism City rise and fall by up to 1.5, 2.1 and 2.8 meters from their rest heights over 21, 27 and 32 seconds respectively. No Core change.

Desktop CloudSocialChecks.RunBatch passed. During 1.16 seconds the islands rotated 0.577 to 0.578 degrees with measured vertical motion and no radial drift to four decimal places. Horizontal footprint bounds including mist and vehicle paths give at least 175 m between islands. Shared yaw preserves that clearance for the full cycle. A separate 7,201-position mathematical sweep checked the center paths. Vehicle and mist motion relative to each island, traversal and Home return passed. The editor sample was not a full 12-minute visit. Local scenery can obscure the view. Shared integration and physical headset comfort and performance remain pending.

## Cloud and architecture finishes

The offline preview on origin/codex/cloud-city-social builds on 983d0d244bda293b45cb5ef9c4ffa02ee2985858. Desktop-tested runtime 02d1530458efcf19567b7ff83f20bd6103f935ea supersedes 9240aacb and e26d7000 for review against Sprint_5. No Core changes.

Patisserie.bytes contains a gzip stream of records. Each has little-endian int32 name length and vertex count, UTF-8 mesh label and two bytes per vertex for occlusion and material class. Zero label length ends the file. Rebuild when the Part meshes or palette change, including vertex reorderings. The bake uses 24 hemisphere-filtered ray directions with 1.6 m falloff against static meshes. Classes 0 through 7 select standard, metal, lit pane, lamp, glass, chocolate, biscuit and spectrum. Class 8 is reserved for the 3D cloud shell. Reflections use the sky panorama. The renderer approximates Blender finishes and preserves collision meshes.

CloudSocialChecks.RunBatch passed in desktop Play Mode at the runtime revision above with 12 shore sectors, 1,589 meshes with finish channels, 227 residents, three moving kingdoms, tap, vehicle, walking, vaulting, climbing and exit. Review the shore, square, glasshouse and overview views. Shared integration, full Game scene regression, APK and physical Quest performance including cloud overdraw remain pending.

## Street and façade lighting

Tested runtime on origin/codex/cloud-city-social at 45b55818ee9265fc831e0d933eb1bf22283ff124, starting from 8f3d0b3dd46b7acf74631372318b2ddb1a167f5b. Supersedes 47d5ecd9 and 7985b60c for Sprint_5 review. No new Core contract.

Presentation samples Terrace (200 m street projection, world XZ centered at the origin, rays at 3.07 m), Marzipan (64 slices at 3 per meter, packed eight across, RGB proximity, warm spill and directional occlusion) and Panels (eight baked district panoramas). Rebuild when changing building footprints, height or sun direction. Wicks holds 1,884 float4 lamp centers and sizes rendered as one additive mesh. The desktop camera enables SMAA, bloom, grading and vignette during the visit. This post pass is disabled for mobile and XR. The GameSession Candy resource changes only the two peppermint detail levels, retaining the frame and palette layout. No movement or collision edits.

CloudSocialChecks.RunBatch passed in desktop Play Mode with 227 residents. The test checks lighting bindings, camera state, a peppermint mesh, orbit separation, tap, driving, walking, vault, climb and exit. Review the square, shopfront, peppermint-resident, midway and glasshouse views. The review camera uses a 1600 by 900 target requesting 4x MSAA. The live rendering cost on Quest, all interiors, multiplayer and APK remain unverified. No shared branch integration performed.

## Plaza interiors and orchard detail

Desktop Play Mode passed on origin/codex/cloud-city-social at d42654bf268e5aec883f4766d63470bd140d2fbc for Sprint_5 review. This supersedes the intermediate 8ebbb2688034cc3bfe4f2da61a90e5a408adf071 pass and builds on 1a3c782e8ee4189af1e393c1f2f90d40d603a7ba. Presentation and DevTools only. No new Core contract or collision changes.

Garden.bytes holds 2,319 little-endian records, each nine floats (world center, radii and outward direction) followed by four sRGB color bytes. Regenerate from static orchard, bed and border clusters when their layout changes. The base meshes remain visible. Extra crowns, leaves and flowers switch on at 29 m and off at 33 m from each section. Preserve the ten shop collection labels, the Plaza job suffixes and the order of the ten footprint slots when changing shop layout. The shader uses local ceiling and counter lighting with soft projected shopper shadows. These approximate the light fixtures without adding realtime lights.

Run CloudSocialChecks.RunBatch from DevTools. Compare City-orchard, City-gelato, City-mint, City-jelly and City-sugar-post with the matching -before captures. Both views are rendered in the same frame with the added detail disabled then enabled. The check moves the survivor to the shop entrances and uses a separate review camera. All ten interiors, 29 lit residents, ten shopper positions, 20 of 87 orchard sections at arrival, 227 total residents, kingdom movement, tap, car, walk, vault, climb and Home return passed. These samples do not cover every pose or room. Shared integration, full Game regression, multiplayer, APK, mobile shader cost and physical Quest remain unverified.

## Honeycomb and the plaza streets

Cloud City desktop preview on origin/codex/cloud-city-social, tested at 8b172c94d8f85adf0f871a1dddeebe07138dae27 from 99fd03e22a4e6034d221f58fdbb9e8e424021d5e. Supersedes cb9b0a65 and c2187c00. The intermediate 82ec5fec had a duplicate test variable, corrected in the tested revision. For Sprint_5 review only. No Core or gameplay changes.

Presentation adds one distance-culled visual mesh per shop or cottage. Keep CloudView.Streets placement, eaves and the Cinnamon scrolls color selection aligned with the Blender files. Island Pavers and Promenade labels select embossed cocoa and enamel inlays. The closest eight pedestrians within 20 meters can contribute analytic contact shadows. This limits shader work and does not simulate individual feet or full cast shadows.

Desktop CloudSocialChecks.RunBatch passed. It found 21 collider-free trim batches, eleven roof finishes, twelve street meshes and ninety roaming residents. The tracked resident moved 0.486 m between samples. All ten interiors, 227 total residents, moving kingdoms, tap, vehicle, walk, vault, climb and Home return passed. Compare City-cottages, boutique, cornice, gable, drive, walkway, esplanade and footsteps with each -plain version. These are same-frame effect toggles using the review camera. Shared integration, Game scene, mobile shader cost, physical Quest, multiplayer and APK pending.
