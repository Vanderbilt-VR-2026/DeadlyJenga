using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using DeadlyJenga.CandyPlayers;
using DeadlyJenga.CastleBots;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.CharacterNetwork;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.DevTools.Editor
{
    public static partial class NpcScaleChecks
    {
        static System.Collections.IEnumerator CheckDetailChanges()
        {
            var others = Camera.allCameras.Where(c => c.enabled && c.cameraType == CameraType.Game).ToArray();
            var observer = new GameObject("Avatar detail test observer").AddComponent<Camera>();
            observer.cullingMask = 0;
            observer.orthographic = true;
            observer.transform.position = new Vector3(1000, 500, 1000);
            foreach (var other in others) other.enabled = false;
            try
            {
                session.SurvivorBots.AutoFill = false;
                session.SurvivorBots.Clear();
                for (int i = 0; i < 8; i++) session.SurvivorBots.SpawnOne();
                yield return null;
                var rigs = session.Bots().Bots.Select(b => b.GetComponent<CandyPlayerAvatar>().Rig).ToArray();
                var lod = rigs.Select(r => r.GetComponent<CandyAvatarDetail>()).ToArray();
                if (rigs.Length != 8 || lod.Any(d => !d || d.Detail != 0))
                    throw new InvalidOperationException("Eight full-detail population avatars were required.");
                var original = rigs.Select(r => r.bodyRenderer).ToArray();
                observer.orthographic = false;
                int serviced = 0, lastObserved = Time.frameCount;
                double deadline = Time.realtimeSinceStartupAsDouble + 30;
                while (serviced < rigs.Length && Time.realtimeSinceStartupAsDouble < deadline)
                {
                    yield return null;
                    if (Time.frameCount != lastObserved + 1)
                        throw new InvalidOperationException("Skipped a frame during distant renderer construction.");
                    lastObserved = Time.frameCount;
                    int distant = lod.Count(d => d.Detail == 2);
                    if (distant < serviced || distant - serviced > 1)
                        throw new InvalidOperationException($"Unbounded distant transitions {serviced} -> {distant}.");
                    serviced = distant;
                }
                if (serviced != rigs.Length || rigs.Where((r,i) =>
                        r.bodyRenderer == original[i] || r.bodyRenderer.sharedMesh.vertexCount >= original[i].sharedMesh.vertexCount).Any())
                    throw new InvalidOperationException("Distant avatars did not select reduced meshes.");
                CheckReducedSkin(rigs[0].bodyRenderer);
                var near = new GameObject("Near second observer").AddComponent<Camera>();
                try
                {
                    near.cullingMask = 0;
                    near.transform.position = rigs[0].transform.position;
                    yield return null;
                    lod[0].Refresh();
                    if (lod[0].Detail != 0 || rigs[0].bodyRenderer != original[0])
                        throw new InvalidOperationException("Secondary observer did not restore the original body.");
                }
                finally { UnityEngine.Object.DestroyImmediate(near.gameObject); }
                rigs[0].ownerCamera = observer;
                try
                {
                    lod[0].Refresh();
                    if (lod[0].Detail != 0 || rigs[0].bodyRenderer != original[0])
                        throw new InvalidOperationException("Local owner did not retain its original renderer.");
                }
                finally { rigs[0].ownerCamera = null; }
                File.AppendAllText(Report, "PASS All eight full-detail avatars reached reduced body meshes, at most one new pair per observed frame. Secondary and owner cameras retained original body detail.\n");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(observer.gameObject);
                foreach (var other in others) if (other) other.enabled = true;
            }
        }

        static void CheckReducedSkin(SkinnedMeshRenderer renderer)
        {
            var weights = renderer.sharedMesh.boneWeights;
            if (weights.Length != renderer.sharedMesh.vertexCount || weights.Length == 0)
                throw new InvalidOperationException("Reduced body lost skin weights.");
            int vertex = Array.FindIndex(weights, w => w.weight0 > .9f);
            if (vertex < 0) throw new InvalidOperationException("No dominant bone for the deformation witness.");
            var bone = renderer.bones[weights[vertex].boneIndex0];
            var original = bone.localPosition;
            var baked = new Mesh();
            try
            {
                renderer.BakeMesh(baked);
                var before = baked.vertices[vertex];
                bone.localPosition += Vector3.right * .1f;
                renderer.BakeMesh(baked);
                float displacement = Vector3.Distance(before, baked.vertices[vertex]);
                if (!(displacement > .001f && displacement < 10))
                    throw new InvalidOperationException("Reduced body failed its bone displacement check: " + displacement);
                File.AppendAllText(Report, $"PASS Reduced body vertex {vertex} followed bone {bone.name}, local displacement {displacement:F4}.\n");
            }
            finally
            {
                bone.localPosition = original;
                UnityEngine.Object.DestroyImmediate(baked);
            }
        }

        static readonly FieldInfo BreathSeed = typeof(CandyPlayerRig).GetField("breathSeed", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo BodyYawReady = typeof(CandyPlayerRig).GetField("bodyYawReady", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo CurrentObjective = typeof(CastleBotBrain).GetField("selectedObjective", BindingFlags.Instance | BindingFlags.NonPublic);
        const float PoseStep = 1f / 72f;
        const float PursuitSampleInterval = .25f;
        static readonly Dictionary<CastleBotBrain, Pursuit> Pursuits = new Dictionary<CastleBotBrain, Pursuit>(100);
        static readonly HashSet<CastleBotBrain> SustainedPursuers = new HashSet<CastleBotBrain>();
        static float nextPursuitSample, longestPursuit;
        static int activePursuits, peakPursuits, damageEvents;
        static CastleBotBrain pursuitFirst, pursuitSecond;
        static float witnessFirstHealth, witnessSecondHealth, witnessClosest, witnessAt;
        static int witnessDamage, witnessInitialPunches, witnessInitialWeaponUses;
        static bool witnessHasLease;
        static bool PursuitContactObserved => SustainedPursuers.Count > 0 && witnessHasLease && witnessDamage > 0 &&
            (WitnessPunches > 0 || WitnessWeaponUses > 0) &&
            (pursuitFirst.Motor.Health < witnessFirstHealth || pursuitSecond.Motor.Health < witnessSecondHealth);
        static int WitnessPunches => pursuitFirst && pursuitSecond
            ? pursuitFirst.PunchesAccepted + pursuitSecond.PunchesAccepted - witnessInitialPunches : 0;
        static int WitnessWeaponUses => pursuitFirst && pursuitSecond
            ? pursuitFirst.WeaponShotsAccepted + pursuitSecond.WeaponShotsAccepted - witnessInitialWeaponUses : 0;

        struct Pursuit
        {
            public long assignment;
            public float start, observedAt, initialRange;
            public Vector3 origin, initialHeading;
        }

        static void BeginPursuit()
        {
            if (CurrentObjective == null) throw new InvalidOperationException("Cannot read the production bot's selected objective.");
            Pursuits.Clear();
            SustainedPursuers.Clear();
            nextPursuitSample = Time.time;
            longestPursuit = 0;
            activePursuits = peakPursuits = damageEvents = 0;
            pursuitFirst = pursuitSecond = null;
            witnessClosest = float.PositiveInfinity;
            witnessAt = -1f;
            witnessDamage = witnessInitialPunches = witnessInitialWeaponUses = 0;
            witnessHasLease = false;
            GameEvents.Damaged -= ObservePursuitDamage;
            GameEvents.Damaged += ObservePursuitDamage;
        }

        static void ObservePursuitDamage(GameObject victim, float damage)
        {
            if (damage <= 0 || !victim || !victim.TryGetComponent<CastleBotBrain>(out var bot)) return;
            damageEvents++;
            if (bot == pursuitFirst || bot == pursuitSecond) witnessDamage++;
        }

        static void PlacePursuitWitness(IReadOnlyList<CastleBotBrain> bots)
        {
            pursuitFirst = bots.FirstOrDefault(bot => bot && bot.Motor.Team >= 0);
            if (!pursuitFirst) throw new InvalidOperationException("Team Tickets did not assign teams to the registered bots.");
            pursuitSecond = bots.FirstOrDefault(bot => bot && bot.Motor.Team >= 0 && bot.Motor.Team != pursuitFirst.Motor.Team);
            if (!pursuitSecond) throw new InvalidOperationException("No opposing Team Tickets actor is available.");

            // Start two opposing actors on a shared floor with their normal controllers, objectives and collision.
            var start = new Vector3(100, 10.05f, 100);
            var floor = new GameObject("Pursuit witness floor") { layer = Layers.Surface };
            floor.transform.position = start + new Vector3(2f, -.55f, 0);
            floor.AddComponent<BoxCollider>().size = new Vector3(20, 1, 18);
            pursuitFirst.Motor.Place(start, Quaternion.LookRotation(Vector3.right));
            pursuitSecond.Motor.Place(start + Vector3.right * 4.25f, Quaternion.LookRotation(Vector3.left));
            Physics.SyncTransforms();
            witnessFirstHealth = pursuitFirst.Motor.Health;
            witnessSecondHealth = pursuitSecond.Motor.Health;
            witnessInitialPunches = pursuitFirst.PunchesAccepted + pursuitSecond.PunchesAccepted;
            witnessInitialWeaponUses = pursuitFirst.WeaponShotsAccepted + pursuitSecond.WeaponShotsAccepted;
            witnessAt = Time.time;
            File.AppendAllText(Report, FormattableString.Invariant(
                $"Witness starts 4.25m apart after warmup with 98 ordinary live bots. Teams {pursuitFirst.Motor.Team}/{pursuitSecond.Motor.Team}.\n"));
        }

        static void SamplePursuit(IReadOnlyList<CastleBotBrain> bots)
        {
            float now = Time.time;
            if (now < nextPursuitSample) return;
            nextPursuitSample = now + PursuitSampleInterval;
            if (witnessAt < 0f) PlacePursuitWitness(bots);
            witnessClosest = Mathf.Min(witnessClosest, Vector3.Distance(pursuitFirst.transform.position, pursuitSecond.transform.position));
            activePursuits = 0;
            foreach (var bot in bots)
            {
                if (!bot) continue;
                if (bot.ObjectiveAssignment == 0 ||
                    CurrentObjective.GetValue(bot) is not BotObjective objective ||
                    objective.kind != BotObjectiveKind.Attack || !objective.subject)
                {
                    Pursuits.Remove(bot);
                    continue;
                }

                activePursuits++;
                bool witness = bot == pursuitFirst || bot == pursuitSecond;
                witnessHasLease |= (bot == pursuitFirst && objective.subject == pursuitSecond.gameObject) ||
                    (bot == pursuitSecond && objective.subject == pursuitFirst.gameObject);
                if (witness) continue;
                Vector3 position = bot.transform.position;
                Vector3 delta = objective.subject.transform.position - position;
                float range = delta.magnitude;
                if (!Pursuits.TryGetValue(bot, out var row) || row.assignment != bot.ObjectiveAssignment ||
                    now - row.observedAt > PursuitSampleInterval + Time.maximumDeltaTime + .05f)
                    row = new Pursuit
                    {
                        assignment = bot.ObjectiveAssignment, start = now, initialRange = range,
                        origin = position, initialHeading = delta.normalized
                    };
                row.observedAt = now;
                if (row.initialRange - range >= .5f && Vector3.Dot(position - row.origin, row.initialHeading) >= .5f)
                {
                    longestPursuit = Mathf.Max(longestPursuit, now - row.start);
                    if (now - row.start >= 1f) SustainedPursuers.Add(bot);
                }
                Pursuits[bot] = row;
            }
            peakPursuits = Mathf.Max(peakPursuits, activePursuits);
        }

        static void SavePursuit(IReadOnlyList<CastleBotBrain> bots)
        {
            int punches = bots.Sum(bot => bot.PunchesAccepted);
            int weaponUses = bots.Sum(bot => bot.WeaponShotsAccepted);
            bool passed = PursuitContactObserved;
            valid &= passed;
            string result = FormattableString.Invariant(
                $"{(passed ? "PASS" : "FAIL")} Team Tickets pursuit at 100: peakAttackLeases={peakPursuits} sustainedPursuers={SustainedPursuers.Count} longestSampledProgressSeconds={longestPursuit:F3} acceptedPunches={punches} acceptedWeaponUses={weaponUses} botDamageEvents={damageEvents} witnessLease={witnessHasLease} witnessClosestMetres={witnessClosest:F3} witnessPunches={WitnessPunches} witnessWeaponUses={WitnessWeaponUses} witnessDamageEvents={witnessDamage}.");
            File.AppendAllText(Report, result + "\n");
            Debug.Log(result);
        }

        static void CheckAvatarPose()
        {
            if (session.Player is not Component player || !player.TryGetComponent<CandyPlayerAvatar>(out var avatar) || !avatar.visualPrefab)
                throw new InvalidOperationException("A live survivor and production visual prefab are required.");
            if (BreathSeed == null || BodyYawReady == null)
                throw new InvalidOperationException("Cannot set deterministic pose witness timing.");

            var root = new GameObject("Avatar pose witness");
            try
            {
                var origin = new Vector3(100, 80, 100);
                var floor = new GameObject("Sloped pose support") { layer = Layers.Surface };
                floor.transform.SetParent(root.transform);
                floor.transform.SetPositionAndRotation(origin, Quaternion.Euler(4, 0, 9));
                floor.AddComponent<BoxCollider>().size = new Vector3(7, .5f, 7);
                Physics.SyncTransforms();

                var rigParent = new GameObject("Scaled pose witness parent").transform;
                rigParent.SetParent(root.transform);
                rigParent.rotation = Quaternion.Euler(0, 33, 0);
                rigParent.localScale = new Vector3(1.25f, .9f, .76f);
                var rig = UnityEngine.Object.Instantiate(avatar.visualPrefab, rigParent);
                BreathSeed.SetValue(rig, -Time.time * 1.7f);

                var copy = new GameObject("Replicated NPC pose witness");
                copy.transform.SetParent(root.transform);
                var remote = NetworkActors.CreateView(NetworkKinds.Survivor, copy,
                    new NetworkContext { localSurvivor = player.gameObject, actorId = "bot-pose-witness", host = false }) as SurvivorNetworkView;
                if (!remote) throw new InvalidOperationException("Could not create the production remote survivor view.");

                using var writer = File.CreateText(NpcFixtureEvidence.Output(Evidence, "NpcAvatarPose.csv"));
                writer.WriteLine("view,frame,bone,x,y,z,qx,qy,qz,qw,sx,sy,sz");
                for (int frameNumber = 0; frameNumber < 6; frameNumber++)
                {
                    var frame = WitnessFrame(origin, frameNumber);
                    BodyYawReady.SetValue(rig, false);
                    rig.ApplyFrame(frame, frameNumber < 4, PoseStep);
                    CheckAnchors(rig, frame);
                    RecordBones(writer, "local", frameNumber, rig);

                    using var bytes = new MemoryStream();
                    using var send = new BinaryWriter(bytes);
                    CharacterWire.WriteSurvivor(send, frame, 0);
                    send.Flush();
                    bytes.Position = 0;
                    using var read = new BinaryReader(bytes);
                    remote.ReadState(read, true);
                    remote.SnapToState();
                    var replica = remote.Visual.GetComponent<CandyPlayerRig>();
                    BreathSeed.SetValue(replica, -Time.time * 1.7f);
                    BodyYawReady.SetValue(replica, false);
                    remote.Render(PoseStep);
                    CheckAnchors(replica, frame);
                    var capsule = copy.GetComponentInChildren<CapsuleCollider>();
                    if (!capsule || !capsule.enabled || Vector3.Distance(capsule.transform.position, frame.feet) > .001f ||
                        Mathf.Abs(capsule.height - 1.7f * frame.scale) > .001f)
                        throw new InvalidOperationException("Remote collision diverged from the replicated pose.");
                    RecordBones(writer, "wire", frameNumber, replica);
                }
                Debug.Log("PASS NPC pose witness: six local and six replicated poses preserved head, palms and remote capsule.");
            }
            finally
            {
                UnityEngine.Object.Destroy(root);
            }
        }

        static void CheckCommandRoutes()
        {
            if (session.Player is not CastleSurvivor motor)
                throw new InvalidOperationException("A live motor is required for route query parity.");
            var root = new GameObject("NPC route query witness");
            try
            {
                var origin = new Vector3(140, 180, 140);
                void Support(string name, Vector3 center, Vector3 size, float tilt = 0)
                {
                    var surface = new GameObject(name) { layer = Layers.Surface };
                    surface.transform.SetParent(root.transform);
                    surface.transform.SetPositionAndRotation(origin + center, Quaternion.Euler(0, 0, tilt));
                    surface.AddComponent<BoxCollider>().size = size;
                }
                Support("Flat", new Vector3(0, -.5f, 0), new Vector3(12, 1, 6));
                Support("Blocked floor", new Vector3(0, -.5f, 8), new Vector3(12, 1, 6));
                Support("Wall", new Vector3(0, 1.5f, 8), new Vector3(.15f, 3, 6));
                Support("Slope", new Vector3(0, -.5f, 16), new Vector3(9, 1, 6), 14);
                Support("Upper ledge", new Vector3(-3, -.5f, 24), new Vector3(6, 1, 6));
                Support("Lower ledge", new Vector3(3.1f, -3.5f, 24), new Vector3(6, 1, 6));
                Support("Gap left", new Vector3(-3, -.5f, 32), new Vector3(4, 1, 6));
                Support("Gap right", new Vector3(3, -.5f, 32), new Vector3(4, 1, 6));
                Physics.SyncTransforms();

                using var writer = File.CreateText(NpcFixtureEvidence.Output(Evidence, "NpcCommandRoutes.csv"));
                writer.WriteLine("case,fromX,fromY,fromZ,toX,toY,toZ,walkable,landable,linked,route,speed");
                (bool walking, bool linked, CastleBotRoute route) Probe(string name, Vector3 start, Vector3 end)
                {
                    start += origin;
                    end += origin;
                    if (CastleBotNavigation.Ground(start + Vector3.up, 2, out var top)) start = top.point;
                    if (CastleBotNavigation.Ground(end + Vector3.up, 2, out top)) end = top.point;
                    bool walkable = CastleBotNavigation.Walkable(motor, start, end);
                    bool landable = CastleBotNavigation.Landing(motor, end, out _);
                    bool linked = CastleBotNavigation.TryLink(motor, start, end, out var route, out float speed);
                    writer.WriteLine(FormattableString.Invariant(
                        $"{name},{start.x:R},{start.y:R},{start.z:R},{end.x:R},{end.y:R},{end.z:R},{walkable},{landable},{linked},{route},{speed:R}"));
                    return (walkable, linked, route);
                }

                var flat = Probe("flat-short", new Vector3(-2, 0, 0), new Vector3(-1.7f, 0, 0));
                var wall = Probe("wall-short", new Vector3(-.36f, 0, 8), new Vector3(-.04f, 0, 8));
                var drop = Probe("drop", new Vector3(-.65f, 0, 24), new Vector3(1.35f, -3, 24));
                Probe("flat-long", new Vector3(-4, 0, 0), new Vector3(4, 0, 0));
                Probe("wall-long", new Vector3(-4, 0, 8), new Vector3(4, 0, 8));
                Probe("slope-forward", new Vector3(-3, -1, 16), new Vector3(3, 1, 16));
                Probe("slope-reverse", new Vector3(3, 1, 16), new Vector3(-3, -1, 16));
                Probe("drop-short", new Vector3(-.7f, 0, 24), new Vector3(.2f, -3, 24));
                Probe("drop-long", new Vector3(-4, 0, 24), new Vector3(4, -3, 24));
                Probe("jump-gap", new Vector3(-1.15f, 0, 32), new Vector3(1.2f, 0, 32));
                Probe("jump-gap-outside-range", new Vector3(-4, 0, 32), new Vector3(4, 0, 32));
                if (!flat.walking || !flat.linked || flat.route != CastleBotRoute.Walk || wall.walking ||
                    !drop.linked || drop.route != CastleBotRoute.Drop)
                    throw new InvalidOperationException($"Route fixture did not produce required flat, wall and drop outcomes: {flat}, {wall}, {drop}.");
                Debug.Log("PASS NPC route witness: stable flat, wall, slope, jump and drop input cases recorded.");
            }
            finally
            {
                UnityEngine.Object.Destroy(root);
            }
        }

        static CandyAvatarFrame WitnessFrame(Vector3 origin, int frame)
        {
            var feet = origin + new Vector3(frame * .08f, frame == 5 ? .25f : 0, frame * .03f);
            float scale = frame >= 3 ? .94f : 1.06f;
            var yaw = Quaternion.Euler(0, frame * 18f, 0);
            var head = feet + Vector3.up * (frame == 3 ? 1.12f : 1.6f) * scale;
            CandyHandPose Hand(bool left)
            {
                float side = left ? -1 : 1;
                return new CandyHandPose
                {
                    tracked = true,
                    skeletonTracked = frame != 0,
                    position = head + yaw * new Vector3(frame == 2 ? side * -.13f : side * .23f, -.44f, .32f),
                    rotation = yaw * Quaternion.Euler(frame * 15, side * 23, -side * 11),
                    skeleton = CandyHandSkeleton.Rest(left, frame == 2 ? .92f : .15f)
                };
            }
            return new CandyAvatarFrame
            {
                feet = feet, head = head, scale = scale, headRotation = yaw * Quaternion.Euler(-frame * 4, 0, 0),
                left = Hand(true), right = Hand(false), danceWeight = frame == 4 ? .8f : 0,
                danceLeftFoot = new Vector3(-.2f, .16f, .14f), danceRightFoot = new Vector3(.2f, .1f, -.15f),
                danceTorsoEuler = new Vector3(12, 8, 4)
            };
        }

        static void CheckAnchors(CandyPlayerRig rig, CandyAvatarFrame frame)
        {
            var head = frame.head + (frame.headRotation * rig.style.headCenterOffset + Vector3.down * .14f) * frame.scale;
            if (Vector3.Distance(rig.LeftPalm.position, frame.left.position) > .001f ||
                Vector3.Distance(rig.RightPalm.position, frame.right.position) > .001f ||
                Vector3.Distance(rig.HeadAnchor.position, head) > .001f ||
                Quaternion.Angle(rig.LeftPalm.rotation, frame.left.rotation) > .1f ||
                Quaternion.Angle(rig.RightPalm.rotation, frame.right.rotation) > .1f ||
                Quaternion.Angle(rig.HeadAnchor.rotation, frame.headRotation) > .1f)
                throw new InvalidOperationException("The rig moved a frame-supplied head or palm anchor.");
        }

        static void RecordBones(TextWriter writer, string view, int frame, CandyPlayerRig rig)
        {
            var bones = rig.bodyRenderer.bones;
            for (int i = 0; i < bones.Length; i++)
            {
                var bone = bones[i];
                var p = bone.position;
                var q = bone.rotation;
                var s = bone.localScale;
                writer.WriteLine(FormattableString.Invariant($"{view},{frame},{i},{p.x:R},{p.y:R},{p.z:R},{q.x:R},{q.y:R},{q.z:R},{q.w:R},{s.x:R},{s.y:R},{s.z:R}"));
            }
        }
    }
}
