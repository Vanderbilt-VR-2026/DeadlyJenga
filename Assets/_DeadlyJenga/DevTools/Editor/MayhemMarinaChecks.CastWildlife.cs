using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeadlyJenga.CandyArt.Marina;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    // Quest playtest Q26 (Marina cast), Q28 (land wildlife) and Q29 (sea creatures) in the actual Marina.
    // Batch entry: MayhemMarinaChecks.RunCastWildlife. Measured values are written to the report.
    public static partial class MayhemMarinaChecks
    {
        public static void RunCastWildlife()
        {
            SessionState.SetBool(Key + "CastWildlife", true);
            RunLayout(false);
        }

        public static void RunResidentReview()
        {
            SessionState.SetBool(Key + "ResidentReview", true);
            RunLayout(false);
        }

        public static void RunVacuumUniformReview()
        {
            SessionState.SetBool(Key + "VacuumUniformReview", true);
            RunLayout(false);
        }

        static IEnumerator CheckVacuumUniform(IslandLobby lobby)
        {
            var cleaner = lobby.transform.Find("Marina resident CustodianVacuum");
            var janitor = lobby.transform.Find("Marina resident Janitor");
            Soft(cleaner && janitor, "The vacuum custodian and original janitor are present");
            if (!cleaner || !janitor) yield break;

            Material ActiveFinish(Transform resident, string name) => resident.GetComponentsInChildren<SkinnedMeshRenderer>()
                .SelectMany(model => model.sharedMaterials.Where((material, index) => material && model.sharedMesh &&
                    index < model.sharedMesh.subMeshCount && model.sharedMesh.GetIndexCount(index) > 0 && material.name.Contains(name)))
                .FirstOrDefault();
            foreach (string finish in new[] { "Sage workwear duck canvas", "Spruce coverall binding", "Blackcurrant lacquer" })
            {
                var original = ActiveFinish(janitor, finish);
                Soft(original && original == ActiveFinish(cleaner, finish), $"Both custodians share original Janitor finish {finish}");
            }
            Soft(!ActiveFinish(cleaner, "Custodian candy face"), "The vacuum custodian has no eye, brow or mouth geometry in its imported renderer");
            var mount = cleaner.GetComponentsInChildren<MeshFilter>()
                .SingleOrDefault(filter => filter.name == "Attachment - LongNose");
            var standard = DeadlyJenga.CandyPlayers.CandyAccessoryMeshes.Get(AvatarAccessory.LongNose);
            Soft(mount && mount.sharedMesh == standard && mount.transform.parent.name == "Head",
                "The sole nose uses the same player accessory mesh and animated Head mount");
            if (mount)
            {
                float position = Vector3.Dot(mount.transform.forward, cleaner.forward);
                Soft(position > .75f && DeadlyJenga.Characters.MarinaCast.IsSkin(mount.GetComponent<MeshRenderer>().sharedMaterial),
                    $"The long nose faces forward and uses the original glossy skin finish ({position:F3})");
            }
            var motion = cleaner.GetComponentInChildren<Animation>();
            Soft(ActiveFinish(cleaner, "Custodian vacuum enamel") && motion && motion.GetClip("Carry") && motion.GetClip("Perform"),
                "The vacuum and imported movement and work clips are present");
            var first = cleaner.position;
            var vacuumBone = cleaner.GetComponentsInChildren<Transform>().FirstOrDefault(node => node.name == "Mop");
            var toolPosition = vacuumBone ? vacuumBone.position : Vector3.zero;
            float deadline = Time.realtimeSinceStartup + 25f;
            bool roamed = false, enteredWork = false;
            while ((!roamed || !enteredWork) && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
                roamed |= (cleaner.position - first).sqrMagnitude > .01f;
                enteredWork = motion && motion.IsPlaying("Perform") && motion["Perform"].weight > .9f &&
                    vacuumBone && (vacuumBone.position - toolPosition).sqrMagnitude > .000025f;
            }
            Soft(roamed && enteredWork, "The real custodian roams then visibly operates the vacuum in live Marina");
            yield return CheckResidentBodies(lobby, new[] { janitor, cleaner });
        }

        public static void RunDrifterTailoredReview()
        {
            SessionState.SetBool(Key + "DrifterTailoredReview", true);
            RunResidentReview();
        }

        static IEnumerator CheckResidentReview(IslandLobby lobby)
        {
            bool tailored = SessionState.GetBool(Key + "DrifterTailoredReview", false);
            SessionState.SetBool(Key + "DrifterTailoredReview", false);
            var roles = tailored ? new[] { "Cashier", "Drifter" } :
                new[] { "Cashier", "Drifter", "Worker", "Guitar", "Trumpet", "Violin" };
            var residents = roles.Select(role => lobby.transform.Find("Marina resident " + role)).ToArray();
            Soft(residents.All(r => r), "All residents requested for the focused visual review are present");
            if (residents.Any(r => !r)) yield break;
            yield return CheckResidentBodies(lobby, residents, tailored);
            CheckCashierContact(lobby, residents[0]);
        }

        static void CheckCashierContact(IslandLobby lobby, Transform cashier)
        {
            var player = lobby.Player;
            var controller = player?.gameObject.GetComponent<CharacterController>();
            var body = cashier.GetComponent<CapsuleCollider>();
            Soft(body && !body.isTrigger && body.attachedRigidbody && body.attachedRigidbody.isKinematic,
                "Cashier has a solid torso capsule and kinematic body");
            Soft(controller, "The actual lobby survivor has its normal CharacterController");
            if (!body || !controller) return;

            var original = new Pose(player.transform.position, player.transform.rotation);
            var counterPosition = cashier.position;
            var seen = player.gameObject.AddComponent<MarinaCashierContactProbe>();
            seen.Expected = body;
            try
            {
                for (int angle = 0; angle < 360 && !seen.Touched; angle += 45)
                {
                    var towardPlayer = Quaternion.AngleAxis(angle, Vector3.up) * lobby.transform.forward;
                    float reach = body.radius * body.transform.lossyScale.x + controller.radius + .28f;
                    var start = body.bounds.center + towardPlayer * reach;
                    if (!Physics.Raycast(start + Vector3.up, Vector3.down, out var floor, 2.1f,
                        1 | (1 << Layers.Surface), QueryTriggerInteraction.Ignore) ||
                        Mathf.Abs(floor.point.y - counterPosition.y) > .14f)
                        continue;
                    if (!Physics.Raycast(start, -towardPlayer, out var first, reach,
                        ~(1 << controller.gameObject.layer), QueryTriggerInteraction.Ignore) || first.collider != body)
                        continue;
                    player.Place(floor.point + Vector3.up * .025f, Quaternion.LookRotation(-towardPlayer));
                    Physics.SyncTransforms();
                    controller.Move(-towardPlayer * reach);
                }
                Soft(seen.Touched && Vector3.Distance(counterPosition, cashier.position) < .005f,
                    "The real CharacterController collides with the cashier's exact torso collider and leaves her in place");
            }
            finally
            {
                Object.Destroy(seen);
                player.Place(original.position, original.rotation);
            }
        }

        // Writes a FAIL line and carries on, so one bad sample does not hide the remaining checks.
        static void Soft(bool value, string message)
        {
            if (!value) failed = true;
            Note((value ? "PASS " : "FAIL ") + message);
        }
        static void Note(string line) { File.AppendAllText(Report, line + "\n"); Debug.Log(line); }

        static IEnumerator CheckCastWildlife(IslandLobby lobby)
        {
            var player = lobby.Player.transform;
            float playerHeight = Height(player.gameObject);
            Note($"PLAYER height={playerHeight:F2}");
            var animals = lobby.GetComponentsInChildren<DeadlyJenga.Wildlife.IslandAnimal>().ToArray();
            var start = animals.Select(a => a.DistanceTravelled).ToArray();
            var startPos = animals.Select(a => a.transform.position).ToArray();

            // Cast: every resident must actually animate, be heard and stand at player scale.
            var residents = lobby.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("Marina resident ")).ToArray();
            Soft(residents.Length == 13, $"Thirteen Marina residents ({residents.Length})");
            var poses = new Dictionary<Transform, Vector3[]>();
            foreach (var r in residents)
            {
                var bones = r.GetComponentsInChildren<SkinnedMeshRenderer>(true).SelectMany(s => s.bones).Where(b => b).Distinct().ToArray();
                poses[r] = bones.Select(b => r.InverseTransformPoint(b.position)).ToArray();
                var anim = r.GetComponentInChildren<Animation>(true);
                var clips = anim ? string.Join(",", anim.Cast<AnimationState>().Select(s => $"{s.name}:{s.length:F1}s")) : "none";
                var source = r.GetComponent<AudioSource>();
                Note($"RESIDENT {r.name} height={Height(r.gameObject):F2} renderers={r.GetComponentsInChildren<Renderer>(true).Length} " +
                     $"bones={bones.Length} culling={(anim ? anim.cullingType.ToString() : "-")} clips={clips} " +
                     $"audio={(source ? $"min{source.minDistance} max{source.maxDistance} {source.rolloffMode}" : "none")}");
            }

            yield return CheckResidentBodies(lobby, residents);

            // Sea life: where the creatures swim relative to the lobby, and whether their recordings load.
            var sea = lobby.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Marina sea life");
            foreach (var name in new[] { "Skipper_call", "Skipper_breach", "Pebble_reentry-splash", "Polaris_blow", "Polaris_fluke-slap", "Polaris_submerge" })
                Note($"SEA clip {name} loaded={(bool)Resources.Load<AudioClip>("CandyAudio/" + name)}");

            float seaWatch = Time.realtimeSinceStartup + 40, maxDolphin = 0, minDolphin = float.MaxValue;
            // Bone motion is sampled all the way through: the loops are whole seconds long, so two
            // snapshots 40 s apart land on the same frame and would hide any motion.
            var motion = residents.ToDictionary(r => r, r => 0f);
            var skeletons = residents.ToDictionary(r => r, r => r.GetComponentsInChildren<SkinnedMeshRenderer>(true).SelectMany(s => s.bones).Where(b => b).Distinct().ToArray());
            while (Time.realtimeSinceStartup < seaWatch)
            {
                foreach (var r in residents)
                {
                    var bones = skeletons[r];
                    var before = poses[r];
                    for (int i = 0; i < Mathf.Min(bones.Length, before.Length); i++)
                        motion[r] = Mathf.Max(motion[r], (r.InverseTransformPoint(bones[i].position) - before[i]).magnitude);
                }
                if (sea)
                    foreach (Transform t in sea)
                        if (t.name == "Dolphin" && t.gameObject.activeInHierarchy)
                        {
                            // Measured from the sea-life ring's centre, not the player: dolphins swim, so one
                            // run's distance to the player says little.
                            float d = Vector2.Distance(new Vector2(t.position.x, t.position.z), new Vector2(sea.position.x, sea.position.z));
                            maxDolphin = Mathf.Max(maxDolphin, d); minDolphin = Mathf.Min(minDolphin, d);
                        }
                yield return Wait(.25f);
            }
            float playerOffset = sea ? Vector2.Distance(new Vector2(sea.position.x, sea.position.z), new Vector2(player.position.x, player.position.z)) : 0;
            Note($"SEA dolphins seen {minDolphin:F0}-{maxDolphin:F0} m from the ring centre; player {playerOffset:F0} m from it");
            var cue = DeadlyJenga.CandyAudio.CandyWildlifeAudio.BeachCue(DeadlyJenga.CandyAudio.CandyWildlifeAudio.BeachCall.DolphinBreach);
            // Pods start 0.8-1.25x the 115 m far ring and may drift to 1.5x, plus their 20 m leap.
            Soft(maxDolphin > 0 && maxDolphin < 200 && cue.maxDistance > maxDolphin + playerOffset,
                $"Dolphins stay in their ring ({minDolphin:F0}-{maxDolphin:F0} m) and their calls carry to {cue.maxDistance} m");

            foreach (var r in residents)
            {
                float moved = motion[r];
                var anim = r.GetComponentInChildren<Animation>(true);
                string playing = anim ? string.Join(",", anim.Cast<AnimationState>().Where(s => anim.IsPlaying(s.name)).Select(s => s.name)) : "";
                Note($"RESIDENT {r.name} bone motion over 40s={moved:F3} m playing={playing}");
                // The Drifter lounges with a slow sway, so a smaller reach still means it is moving.
                Soft(anim && anim.cullingType == AnimationCullingType.AlwaysAnimate && moved > (r.name.EndsWith("Drifter") ? .015f : .05f), $"{r.name} actually animates ({moved:F3} m)");
                if (r.name.EndsWith("Cashier") || r.name.EndsWith("Worker"))
                {
                    // Q87: the host is scaled now, so the capsule is measured in world metres.
                    var c = r.GetComponent<CapsuleCollider>();
                    float world = c ? c.height * c.transform.lossyScale.y : 0;
                    Soft(c && world > .5f && world < .95f, $"{r.name} is gift-shop size ({world:F2} m capsule in the world)");
                }
            }
            var band = residents.First(r => r.name.EndsWith("Trumpet")).GetComponent<AudioSource>();
            Soft(band && band.minDistance >= 6 && band.maxDistance >= 30, "Mariachi set carries across the plaza");

            for (int i = 0; i < animals.Length; i++)
            {
                var a = animals[i];
                Note($"WILD {a.Species} travelled={a.DistanceTravelled - start[i]:F1} m net={Vector3.Distance(startPos[i], animals[i].transform.position):F1} " +
                     $"at={lobby.transform.InverseTransformPoint(animals[i].transform.position)}");
                bool moving = a.DistanceTravelled - start[i] > 2;
                if (!moving) DescribeStuckAnimal(lobby, a, startPos[i]);
                if (a.Species != "tortoise") Soft(moving, $"{a.Species} keeps moving");
            }
            var spots = animals.Select(a => lobby.transform.InverseTransformPoint(a.transform.position)).ToArray();
            int west = spots.Count(p => p.x < -18);
            Soft(west <= 4 && spots.Max(p => p.x) - spots.Min(p => p.x) > 20, $"Wildlife spreads along the beach ({west} on the west shore)");
        }

        // Why an animal stayed put: where it started, its goal, the ground under it and what the beach
        // rules say about the ground around it (the same tests its motor uses).
        static void DescribeStuckAnimal(IslandLobby lobby, DeadlyJenga.Wildlife.IslandAnimal a, Vector3 startWorld)
        {
            const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            var population = a.GetComponentInParent<DeadlyJenga.Wildlife.IslandWildlife>();
            var beachFloor = typeof(DeadlyJenga.Wildlife.IslandWildlife).GetMethod("BeachFloor", any);
            var goal = (Vector3)typeof(DeadlyJenga.Wildlife.IslandAnimal).GetField("goal", any).GetValue(a);
            var root = lobby.transform;
            var feet = a.transform.position;
            int mask = 1 | (1 << Layers.Block) | (1 << Layers.Surface);
            string Ground(Vector3 p) => Physics.Raycast(p + Vector3.up * 2.7f, Vector3.down, out var hit, 3.4f, mask, QueryTriggerInteraction.Ignore)
                ? $"{hit.collider.name} y={root.InverseTransformPoint(hit.point).y:F2} n={hit.normal.y:F2}" : "none";
            Note($"STUCK {a.Species} start={root.InverseTransformPoint(startWorld)} now={root.InverseTransformPoint(feet)} goal={root.InverseTransformPoint(goal)} " +
                 $"ground={Ground(feet)} decisions={a.Decisions}");
            for (int d = 0; d < 8; d++)
            {
                var direction = Quaternion.Euler(0, d * 45, 0) * Vector3.forward;
                var line = $"STUCK {a.Species} {d * 45:000} deg:";
                foreach (float reach in new[] { .55f, 1.3f, 3f })
                {
                    var probe = feet + direction * reach;
                    var args = new object[] { probe, null };
                    bool ok = population && beachFloor != null && (bool)beachFloor.Invoke(population, args);
                    line += $" {reach:F2}m beach={ok} ground=({Ground(probe)})";
                }
                bool blocked = Physics.SphereCast(feet + Vector3.up * .6f, .25f, direction, out var wall, 1.3f, mask, QueryTriggerInteraction.Ignore);
                Note(line + (blocked ? $" blocked by {wall.collider.name} at {wall.distance:F2}" : " clear"));
            }
        }

        // Q87: every resident's head top is within 10% of the player's standing height (the seated
        // Drifter a bit lower), the orange clerk's head is solid from the front, and each face is captured.
        static IEnumerator CheckResidentBodies(IslandLobby lobby, Transform[] residents, bool tailoredDrifter = false)
        {
            float player = lobby.Player is IMovementState motor && motor.Height > .2f ? motor.Height : .85f;
            Note($"PLAYER standing height (IMovementState)={player:F2}");
            var output = new CaptureOutput("marina-residents-q87");
            var camera = new GameObject("Resident capture camera").AddComponent<Camera>();
            camera.fieldOfView = 40;
            camera.nearClipPlane = .02f;
            var texture = new RenderTexture(900, 900, 24) { antiAliasing = 4 };
            camera.targetTexture = texture;
            var picture = new Texture2D(900, 900, TextureFormat.RGB24, false);
            try
            {
                foreach (var r in residents)
                {
                    bool worker = r.name.EndsWith("Worker"), drifter = r.name.EndsWith("Drifter");
                    var skin = new List<Vector3>();
                    var all = new List<Vector3>();
                    var skinTriangles = new List<(Vector3 a, Vector3 b, Vector3 c)>();
                    foreach (var s in r.GetComponentsInChildren<SkinnedMeshRenderer>(false))
                    {
                        if (!s.enabled || !s.sharedMesh) continue;
                        // Skin the vertices ourselves with the live bones (BakeMesh came out in the wrong
                        // space for these nested-scale FBX rigs), so the positions are exact world metres.
                        var source = s.sharedMesh;
                        var v = SkinnedWorld(s, source);
                        all.AddRange(v);
                        var slots = s.sharedMaterials;
                        for (int m = 0; m < Mathf.Min(slots.Length, source.subMeshCount); m++)
                        {
                            if (!DeadlyJenga.Characters.MarinaCast.IsSkin(slots[m])) continue;
                            var t = source.GetTriangles(m);
                            for (int k = 0; k < t.Length; k += 3)
                            {
                                skinTriangles.Add((v[t[k]], v[t[k + 1]], v[t[k + 2]]));
                                skin.Add(v[t[k]]); skin.Add(v[t[k + 1]]); skin.Add(v[t[k + 2]]);
                            }
                        }
                    }
                    float floor = r.position.y;
                    float skinTop = skin.Count > 0 ? skin.Max(p => p.y) - floor : 0;
                    float wholeTop = all.Count > 0 ? all.Max(p => p.y) - floor : 0;
                    // The Worker is measured to the top of its hair, the others to the top of the head.
                    float head = worker ? wholeTop : skinTop;
                    float ratio = head / player;
                    Note($"RESIDENT {r.name} head top={head:F2} m (skin {skinTop:F2}, whole {wholeTop:F2}) = {ratio:P0} of the player; scale={r.lossyScale.y:F3}");
                    if (r.name.EndsWith("CustodianScrub"))
                        Soft(ratio is > .40f and < .80f, $"{r.name} stays at kneeling scale ({ratio:P0} of standing height)");
                    else if (drifter)
                        Soft(ratio is > .6f and < 1f, $"{r.name} sits at player scale (seated head {ratio:P0} of the player's standing height)");
                    else
                        Soft(Mathf.Abs(ratio - 1) <= .1f, $"{r.name} stands as tall as the player ({head:F2} m vs {player:F2} m, {ratio:P0})");

                    // The head: skin above the neck, centred under the top of the head.
                    var forward = r.forward; forward.y = 0; forward.Normalize();
                    float neck = floor + skinTop - .32f * player;
                    var headTriangles = skinTriangles.Where(t => (t.a.y + t.b.y + t.c.y) / 3 > neck).ToList();
                    var center = headTriangles.Count > 0
                        ? headTriangles.Aggregate(Vector3.zero, (sum, t) => sum + (t.a + t.b + t.c) / 3) / headTriangles.Count
                        : r.position + Vector3.up * head * .9f;
                    var eye = center + forward * .8f + Vector3.up * .03f;
                    // Every head is measured (the log compares them); the orange clerk is the one that must pass.
                    var near = headTriangles.Where(t => Vector3.Dot((t.a + t.b + t.c) / 3 - center, forward) > .01f).ToList();
                    int facing = near.Count(t => Vector3.Dot(Vector3.Cross(t.b - t.a, t.c - t.a), eye - (t.a + t.b + t.c) / 3) > 0);
                    float share = near.Count > 0 ? facing / (float)near.Count : 0;
                    var meshes = string.Join(", ", r.GetComponentsInChildren<SkinnedMeshRenderer>(false).Where(s => s.sharedMesh).Select(s => s.sharedMesh.name));
                    Note($"RESIDENT {r.name} head: {headTriangles.Count} skin triangles, {near.Count} on the front half, {facing} face the camera ({share:P0}); meshes {meshes}");
                    if (worker)
                    {
                        Soft(r.GetComponentsInChildren<SkinnedMeshRenderer>(false).Any(s => s.enabled && s.sharedMaterials.Any(DeadlyJenga.Characters.MarinaCast.IsSkin)),
                            $"{r.name} head renderer is present and enabled");
                        Soft(headTriangles.Count > 100 && share >= .8f, $"{r.name} head is solid from the front ({share:P0} of the front-half skin faces the viewer)");
                    }

                    camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(center - eye));
                    yield return null;
                    camera.Render();
                    RenderTexture.active = texture;
                    picture.ReadPixels(new Rect(0, 0, 900, 900), 0, 0);
                    picture.Apply();
                    RenderTexture.active = null;
                    string name = "q87-face-" + r.name.Replace("Marina resident ", "").ToLowerInvariant();
                    string path = output.PathFor(name + ".png");
                    File.WriteAllBytes(path, picture.EncodeToPNG());
                    output.Add(path, name, "image", 900, 900);
                    Note("CAPTURE FILE " + Path.GetFullPath(path));
                }

                // Capture the Drifter and original band from both sides; take the
                // others from the front to review player-relative proportions.
                foreach (var r in residents)
                {
                    string role = r.name.Replace("Marina resident ", "").ToLowerInvariant();
                    bool twoSides = role is "drifter" or "guitar" or "trumpet" or "violin";
                    var forward = Vector3.ProjectOnPlane(r.forward, Vector3.up).normalized;
                    bool vacuum = role == "custodianvacuum";
                    var center = r.position + Vector3.up * player * (role == "drifter" ? .42f : vacuum ? .46f : .52f);
                    bool timedDrifter = tailoredDrifter && role == "drifter";
                    int[] viewpoints = timedDrifter ? new[] { 1, -1, 2, 5, 6, 7 } :
                        role == "drifter" ? new[] { 1, -1, 2 } :
                        vacuum ? new[] { 1, 3, 4 } : twoSides ? new[] { 1, -1 } : new[] { 1 };
                    var pose = timedDrifter ? r.GetComponentInChildren<Animation>() : null;
                    var bottle = timedDrifter ? r.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == "Bottle") : null;
                    Quaternion BottleAngle() => bottle ? Quaternion.Inverse(r.rotation) * bottle.rotation : Quaternion.identity;
                    Quaternion idleBottle = BottleAngle();
                    foreach (int side in viewpoints)
                    {
                        if (timedDrifter && (side == 1 || side is 6 or 7))
                        {
                            string clip = side == 1 ? "Idle" : "Accent";
                            bool Posed()
                            {
                                if (!pose || !pose.IsPlaying(clip) || pose[clip].weight < .84f) return false;
                                if (side == 1) return true;
                                float phase = Mathf.Repeat(pose[clip].normalizedTime, 1);
                                bool selectedPoint = side == 6 ? phase is > .13f and < .38f : phase is > .60f and < .90f;
                                return selectedPoint && bottle && Quaternion.Angle(idleBottle, BottleAngle()) > 12f;
                            }
                            float deadline = Time.realtimeSinceStartup + 16f;
                            while (!Posed() && Time.realtimeSinceStartup < deadline) yield return null;
                            Soft(Posed(), $"The actual Drifter reaches {clip} animation for view {side}" +
                                (side == 1 ? "" : $" with bottle rotated {Quaternion.Angle(idleBottle, BottleAngle()):F1} degrees from idle"));
                            if (side == 1) idleBottle = BottleAngle();
                        }

                        var direction = side switch
                        {
                            2 => Quaternion.Euler(0, 138, 0) * forward,
                            3 => Quaternion.Euler(0, 52, 0) * forward,
                            5 or 6 => Quaternion.Euler(0, -89, 0) * forward,
                            7 => Quaternion.Euler(0, 122, 0) * forward,
                            _ => forward * side
                        };
                        const int environment = 1 << Layers.Surface;
                        float distance = 1.75f;
                        if (Physics.Raycast(center, direction, out var wall, distance, environment,
                            QueryTriggerInteraction.Ignore))
                            distance = Mathf.Max(.36f, wall.distance - .14f);
                        var eye = side switch
                        {
                            3 => center + forward * 1.28f + r.right * .94f + Vector3.up * .26f,
                            4 => center + forward * 1.04f - r.right * .9f + Vector3.up * .21f,
                            _ => center + direction * distance + Vector3.up * (side >= 5 ? .15f : .04f)
                        };
                        camera.fieldOfView = side is 3 or 4 ? 43f : distance < 1.0f ? 63f : 44f;
                        camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(center - eye));
                        yield return null;
                        camera.Render();
                        RenderTexture.active = texture;
                        picture.ReadPixels(new Rect(0, 0, 900, 900), 0, 0);
                        picture.Apply();
                        RenderTexture.active = null;
                        string facing = side switch
                        {
                            -1 => "back",
                            2 => "rear-quarter",
                            3 => "work-quarter",
                            4 => "operator-side",
                            5 => "idle-profile",
                            6 => "accent-profile",
                            7 => "accent-rear-quarter",
                            _ => "front"
                        };
                        string name = $"q87-body-{role}-{facing}";
                        string path = output.PathFor(name + ".png");
                        File.WriteAllBytes(path, picture.EncodeToPNG());
                        output.Add(path, name, "image", 900, 900);
                        Note($"CAST torso view {role}/{facing} camera distance={distance:F2} m");
                        Note("CAPTURE FILE " + Path.GetFullPath(path));
                    }
                }
                output.Finish(false);
            }
            finally
            {
                camera.targetTexture = null;
                Object.Destroy(camera.gameObject);
                Object.Destroy(texture);
                Object.Destroy(picture);
            }
        }

        // World positions of a skinned mesh's vertices this frame: weighted bone matrices times bind poses.
        static Vector3[] SkinnedWorld(SkinnedMeshRenderer s, Mesh mesh)
        {
            var vertices = mesh.vertices;
            var weights = mesh.boneWeights;
            var binds = mesh.bindposes;
            var bones = s.bones;
            if (weights.Length != vertices.Length || bones.Length == 0)
                return vertices.Select(s.transform.TransformPoint).ToArray();
            var matrices = new Matrix4x4[bones.Length];
            for (int b = 0; b < bones.Length; b++)
                matrices[b] = (bones[b] ? bones[b].localToWorldMatrix : s.transform.localToWorldMatrix) * (b < binds.Length ? binds[b] : Matrix4x4.identity);
            var world = new Vector3[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                var w = weights[i];
                var p = vertices[i];
                world[i] = matrices[w.boneIndex0].MultiplyPoint3x4(p) * w.weight0 + matrices[w.boneIndex1].MultiplyPoint3x4(p) * w.weight1 +
                           matrices[w.boneIndex2].MultiplyPoint3x4(p) * w.weight2 + matrices[w.boneIndex3].MultiplyPoint3x4(p) * w.weight3;
            }
            return world;
        }

        static float Height(GameObject root)
        {
            var renderers = root.GetComponentsInChildren<Renderer>(false).Where(r => r.enabled && !(r is ParticleSystemRenderer)).ToArray();
            if (renderers.Length == 0) return 0;
            var b = renderers[0].bounds;
            foreach (var r in renderers) b.Encapsulate(r.bounds);
            return b.size.y;
        }
    }
    sealed class MarinaCashierContactProbe : MonoBehaviour
    {
        public Collider Expected { get; set; }
        public bool Touched { get; private set; }

        void OnControllerColliderHit(ControllerColliderHit hit)
        {
            if (hit.collider == Expected) Touched = true;
        }
    }

}
