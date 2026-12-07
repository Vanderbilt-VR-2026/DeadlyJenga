using BeachCall = DeadlyJenga.CandyAudio.CandyWildlifeAudio.BeachCall;
using WaterSound = DeadlyJenga.CandyAudio.CreatureSoundRig.WaterSound;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using DeadlyJenga.Core;
using DeadlyJenga.Presentation;

namespace DeadlyJenga.CandyArt
{
    // Ambient sea life around an island: seagulls circling wide around the map, pods of huge dolphins
    // leaping, and a giant humpback whale that now and then breaches and belly-flops in a huge splash.
    // Visual only: no colliders, no gameplay. Local y = 0 is the waterline.
    public sealed class CandySeaLife : MonoBehaviour
    {
        sealed class Gull { public CreaturePose pose; public Transform root, leftArm, rightArm, leftHand, rightHand; public float radius, height, angle, speed, phase; }

        bool marina, authored;
        static void Call(BeachCall call, Vector3 at, Transform emitter)
            => DeadlyJenga.CandyAudio.CandyWildlifeAudio.PlayBeach(call, at, emitter.GetInstanceID());
        float WhaleLength => marina ? 40 : 34;
        float DolphinLength => marina ? 9 : 7;
        public Transform CallingGull(int index)=>gulls.Count==0?null:gulls[index%gulls.Count].root;

        readonly List<Gull> gulls = new();
        readonly HashSet<Transform> gullRoots = new();
        readonly List<Material> materials = new();
        readonly List<Mesh> meshes = new();
        Transform[] dolphins;
        HumpbackWhale whale;
        readonly CreaturePose[] pod = new CreaturePose[4];
        readonly CreaturePose[] greatWhales = new CreaturePose[2];
        int encounter, podCaller;
        float previousPodTime, whaleBreak, whaleImpact;
        string whaleAction;
        // Seconds from the start of each approved breach recording to the surface transient.
        static readonly float[] BreachLead = { .767f, .65f, .456f, .508f };
        CreaturePose activeWhale;
        static readonly string[] DolphinSpecies = { "Silkfin", "Skipper", "Pebble", "Riptide" };
        SeaLifeSplash splash;
        float near, far, nextDolphins, nextWhale, dolphinStart = -1, whaleStart = -1, lastWhaleT;
        Vector3 dolphinFrom, dolphinDir, whalePoint;
        Quaternion whaleYaw;
        bool southOnly;
        Transform hideWith;
        bool shown = true;

        // Q99: every leaping animal splashes where its body really crosses the waterline (this object's y),
        // once going out and once coming back in. Each animal remembers its last body position; when the body
        // ends up on the other side of the surface the splash goes at the crossing point between the two.
        struct Crossing { public bool has; public Vector3 last; public float lastSplash; }
        readonly Crossing[] podCrossing = new Crossing[4];
        Crossing whaleCrossing;
        Vector3 whaleHit, crossingPoint;
        float whaleEnteredAt = -100, whaleLift, whaleRise, whaleFall, nextWhaleSpray;

        // What the DevTools checks see of each splash.
        public struct SplashRecord
        {
            public string animal, action;
            public bool entry;
            public Vector3 at, before, after;   // splash point, body centre the frame before and the frame of the crossing
            public float water, speed, size, time;
            public int frame;
        }
        public static event System.Action<CandySeaLife, SplashRecord> Splashed;
        public static readonly string[] WhaleActions = { "Full breach", "Surface, blow and fluke dive", "Fluke-first tail flip" };
        // Off: dolphins and whales only leap when LeapDolphins / BreachWhale asks (checks and captures).
        public bool AutoPlay = true;
        bool forcedDolphins, forcedWhale;
        int forcedWhaleIndex;
        string forcedAction;
        Vector3 forcedFrom, forcedDir;
        float forcedYaw;

        // near: gulls circle out beyond this ring; far: dolphins and the whale play beyond it.
        // southOnly keeps swimmers in the southern half (for maps with land to the north).
        // hideWith: optional object (such as the ocean surface); sea life hides while it is inactive.
        // Gull budget (Q41). The lobby beach ring flies the most, tropical maps a few more than before,
        // the far offshore ring stays as it was. No flock ever goes past MaxGulls, and only the first
        // VoicedGulls may call, so the sky gets busier without the calls piling up.
        public const int MarinaBeachGulls = 20, IslandGulls = 12, OffshoreGulls = 8, MaxGulls = 24, VoicedGulls = 8;
        public int GullCount => gulls.Count;
        // Gulls actually in the sky: a flock hides with its ocean (the lobby hides the map's own ocean).
        public int VisibleGullCount => shown && isActiveAndEnabled ? gulls.Count : 0;
        public int VoicedGullCount { get { int n = 0; foreach (var g in gulls) if (g.pose && g.pose.Voiced) n++; return n; } }

        // For checks and captures.
        public bool Authored => authored;
        public bool HasHumpback => whale != null;
        public float WaterHeight => transform.position.y;
        public float WhaleSize => WhaleLength;
        public float DolphinSize => DolphinLength;
        public bool DolphinsBusy => forcedDolphins || dolphinStart >= 0;
        public bool WhaleBusy => forcedWhale || whaleStart >= 0;
        public int LiveRings => splash.Rings;
        public int LiveSheets => splash.Sheets;
        public int LivePatches => splash.Patches;
        public void SplashRenderers(List<ParticleSystemRenderer> into) => splash.Renderers(into);
        public string DolphinName(int i) => pod[i] ? DolphinSpecies[i] : HandDolphins[i];
        static readonly string[] HandDolphins = { "Dolphin 1", "Dolphin 2", "Dolphin 3", "Dolphin 4" };
        public string DolphinAction(int i) => pod[i] ? (i % 2 == 0 ? "Full breach" : "Banked aerial roll") : "Hand-built leap";

        // Starts a pod leap from a world point along a world direction on the next frame.
        public void LeapDolphins(Vector3 from, Vector3 direction)
        {
            forcedFrom = transform.InverseTransformPoint(from); forcedFrom.y = 0;
            forcedDir = transform.InverseTransformDirection(direction); forcedDir.y = 0; forcedDir.Normalize();
            forcedDolphins = true;
        }

        // Starts a whale encounter at a world point. index picks Sunveil or Polaris where they exist
        // (otherwise the humpback breaches); action is one of WhaleActions.
        public void BreachWhale(int index, string action, Vector3 at, float yaw)
        {
            forcedWhaleIndex = index; forcedAction = action; forcedYaw = yaw;
            forcedFrom = transform.InverseTransformPoint(at); forcedFrom.y = 0;
            forcedWhale = true;
        }

        // The full splash path, for the allocation check.
        public void TestSplash(Vector3 at, Vector3 along, float size, float speed, bool entry, bool big) =>
            Splash("Test", "Test", at, at + Vector3.up, at - Vector3.up, along, size, speed, entry, big);

        public void Build(float nearRadius, float farRadius, bool keepSouth = false, Transform hideWhenInactive = null, bool marinaBeach=false, int gullCount=OffshoreGulls, bool? authoredPoses = null, bool sharedGullCalls = false)
        {
            marina=marinaBeach; authored=authoredPoses ?? (!marina && CandyEnvironment.ApprovedTropicalCoast); near = nearRadius; far = farRadius; southOnly = keepSouth; hideWith = hideWhenInactive;
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            splash = new SeaLifeSplash(transform);

            var gullBody = Keep(SeaLifeShapes.GullBody());
            var gullArm = Keep(SeaLifeShapes.GullWing(true));
            var gullHand = Keep(SeaLifeShapes.GullWing(false));
            var gullPaint = new[]
            {
                Paint(lit, new Color(.97f, .97f, .96f), .55f), Paint(lit, new Color(.62f, .67f, .74f), .5f),
                Paint(lit, new Color(.08f, .08f, .10f), .5f), Paint(lit, new Color(1f, .78f, .15f), .65f), Paint(lit, new Color(.03f, .03f, .05f), .9f),
            };
            bool localBirds = !marina && !keepSouth && MatchChoices.MapId is ("mode-needlefrost-keep" or "mode-sphinx-junction" or "mode-twin-caldera" or "mode-gingerbread-kingdom");
            int flock = Mathf.Clamp(gullCount, 0, MaxGulls);
            for (int i = 0; !localBirds && i < flock; i++) gulls.Add(MakeGull(i, gullBody, gullArm, gullHand, gullPaint, sharedGullCalls));

            var dolphinMesh = Keep(SeaLifeShapes.Dolphin(DolphinLength));
            var dolphinPaint = new[] { Paint(lit, new Color(.40f, .47f, .55f), .85f), Paint(lit, new Color(.86f, .89f, .92f), .8f), Paint(lit, new Color(.03f, .03f, .05f), .9f) };
            dolphins = new Transform[pod.Length];
            for (int i = 0; i < dolphins.Length; i++) {
                dolphins[i] = Shape("Dolphin", transform, dolphinMesh, dolphinPaint, false);
                pod[i] = authored ? CreaturePose.Create(DolphinSpecies[i], dolphins[i], DolphinLength) : null;
                if (pod[i]) dolphins[i].GetComponent<Renderer>().enabled=false;
            }

            whale = HumpbackWhale.Create(transform, WhaleLength);

            greatWhales[0]=authored ? CreaturePose.Create("Sunveil",transform,WhaleLength) : null;
            greatWhales[1]=authored ? CreaturePose.Create("Polaris",transform,WhaleLength) : null;
            foreach(var animal in greatWhales)if(animal)animal.gameObject.SetActive(false);
            nextDolphins = Time.time + Random.Range(1f, 4f);
            nextWhale = Time.time + Random.Range(10f, 20f);
        }

        Mesh Keep(Mesh mesh) { meshes.Add(mesh); return mesh; }

        Material Paint(Shader shader, Color color, float smoothness)
        {
            var m = new Material(shader) { name = "Sea life", enableInstancing = true };
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Smoothness", smoothness);
            materials.Add(m);
            return m;
        }

        Transform Shape(string name, Transform parent, Mesh mesh, Material[] paint, bool active, bool shadows = true)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = paint;
            r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            r.receiveShadows = false;
            go.SetActive(active);
            return go.transform;
        }

        Gull MakeGull(int index, Mesh body, Mesh arm, Mesh hand, Material[] paint, bool sharedGullCalls)
        {
            var root = Shape("Seagull " + (index + 1), transform, body, paint, true, false);
            root.localScale = Vector3.one * (marina?1.75f:1.25f);
            Transform Segment(Transform parent, Mesh mesh, Vector3 at, float side, string name)
            {
                var pivot = new GameObject(name).transform;
                pivot.SetParent(parent, false);
                pivot.localPosition = at;
                var part = Shape(name + " feathers", pivot, mesh, paint, true, false);
                part.localScale = new Vector3(side, 1, 1);
                return pivot;
            }
            var leftArm = Segment(root, arm, new Vector3(-.07f, .045f, .07f), -1, "Left wing");
            var rightArm = Segment(root, arm, new Vector3(.07f, .045f, .07f), 1, "Right wing");
            float outer = Mathf.Min(near * 1.9f, far * .92f);
            // The lobby's extra gulls use the authored gull (one draw each, animated on the GPU)
            // instead of the hand-built one, which costs a draw per wing part.
            bool extraLobbyGull = marina && index >= OffshoreGulls;
            var pose=authored || extraLobbyGull ? CreaturePose.Create("Harbor gull",root,1.75f) : null;
            // The dedicated ambience schedules one call for the active coast.
            if(pose && (marina || sharedGullCalls || index >= VoicedGulls)) pose.Silence();
            if(pose)
            {
                root.GetComponent<Renderer>().enabled=false;
                leftArm.gameObject.SetActive(false);rightArm.gameObject.SetActive(false);
            }
            gullRoots.Add(root);
            return new Gull
            {
                pose = pose, root = root, leftArm = leftArm, rightArm = rightArm,
                leftHand = Segment(leftArm, hand, new Vector3(-.55f, 0, -.02f), -1, "Left wingtip"),
                rightHand = Segment(rightArm, hand, new Vector3(.55f, 0, -.02f), 1, "Right wingtip"),
                radius = Random.Range(Mathf.Min(near * 1.15f, outer), outer), height = Random.Range(16f, 32f),
                angle = Random.Range(0, Mathf.PI * 2), speed = Random.Range(7f, 11f) * (index % 2 == 0 ? 1 : -1),
                phase = Random.Range(0, 10f)
            };
        }

        Vector3 SwimPoint(float radius)
        {
            float angle = southOnly ? Random.Range(200f, 340f) * Mathf.Deg2Rad : Random.Range(0, Mathf.PI * 2);
            return new Vector3(Mathf.Cos(angle) * radius, 0, Mathf.Sin(angle) * radius);
        }

        // Swim paths are in this object's space; the splash particles live in world space.
        Vector3 World(Vector3 local) => transform.TransformPoint(local);

        void Update()
        {
            bool visible = !hideWith || hideWith.gameObject.activeInHierarchy && (!hideWith.TryGetComponent<Renderer>(out var water) || water.enabled);
            if (visible != shown)
            {
                shown = visible;
                splash.Clear();
                foreach (var g in gulls) g.root.gameObject.SetActive(visible);
                foreach (var d in dolphins) d.gameObject.SetActive(false);
                if (whale != null) whale.Root.gameObject.SetActive(false);
                if(activeWhale)activeWhale.gameObject.SetActive(false);
                dolphinStart = whaleStart = -1;
                for (int i = 0; i < podCrossing.Length; i++) podCrossing[i].has = false;
                whaleCrossing.has = false;
            }
            if (!visible) return;
            splash.SetWaterline(WaterHeight);
            float time = Time.time, dt = Time.deltaTime;
            foreach (var g in gulls) FlyGull(g, time, dt);
            UpdateDolphins(time);
            if (whale != null || greatWhales[0]) UpdateWhale(time);
        }

        void FlyGull(Gull g, float time, float dt)
        {
            g.angle += g.speed / g.radius * dt;
            float drift = Mathf.Sin(time * .13f + g.phase) * near * .12f;
            float r = g.radius + drift;
            var position = new Vector3(Mathf.Cos(g.angle) * r, g.height + Mathf.Sin(time * .4f + g.phase) * 2f, Mathf.Sin(g.angle) * r);
            float sign = Mathf.Sign(g.speed);
            var forward = new Vector3(-Mathf.Sin(g.angle), 0, Mathf.Cos(g.angle)) * sign;
            g.root.localPosition = position;
            g.root.localRotation = Quaternion.LookRotation(forward) * Quaternion.Euler(0, 0, sign * 18f);
            // Flap in bursts (the wingtips trail the arm), then glide with wings held slightly up.
            float burst = Mathf.Sin(time * .5f + g.phase) > .1f ? 1 : 0;
            float flap = burst * Mathf.Sin(time * 7f + g.phase) * 32f + (1 - burst) * 7f;
            float tip = burst * Mathf.Sin(time * 7f + g.phase - .6f) * 18f + (1 - burst) * -4f;
            if(g.pose)
            {
                string motion=burst>0?"Powered flight":"Glide";
                if(Mathf.Sin(time*.19f+g.phase)>.94f)motion=sign>0?"Bank left":"Bank right";
                if(g.pose.Current.name!=motion)g.pose.Sample(motion,0);
                g.pose.Sample(motion,Mathf.Repeat((time+g.phase)/g.pose.Current.duration,1));
                return;
            }
            g.leftArm.localRotation = Quaternion.Euler(0, 0, -flap);
            g.rightArm.localRotation = Quaternion.Euler(0, 0, flap);
            g.leftHand.localRotation = Quaternion.Euler(0, 0, -tip);
            g.rightHand.localRotation = Quaternion.Euler(0, 0, tip);
        }

        void UpdateDolphins(float time)
        {
            // Lead: each dolphin shows a little before its launch (t = 0) and hides a little after its landing
            // (t = 1), deep enough that it rises out of the water and dives back in instead of popping in mid-air.
            const float Duration = 2.1f, Length = 20f, Height = 7f, Spacing = 3.6f, Lead = .16f;
            if (dolphinStart < 0 && (forcedDolphins || AutoPlay && time >= nextDolphins))
            {
                dolphinStart = time + .8f;
                previousPodTime = time - .001f;
                podCaller = (podCaller+1)%pod.Length;
                float reach = new Vector2(dolphinFrom.x, dolphinFrom.z).magnitude;
                if (dolphinFrom == Vector3.zero || reach < far * .7f || reach > far * 1.5f || Random.value < .5f)
                {
                    dolphinFrom = SwimPoint(Random.Range(far * .8f, far * 1.25f));
                    dolphinDir = Quaternion.Euler(0, Random.Range(0, 360f), 0) * Vector3.forward;
                }
                if (forcedDolphins) { dolphinFrom = forcedFrom; dolphinDir = forcedDir; forcedDolphins = false; }
            }
            if (dolphinStart < 0) return;
            bool anyAirborne = false;
            var side = Vector3.Cross(Vector3.up, dolphinDir);
            for (int i = 0; i < dolphins.Length; i++)
            {
                float t = (time - dolphinStart - i * .28f) / Duration;
                var d = dolphins[i];
                var offset = side * ((i - 1) * Spacing) + dolphinDir * (i == 1 ? 2.5f : 0);
                float launchTime=dolphinStart+i*.28f;
                bool voiced = pod[i] && pod[i].Voiced;
                if(voiced && previousPodTime<launchTime-BreachLead[i] && time>=launchTime-BreachLead[i])
                    pod[i].WaterSound(WaterSound.Breach,World(dolphinFrom+offset));
                if(i==podCaller && previousPodTime<launchTime+Duration*.48f && time>=launchTime+Duration*.48f)
                {
                    var at = World(dolphinFrom + offset + dolphinDir * (Length * .48f) + Vector3.up * Height);
                    if (voiced) pod[i].WaterSound(WaterSound.Call, at);
                    else Call(BeachCall.DolphinCall, at, d);
                }
                bool airborne = t >= -Lead && t <= 1 + Lead;
                if (airborne != d.gameObject.activeSelf) { d.gameObject.SetActive(airborne); podCrossing[i].has = false; }
                if (!airborne) { if (t < 0) anyAirborne = true; continue; }
                anyAirborne = true;
                // The body's middle follows this arc: 1 m under at launch and landing, deeper before and after.
                var point = dolphinFrom + offset + dolphinDir * (Length * t) + Vector3.up * (Height * 4 * t * (1 - t) - 1f);
                var velocity = dolphinDir * Length + Vector3.up * (Height * 4 * (1 - 2 * t));
                d.localPosition = point;
                if(pod[i])
                {
                    d.localRotation=Quaternion.LookRotation(dolphinDir);
                    string action=i%2==0?"Full breach":"Banked aerial roll";
                    if(pod[i].Current.name!=action)pod[i].Sample(action,0);
                    pod[i].Sample(action,Mathf.Lerp(pod[i].CueTime("Surface break",0),pod[i].CueTime("Water impact",1),t));
                    // Authored poses sit above their pivot, so move the pivot until the body's middle is on the arc.
                    d.position += World(point) - pod[i].BodyCentre;
                }
                else d.localRotation = Quaternion.LookRotation(velocity.normalized);
                int crossing = Track(ref podCrossing[i], World(point), DolphinName(i), DolphinAction(i),
                    transform.TransformDirection(dolphinDir), DolphinLength, false);
                if (crossing == 1 && !voiced) Call(BeachCall.DolphinBreach, crossingPoint, d);
                else if (crossing == 2)
                {
                    if (voiced) pod[i].WaterSound(WaterSound.Splash, crossingPoint);
                    else Call(BeachCall.DolphinLanding, crossingPoint, d);
                }
            }
            previousPodTime=time;
            if (!anyAirborne)
            {
                dolphinStart = -1;
                // Pods jump again and again as they travel, with short rests.
                dolphinFrom += dolphinDir * (Length + 6f);
                nextDolphins = time + (Random.value < .6f ? Random.Range(.6f, 1.6f) : Random.Range(2.5f, 5.5f));
            }
        }

        // The breach in "flight" time f: 0 = the nose breaks the surface, 1 = the back slaps down.
        // The body's middle follows y(f) = -.285L + 1.35L f - 1.125L f^2 (peaks a little after half-way),
        // climbing nearly vertical, rolling onto its side over the top and landing on its back.
        void PlaceWhale(float f)
        {
            float L = WhaleLength;
            float y = -.285f * L + 1.35f * L * f - 1.125f * L * f * f;
            float pitch = Mathf.Lerp(72f, -8f, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.3f, 1f, f)));
            float roll = Mathf.Lerp(0, 105f, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.42f, .95f, f)));
            whale.Root.localPosition = whalePoint + whaleYaw * Vector3.forward * (.25f * L * f) + Vector3.up * y;
            whale.Root.localRotation = whaleYaw * Quaternion.Euler(-pitch, 0, 0) * Quaternion.Euler(0, 0, roll);
            // Powerful tail strokes on the way up, back arched and flippers flung wide over the top.
            float stroke = f < .35f ? Mathf.Sin(f / .35f * Mathf.PI * 2.5f) * 22f : Mathf.Lerp(0, 14f, Mathf.InverseLerp(.75f, 1f, f));
            float arch = Mathf.Sin(Mathf.Clamp01(Mathf.InverseLerp(.2f, .95f, f)) * Mathf.PI) * 10f;
            float wide = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.15f, .5f, f)) * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.9f, 1.1f, f)) * .5f);
            whale.Pose(stroke, arch, wide);
        }

        void UpdateWhale(float time)
        {
            const float Swell = 1.4f, Air = 3.8f;
            float L = WhaleLength;
            if (whaleStart < 0 && (forcedWhale || AutoPlay && time >= nextWhale))
            {
                activeWhale=greatWhales[(forcedWhale ? forcedWhaleIndex : encounter)%2];
                encounter++;
                whaleAction=encounter%3==0?"Full breach":encounter%3==1?"Surface, blow and fluke dive":"Fluke-first tail flip";
                if(forcedWhale && forcedAction!=null) whaleAction=forcedAction;
                whaleBreak=activeWhale?activeWhale.CueTime(whaleAction,"Surface break",0):0;
                whaleImpact=activeWhale?activeWhale.CueTime(whaleAction,"Water impact",.97f):.97f;
                // How high the body's middle rises (in body lengths) and the phases where it crosses the surface:
                // the clip's own surface break and water impact, so the splash lands on the recorded moments.
                whaleLift = whaleAction == "Full breach" ? .32f : whaleAction == "Fluke-first tail flip" ? .22f : .07f;
                bool cues = whaleImpact - whaleBreak > .2f && whaleBreak > .02f;
                whaleRise = cues ? whaleBreak : .12f; whaleFall = cues ? whaleImpact : .85f;
                whaleStart = time;
                lastWhaleT = -1;
                whalePoint = SwimPoint(Random.Range(far * 1.05f, far * 1.45f));
                whaleYaw = Quaternion.Euler(0, Random.Range(0, 360f), 0);
                if (forcedWhale) { whalePoint = forcedFrom; whaleYaw = Quaternion.Euler(0, forcedYaw, 0); forcedWhale = false; }
                whaleCrossing.has = false; whaleEnteredAt = -100; nextWhaleSpray = time;
            }
            if (whaleStart < 0) return;
            float t = time - whaleStart, before = lastWhaleT;
            lastWhaleT = t;
            bool Crossed(float at) => before < at && t >= at;
            float f = (t - Swell) / Air;
            var dir = transform.TransformDirection(whaleYaw * Vector3.forward);
            var launch = World(whalePoint);
            var hit = World(whalePoint + whaleYaw * Vector3.forward * (.25f * L));
            if (whaleEnteredAt > 0) hit = whaleHit;

            // The swell: the sea boils white just before the launch.
            if (Crossed(0)) splash.Foam(launch, .13f * L, 5, .21f * L, 4.8f);

            var emitter = activeWhale ? activeWhale.transform : whale?.Root;
            if (emitter && !(activeWhale && activeWhale.Voiced) && Crossed(Swell + Air * 1.28f))
                Call(BeachCall.WhaleSubmerge, hit, emitter);
            bool inView = f > -.25f && f < 1.4f;
            if(activeWhale)
            {
                float surfaceAt=Swell+Air*whaleBreak, impactAt=Swell+Air*whaleImpact;
                float riseLead=activeWhale==greatWhales[0]?1.1f:1.5f;
                if(Crossed(Mathf.Max(0,surfaceAt-riseLead)))activeWhale.WaterSound(WaterSound.Rise,launch);
                if(Crossed(surfaceAt-.05f))activeWhale.WaterSound(WaterSound.Blow,launch);
                if(Crossed(impactAt+.48f))activeWhale.WaterSound(WaterSound.Dive,hit);
                if (inView != activeWhale.gameObject.activeSelf) { activeWhale.gameObject.SetActive(inView); whaleCrossing.has = false; }
                if(inView)
                {
                    // The body's middle rises through the surface at the clip's surface break and falls back
                    // through it at the clip's water impact; before and after it sinks out of sight.
                    float phase=Mathf.Clamp01(f);
                    float middle=L*whaleLift*Mathf.Sin(Mathf.PI*(phase-whaleRise)/(whaleFall-whaleRise));
                    if (f < 0) middle += f * .6f * L;
                    if (f > 1) middle -= (f - 1) * .72f * L;
                    var path=whalePoint+whaleYaw*Vector3.forward*(.25f*L*phase)+Vector3.up*middle;
                    activeWhale.transform.localPosition=path;
                    activeWhale.transform.localRotation=whaleYaw;
                    activeWhale.Sample(whaleAction,phase);
                    activeWhale.transform.position += World(path) - activeWhale.BodyCentre;
                    WhaleCrossing(World(path), activeWhale == greatWhales[0] ? "Sunveil" : "Polaris", whaleAction, dir, L, time);
                }
            }
            else if(whale!=null)
            {
                if (inView != whale.Root.gameObject.activeSelf) { whale.Root.gameObject.SetActive(inView); whaleCrossing.has = false; }
                if (inView)
                {
                    PlaceWhale(Mathf.Min(f, 1));
                    if (f > 1) whale.Root.localPosition += Vector3.down * ((f - 1) * .9f * L);
                    // The humpback's root is the middle of its body.
                    WhaleCrossing(whale.Root.position, "Humpback", "Breach and belly-flop", dir, L, time);
                }
            }

            // Secondary foam and runoff are paced in seconds, regardless of render refresh rate.
            if (time >= nextWhaleSpray)
            {
                nextWhaleSpray = time + .12f;
                if (t < Swell)
                    splash.Column(launch, .095f * L, 2, 3.6f, .44f);
                else if (whaleEnteredAt > 0 && time - whaleEnteredAt < .78f)
                    splash.Crown(hit, dir, .24f * L, .12f * L, 5, 6.5f, .66f);
                else if (f < .65f && whaleCrossing.has && whaleCrossing.last.y > WaterHeight)
                    splash.Drip(whaleCrossing.last, .08f * L, 3);
            }

            if (t > Swell + Air * 1.45f) { whaleStart = -1; if(activeWhale)activeWhale.gameObject.SetActive(false); if(whale!=null)whale.Root.gameObject.SetActive(false); nextWhale = time + Random.Range(30f, 55f); }
        }

        void WhaleCrossing(Vector3 body, string animal, string action, Vector3 dir, float L, float time)
        {
            int crossing = Track(ref whaleCrossing, body, animal, action, dir, L, true);
            var emitter = activeWhale ? activeWhale.transform : whale.Root;
            bool voiced = activeWhale && activeWhale.Voiced;
            if (crossing == 1 && !voiced) Call(BeachCall.WhaleBlow, crossingPoint, emitter);
            else if (crossing == 2)
            {
                whaleHit = crossingPoint;
                whaleEnteredAt = time;
                if (voiced) activeWhale.WaterSound(WaterSound.Slap, whaleHit);
                else Call(BeachCall.WhaleImpact, whaleHit, emitter);
            }
        }

        // Compares the body's middle with the waterline. Returns 1 when it just came out, 2 when it just went in.
        int Track(ref Crossing c, Vector3 body, string animal, string action, Vector3 along, float size, bool big)
        {
            float water = WaterHeight, dt = Time.deltaTime;
            if (!c.has || dt <= 0) { c.has = true; c.last = body; return 0; }
            float a = c.last.y - water, b = body.y - water;
            int result = 0;
            if ((a < 0) != (b < 0) && a != b && Time.time - c.lastSplash > .25f)
            {
                var at = Vector3.Lerp(c.last, body, a / (a - b));
                at.y = water;
                bool entry = b < 0;
                Splash(animal, action, at, c.last, body, along, size, Mathf.Abs(b - a) / dt, entry, big);
                crossingPoint = at;
                c.lastSplash = Time.time;
                result = entry ? 2 : 1;
            }
            c.last = body;
            return result;
        }

        void Splash(string animal, string action, Vector3 at, Vector3 before, Vector3 after, Vector3 along, float size, float speed, bool entry, bool big)
        {
            float weight = action == "Surface, blow and fluke dive" ? .52f :
                action == "Fluke-first tail flip" ? .77f : 1f;
            splash.Breach(at, along, size, speed, entry, big, weight);
            Splashed?.Invoke(this, new SplashRecord
            {
                animal = animal, action = action, entry = entry, at = at, before = before, after = after,
                water = WaterHeight, speed = speed, size = size, time = Time.time, frame = Time.frameCount
            });
        }

        void OnDestroy()
        {
            whale?.Destroy();
            foreach (var m in materials) if (m) Destroy(m);
            foreach (var m in meshes) if (m) Destroy(m);
        }
    }
}
