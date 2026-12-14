using Unity.Profiling;
using System.Collections.Generic;
using UnityEngine;
using DeadlyJenga.Core;

namespace DeadlyJenga.World.Hazards
{
    public sealed class TsunamiHazard : MapHazard, IWaveState, IWavePeakProfile, IWaveBearingSupportForecast, IWaveTuning, IDemoHazard
    {
        static readonly ProfilerMarker DJTsunamiMarker = new ProfilerMarker("DJ.Tsunami");
        static readonly ProfilerMarker OverlapMarker = new("DJ.Tsunami.Overlap");
        static readonly ProfilerMarker CollectMarker = new("DJ.Tsunami.CollectTargets");
        static readonly ProfilerMarker BearingForecastMarker = new("DJ.Tsunami.BearingForecast");
        [Header("Shape (metres)")]
        [Min(.1f)] public float height = 22;
        [Min(1)] public float depth = 28;
        [Min(0)] public float widthOverride;
        [Min(0)] public float widthMargin = 12;
        [Header("Approach")]
        public bool randomDirection = true;
        [Tooltip("Coming FROM this heading: 0 = north (+Z), 90 = east (+X).")]
        public float approachHeading;
        [Min(0)] public float offshoreDistance = 160;
        [Min(0)] public float warningTime = 5;
        [Min(.1f)] public float riseTime = 4;
        [Min(.1f)] public float approachSpeed = 8;
        [Min(0)] public float recessionDistance = 20;
        [Min(.1f)] public float fallTime = 4;
        [Tooltip("Base Duration is an optional safety timeout. Route timing normally determines lifetime.")]
        public bool useDurationTimeout;
        [Header("Forces")]
        [Min(0)] public float pushAcceleration = 9;
        [Min(0)] public float liftAcceleration = 5;
        [Min(.1f)] public float maximumCarriedSpeed = 12;
        [Min(.01f)] public float blockReferenceMass = 40;
        public bool affectPlayers = true, affectBlocks = true;
        public bool respectShelter;
        [Min(0)] public float damagePerSecond;
        [Header("Intensity multipliers")]
        [Range(0, 1)] public float heightIntensity = .5f;
        [Range(0, 1)] public float forceIntensity = 1;
        [Header("Obstacles")]
        [Tooltip("Fraction of the push removed directly behind an intact obstacle (a tower or anchored block). 0 = off.")]
        [Range(0, 1)] public float obstacleShelter = .6f;
        [Tooltip("Metres behind an obstacle over which the water around refills the gap and the shelter fades.")]
        [Min(.5f)] public float shelterRefill = 7;

        readonly Dictionary<object, WetTarget> wetTargets = new();
        // Shelter grid in wave space (across x along); water flows toward +along. Per wet receiver, the union of
        // all its wet colliders: along span, across span (metres) and its lowest point.
        const int ShelterX = 128, ShelterY = 48;
        readonly float[] shelterWeight = new float[ShelterX * ShelterY], shelterTop = new float[ShelterX * ShelterY];
        readonly float[] shelterRowWeight = new float[ShelterY], shelterRowTop = new float[ShelterY];
        readonly float[] shelterFade = new float[ShelterY];
        struct WetPlace { public float alongMin, alongMax, acrossMin, acrossMax, bottom; }
        struct WetTarget
        {
            public Target target;
            public float submerged;
            public WetPlace place;
        }
        sealed class Target
        {
            public IPushable push;
            public IDamageable damage;
            public IHazardMotion motion;
            public IWaterResistance resistance;
            public Rigidbody body;
        }
        readonly Dictionary<Collider, Target> targets = new Dictionary<Collider, Target>();
        Collider[] hits = new Collider[2048];
        IWorldQuery world;
        Vector3 start, direction, across, alongExtents, acrossExtents;
        Quaternion queryRotation;
        float age, width, peak, fallStart, lifetime, water, forceScale;
        public int LastTargetCount { get; private set; }
        public WaveFrame Wave { get; private set; }
        public bool Toggle => false;
        public IReadOnlyList<DisasterParameter> Parameters => new[] {
            new DisasterParameter("speed","Wave speed",.5f,30,approachSpeed,"m/s"),
            new DisasterParameter("force","Push / lift force",0,5,1,"×"),
            new DisasterParameter("height","Wave height",1,100,height,"m"),
            new DisasterParameter("width","Wave width (0 = fit map)",0,600,widthOverride,"m"),
            new DisasterParameter("warning","Warning time",0,15,warningTime,"s") };
        public void Configure(float[] values)
        {
            if(Active||values==null||values.Length!=Parameters.Count)throw new System.ArgumentException("Invalid tsunami settings.");
            foreach(float value in values)if(float.IsNaN(value)||float.IsInfinity(value))throw new System.ArgumentException("Settings must be finite.");
            Configure(values[0],values[1]);height=Mathf.Clamp(values[2],1,100);widthOverride=Mathf.Clamp(values[3],0,600);warningTime=Mathf.Clamp(values[4],0,15);
        }

        bool tuned;
        float originalPush, originalLift;
        public void Configure(float speed, float forceMultiplier)
        {
            if (Active || float.IsNaN(speed) || float.IsInfinity(speed) ||
                float.IsNaN(forceMultiplier) || float.IsInfinity(forceMultiplier)) return;
            if (!tuned) { originalPush = pushAcceleration; originalLift = liftAcceleration; tuned = true; }
            approachSpeed = Mathf.Clamp(speed, .5f, 30);
            float multiplier = Mathf.Clamp(forceMultiplier, 0, 5);
            pushAcceleration = originalPush * multiplier;
            liftAcceleration = originalLift * multiplier;
        }

        protected override bool ValidateSettings(out string error)
        {
            error = null;
            float[] values = { height, depth, widthOverride, widthMargin, offshoreDistance, warningTime,
                riseTime, approachSpeed, recessionDistance, fallTime, pushAcceleration, liftAcceleration,
                maximumCarriedSpeed, blockReferenceMass, damagePerSecond, heightIntensity, forceIntensity };
            foreach (float value in values)
                if (float.IsNaN(value) || float.IsInfinity(value) || value < 0) error = "Tsunami settings must be finite and nonnegative.";
            if (float.IsNaN(approachHeading) || float.IsInfinity(approachHeading) || height <= 0 || depth <= 0 || riseTime <= 0 || approachSpeed <= 0 ||
                fallTime <= 0 || maximumCarriedSpeed <= 0 || blockReferenceMass <= 0 || heightIntensity > 1 || forceIntensity > 1)
                error = "Tsunami dimensions, speeds and phase times must be positive; intensity multipliers must be 0..1.";
            return error == null;
        }

        protected override void BeginHazard(IWorldQuery map, Bounds bounds, float strength, float seconds)
        {
            world = map; age = 0;
            float angle = (randomDirection ? Random.Range(0f, 360f) : approachHeading) * Mathf.Deg2Rad;
            direction = -new Vector3(Mathf.Sin(angle), 0, Mathf.Cos(angle));
            across = Vector3.Cross(Vector3.up, direction);
            queryRotation = Quaternion.LookRotation(direction);
            alongExtents = new Vector3(Mathf.Abs(direction.x), 0, Mathf.Abs(direction.z));
            acrossExtents = new Vector3(Mathf.Abs(across.x), 0, Mathf.Abs(across.z));
            float reach = Mathf.Abs(direction.x) * bounds.extents.x + Mathf.Abs(direction.z) * bounds.extents.z;
            width = widthOverride > 0 ? widthOverride : (2 * Vector3.Dot(acrossExtents, bounds.extents) + widthMargin * 2) / .85f;
            water = map.WaterHeight(bounds.center);
            start = bounds.center - direction * (reach + offshoreDistance + depth * .5f);
            start.y = water;
            peak = height * Mathf.Lerp(1, strength, heightIntensity);
            forceScale = Mathf.Lerp(1, strength, forceIntensity);
            fallStart = warningTime + Mathf.Max(riseTime, (2 * reach + offshoreDistance + depth + recessionDistance) / approachSpeed);
            lifetime = fallStart + fallTime;
            if (useDurationTimeout) lifetime = Mathf.Min(lifetime, seconds);
            Tracked.Waves.Add(this);
            RefreshFrame();
        }

        void RefreshFrame()
        {
            float travelAge = Mathf.Max(0, age - warningTime);
            float envelope = Mathf.SmoothStep(0, 1, travelAge / riseTime) * (1 - Mathf.SmoothStep(0, 1, (age - fallStart) / fallTime));
            float nextAge = age + .02f;
            float nextEnvelope = Mathf.SmoothStep(0, 1, Mathf.Max(0, nextAge - warningTime) / riseTime) *
                (1 - Mathf.SmoothStep(0, 1, (nextAge - fallStart) / fallTime));
            Wave = new WaveFrame { active = true, center = start + direction * (approachSpeed * travelAge), direction = direction,
                width = width, depth = depth, height = peak * envelope, waterHeight = water, carriedSpeedLimit = maximumCarriedSpeed,
                speed = age >= warningTime ? approachSpeed : 0, heightRate = peak * (nextEnvelope - envelope) / .02f,
                warningRemaining = Mathf.Max(0, warningTime - age), remaining = Mathf.Max(0, lifetime - age) };
            transform.position = Wave.center;
        }

        void FixedUpdate()
        {
            using var measurement = DJTsunamiMarker.Auto();
            if (!Active) return;
            LastTargetCount = 0;
            if (Services.Session is IWorldAuthority authority && !authority.HasWorldAuthority) { End(); return; }
            age += Time.fixedDeltaTime;
            if (age >= lifetime) { End(); return; }
            RefreshFrame();
            if (Wave.height < .05f || forceScale <= 0 || pushAcceleration <= 0 && liftAcceleration <= 0 && damagePerSecond <= 0) return;
            var center = Wave.center + Vector3.up * (Wave.height * .5f - 1);
            var extents = new Vector3(width * .5f, Wave.height * .5f + 1, depth * .5f);
            int mask = (affectBlocks ? 1 << Layers.Block : 0) | (affectPlayers ? 1 << Layers.Survivor : 0);
            if (mask == 0) return;
            int count = QueryWaveHits(center, extents, mask);
            bool shelterOn = obstacleShelter > 0;
            CollectWetTargets(count, shelterOn);
            LastTargetCount = wetTargets.Count;
            ApplyWetTargets(shelterOn);
        }

        int QueryWaveHits(Vector3 center, Vector3 extents, int mask)
        {
            using var sample = OverlapMarker.Auto();
            while (true)
            {
                int count = Physics.OverlapBoxNonAlloc(center, extents, hits, queryRotation, mask, QueryTriggerInteraction.Collide);
                if (count < hits.Length || hits.Length >= 32768) return count;
                System.Array.Resize(ref hits, hits.Length * 2);
            }
        }

        void CollectWetTargets(int count, bool shelterOn)
        {
            using var sample = CollectMarker.Auto();
            wetTargets.Clear();
            if (shelterOn)
            {
                System.Array.Clear(shelterWeight, 0, shelterWeight.Length);
                System.Array.Clear(shelterTop, 0, shelterTop.Length);
                System.Array.Clear(shelterRowWeight, 0, shelterRowWeight.Length);
                System.Array.Clear(shelterRowTop, 0, shelterRowTop.Length);
            }
            float maximumSurface = water + Wave.height;
            for (int i = 0; i < count; i++)
            {
                var collider = hits[i];
                hits[i] = null;
                bool cached = targets.TryGetValue(collider, out var target);
                object receiver = null;
                bool alreadyWet = false;
                WetTarget previous = default;
                if (cached)
                {
                    receiver = (object)target.push ?? target.damage;
                    if (receiver == null) continue;
                    alreadyWet = wetTargets.TryGetValue(receiver, out previous);
                    // A full receiver no longer needs wetness samples, but its other shapes still cast shelter.
                    if (!shelterOn && alreadyWet && previous.submerged >= 1f) continue;
                }

                var bounds = collider.bounds;
                if (bounds.min.y >= maximumSurface) continue;
                if (!cached)
                {
                    target = new Target { push = HitAbilities.Get<IPushable>(collider), damage = HitAbilities.Get<IDamageable>(collider),
                        motion = HitAbilities.Get<IHazardMotion>(collider), resistance = HitAbilities.Get<IWaterResistance>(collider), body = HitAbilities.Get<Rigidbody>(collider) };
                    targets.Add(collider, target);
                    receiver = (object)target.push ?? target.damage;
                    if (receiver == null) continue;
                    alreadyWet = wetTargets.TryGetValue(receiver, out previous);
                    if (!shelterOn && alreadyWet && previous.submerged >= 1f) continue;
                }
                if (target.body && target.body.isKinematic && target.motion == null) continue;
                Vector3 point = bounds.center;
                var relative = point - Wave.center;
                float along = Vector3.Dot(relative, direction), lateral = Vector3.Dot(relative, across);
                float surface = ContactSurface(collider, bounds, Wave, along, lateral, ref point);
                float submerged = Mathf.Clamp01((surface - bounds.min.y) / Mathf.Max(.1f, bounds.size.y));
                if (submerged <= 0 || respectShelter && world.IsSheltered(point)) continue;
                bool deeper = !alreadyWet || submerged > previous.submerged;
                if (deeper)
                {
                    previous.target = target;
                    previous.submerged = submerged;
                }
                if (shelterOn)
                {
                    float hA = Vector3.Dot(bounds.extents, alongExtents), hX = Vector3.Dot(bounds.extents, acrossExtents);
                    var place = new WetPlace { alongMin = along - hA, alongMax = along + hA, acrossMin = lateral - hX, acrossMax = lateral + hX, bottom = bounds.min.y };
                    if (alreadyWet)
                    {
                        var known = previous.place;
                        place.alongMin = Mathf.Min(place.alongMin, known.alongMin); place.alongMax = Mathf.Max(place.alongMax, known.alongMax);
                        place.acrossMin = Mathf.Min(place.acrossMin, known.acrossMin); place.acrossMax = Mathf.Max(place.acrossMax, known.acrossMax);
                        place.bottom = Mathf.Min(place.bottom, known.bottom);
                    }
                    previous.place = place;
                    // Anchored blocks shelter what is behind them; blocks already riding the wave do not.
                    var body = target.body;
                    if (body && collider.gameObject.layer == Layers.Block)
                    {
                        float carried = body.isKinematic ? 0 : Mathf.Clamp01(Vector3.Dot(body.linearVelocity, direction) / Mathf.Max(1, Wave.speed));
                        float weight = 1 - carried;
                        if (weight > .15f) MarkShelter(along, lateral, hA, hX, weight, bounds.max.y);
                    }
                }
                if (deeper || shelterOn) wetTargets[receiver] = previous;
            }
        }

        static readonly ProfilerMarker ApplyForcesMarker = new("DJ.Tsunami.ApplyForces");

        void ApplyWetTargets(bool shelterOn)
        {
            using var sample = ApplyForcesMarker.Auto();
            float step = Time.fixedDeltaTime;
            var acceleration = direction * pushAcceleration + Vector3.up * liftAcceleration;
            var source = gameObject;
            int reach = 0;
            float inset = 0;
            if (shelterOn && wetTargets.Count > 0)
            {
                reach = Mathf.CeilToInt(shelterRefill / depth * ShelterY);
                inset = width / ShelterX * .5f;
                int rows = Mathf.Min(reach, ShelterY);
                for (int k = 0; k < rows; k++) shelterFade[k] = 1 - k / (float)(reach + 1);
            }
            foreach (var wet in wetTargets.Values)
            {
                var target = wet.target;
                float submerged = wet.submerged;
                if (target.push != null)
                {
                    var body = target.body;
                    float resistance = target.resistance?.WaterResistance ??
                        (body ? body.mass / blockReferenceMass : 1);
                    resistance = Mathf.Max(.1f, resistance);
                    Vector3 velocity = target.motion?.HazardVelocity ?? (body ? body.linearVelocity : Vector3.zero);
                    float force = forceScale * submerged * step / resistance;
                    if (shelterOn) force *= 1 - obstacleShelter * Shelter(wet.place, reach, inset);
                    float carried = new Vector2(Mathf.Max(0, Vector3.Dot(velocity, direction)), Mathf.Max(0, velocity.y)).magnitude;
                    var push = Vector3.ClampMagnitude(acceleration * force, Mathf.Max(0, maximumCarriedSpeed - carried));
                    if (push.sqrMagnitude > .000001f) target.push.Push(push, source);
                }
                if (damagePerSecond > 0) target.damage?.Damage(damagePerSecond * forceScale * submerged * step, source);
            }
        }

        void MarkShelter(float along, float lateral, float halfAlong, float halfAcross, float weight, float top)
        {
            int y0 = Mathf.Max(0, Mathf.FloorToInt(((along - halfAlong) / depth + .5f) * ShelterY)), y1 = Mathf.Min(ShelterY - 1, Mathf.FloorToInt(((along + halfAlong) / depth + .5f) * ShelterY));
            int x0 = Mathf.Max(0, Mathf.FloorToInt(((lateral - halfAcross) / width + .5f) * ShelterX)), x1 = Mathf.Min(ShelterX - 1, Mathf.FloorToInt(((lateral + halfAcross) / width + .5f) * ShelterX));
            if (x0 > x1) return;
            for (int y = y0; y <= y1; y++)
            {
                if (weight > shelterRowWeight[y]) shelterRowWeight[y] = weight;
                if (top > shelterRowTop[y]) shelterRowTop[y] = top;
                int row = y * ShelterX;
                for (int x = x0; x <= x1; x++)
                {
                    int i = row + x;
                    shelterWeight[i] = Mathf.Max(shelterWeight[i], weight);
                    shelterTop[i] = Mathf.Max(shelterTop[i], top);
                }
            }
        }

        // 0..1: how much an intact obstacle upstream (and at least as tall) blocks the water reaching this receiver.
        float Shelter(WetPlace place, int reach, float inset)
        {
            // Only cells strictly upstream of the receiver's own front face, and only across its own width.
            int front = Mathf.FloorToInt((place.alongMin / depth + .5f) * ShelterY) - 1;
            // Ignore cells the receiver merely grazes at its sides.
            int x0 = Mathf.Max(0, Mathf.FloorToInt(((place.acrossMin + inset) / width + .5f) * ShelterX));
            int x1 = Mathf.Min(ShelterX - 1, Mathf.FloorToInt(((place.acrossMax - inset) / width + .5f) * ShelterX));
            if (x1 < x0) x0 = x1 = Mathf.Clamp(Mathf.FloorToInt(((place.acrossMin + place.acrossMax) * .5f / width + .5f) * ShelterX), 0, ShelterX - 1);
            float best = 0;
            float minimumTop = place.bottom + .3f;
            for (int k = 0; k < reach; k++)
            {
                int y = front - k;
                if (y < 0) break;
                float fade = shelterFade[k];
                // Weight is at most one. Later rows cannot beat this upper bound.
                if (fade <= best) break;
                // Neither bound needs to be from the same cell. Rows that pass still use the original cell test.
                if (shelterRowTop[y] <= minimumTop || shelterRowWeight[y] * fade <= best) continue;
                int row = y * ShelterX;
                for (int x = x0; x <= x1; x++)
                {
                    int i = row + x;
                    if (shelterWeight[i] > 0 && shelterTop[i] > minimumTop) best = Mathf.Max(best, shelterWeight[i] * fade);
                }
            }
            return best;
        }

        public static float SurfaceHeight(WaveFrame wave, Vector3 point)
        {
            Vector3 relative = point - wave.center;
            return SurfaceHeight(wave, Vector3.Dot(relative, wave.direction),
                Vector3.Dot(relative, Vector3.Cross(Vector3.up, wave.direction)));
        }

        float ContactSurface(Collider collider, Bounds bounds, WaveFrame wave, float along, float lateral, ref Vector3 point)
        {
            float surface = SurfaceHeight(wave, along, lateral);
            if (surface >= bounds.max.y || collider.gameObject.layer != Layers.Block || !(collider is BoxCollider box)) return surface;
            float crest = wave.depth * TsunamiProfile.CrestAlong;
            float halfAlong = Vector3.Dot(bounds.extents, alongExtents);
            float bestAlong = Mathf.Clamp(crest, along - halfAlong, along + halfAlong);
            float bestLateral = Mathf.Sign(lateral) * Mathf.Max(0, Mathf.Abs(lateral) - Vector3.Dot(bounds.extents, acrossExtents));
            if (SurfaceHeight(wave, bestAlong, bestLateral) <= Mathf.Max(surface, bounds.min.y)) return surface;
            float flatWidth = wave.width * .425f;
            var sample = point + direction * (crest - along) + across * (Mathf.Clamp(lateral, -flatWidth, flatWidth) - lateral);
            var nearest = box.ClosestPoint(sample);
            var offset = nearest - wave.center;
            float edgeSurface = SurfaceHeight(wave, Vector3.Dot(offset, direction), Vector3.Dot(offset, across));
            if (edgeSurface <= surface) return surface;
            point = nearest;
            return edgeSurface;
        }

        public float SupportContactDepth(Collider support, WaveFrame wave, float horizonSeconds)
        {
            if (!support || !support.enabled || !wave.active || wave.width <= 0 || wave.depth <= 0) return 0;
            var bounds = support.bounds;
            var point = bounds.center;
            var offset = point - wave.center;
            float along = Vector3.Dot(offset, direction), lateral = Vector3.Dot(offset, across);
            float extentAlong = Vector3.Dot(bounds.extents, alongExtents);
            float extentAcross = Vector3.Dot(bounds.extents, acrossExtents);
            float travel = Mathf.Max(0, Mathf.Min(wave.remaining, horizonSeconds) * wave.speed);
            if (Mathf.Abs(lateral) - extentAcross >= wave.width * .5f || along + extentAlong <= -wave.depth * .5f ||
                along - extentAlong - travel >= wave.depth * .5f) return 0;
            float highest = ContactSurface(support, bounds, wave, along, lateral, ref point);
            if (travel <= 0 || highest >= bounds.max.y) return Mathf.Max(0, highest - bounds.min.y);

            float closestSide = Mathf.Sign(lateral) * Mathf.Max(0, Mathf.Abs(lateral) - extentAcross);
            float peak = TsunamiProfile.PeakAlong((along - extentAlong - travel) / wave.depth,
                (along + extentAlong) / wave.depth, closestSide / wave.width) * wave.depth;
            float first = Mathf.Clamp(along - extentAlong - peak, 0, travel);
            float middle = Mathf.Clamp(along - peak, 0, travel);
            highest = Mathf.Max(highest, PredictedSurface(first));
            if (middle > first) highest = Mathf.Max(highest, PredictedSurface(middle));
            return Mathf.Max(0, highest - bounds.min.y);

            float PredictedSurface(float advance)
            {
                var next = wave;
                next.center += direction * advance;
                next.height += Mathf.Max(0, wave.heightRate) * Mathf.Min(1.5f, advance / wave.speed);
                var sample = bounds.center;
                return ContactSurface(support, bounds, next, along - advance, lateral, ref sample);
            }
        }

        public float BearingContactDepth(Collider support, WaveFrame wave, float horizonSeconds)
        {
            if (!affectBlocks || !wave.active || !support || !support.enabled || !support.attachedRigidbody ||
                support.attachedRigidbody.isKinematic || support.gameObject.layer != Layers.Block) return 0;
            var bounds = support.bounds;
            var offset = bounds.center - wave.center;
            float travel = Mathf.Max(0, Mathf.Min(wave.remaining, horizonSeconds) * wave.speed);
            float along = Vector3.Dot(offset, direction);
            float alongReach = Vector3.Dot(bounds.extents, alongExtents) + wave.depth * .5f + .4f;
            if (along < -alongReach || along - travel > alongReach ||
                Mathf.Abs(Vector3.Dot(offset, across)) > Vector3.Dot(bounds.extents, acrossExtents) + wave.width * .5f + .4f) return 0;

            using var measurement = BearingForecastMarker.Auto();
            float highest = 0;
            Collider previous = null;
            for (int i = 0; i < 5; i++)
            {
                var point = new Vector3(bounds.center.x, bounds.min.y - .03f, bounds.center.z);
                if (i < 4)
                {
                    point.x += (i < 2 ? -.65f : .65f) * bounds.extents.x;
                    point.z += (i % 2 == 0 ? -.65f : .65f) * bounds.extents.z;
                }
                // Check the sampled underside belongs to this shape, including when the block tilts.
                if (!support.Raycast(new Ray(point, Vector3.up), out var underside, .37f)) continue;
                // Start above the shared face so the cast can see a touching lower collider.
                if (!Physics.Raycast(underside.point + .08f * Vector3.up, Vector3.down, out var hit, .45f,
                        1 << Layers.Block, QueryTriggerInteraction.Ignore) ||
                    hit.collider == previous || !hit.rigidbody || hit.rigidbody == support.attachedRigidbody ||
                    hit.rigidbody.isKinematic || hit.normal.y < .6f) continue;
                previous = hit.collider;
                highest = Mathf.Max(highest, SupportContactDepth(hit.collider, wave, horizonSeconds));
            }
            return highest;
        }

        static float SurfaceHeight(WaveFrame wave, float along, float lateral)
        {
            if (Mathf.Abs(along)>=wave.depth*.5f || Mathf.Abs(lateral)>=wave.width*.5f) return float.NegativeInfinity;
            return wave.waterHeight+wave.height*Fraction(along/wave.depth,lateral/wave.width);
        }

        float IWavePeakProfile.PeakAlong(float fromAlong,float toAlong,float lateral) => TsunamiProfile.PeakAlong(fromAlong,toAlong,lateral);
        float IWaveSurfaceProfile.CrestAlong => TsunamiProfile.CrestAlong;
        float IWaveSurfaceProfile.SurfaceFraction(float along,float lateral) => Fraction(along,lateral);

        static float Fraction(float along,float lateral)
        {
            float t=along+.5f, edgeDistance=Mathf.Abs(lateral)*2;
            if(Mathf.Abs(along)>=.5f || edgeDistance>=1)return 0;
            if(TsunamiProfile.Available)return TsunamiProfile.Envelope(along,lateral);
            float shape=t<.72f ? Mathf.SmoothStep(0,1,t/.72f) : 1-Mathf.SmoothStep(0,1,(t-.72f)/.28f);
            float edge=edgeDistance<=.85f ? 1 : 1-Mathf.SmoothStep(0,1,(edgeDistance-.85f)/.15f);
            return shape*edge;
        }

        protected override void EndHazard()
        {
            Tracked.Waves.Remove(this); Wave = default; wetTargets.Clear(); targets.Clear();
        }
    }
}
