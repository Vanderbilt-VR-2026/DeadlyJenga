using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace DeadlyJenga.CastlePrototype
{
    public sealed partial class MovementTutorial
    {
        const int GemCount = 4;
        const int WalkableSurface = 1 << Layers.Surface;
        static readonly Color Seafoam = new Color(.55f, 1f, .87f);
        static readonly Color Amber = new Color(1f, .79f, .42f);
        static readonly float[] TrailTurns = { 0f, 32f, -32f, 60f, -60f };
        readonly Image[] gemIndicators = new Image[GemCount];
        Text journeyHeader, routeReadout;
        Transform gemBurst;
        Mesh gemBurstMesh;
        float gemBurstAt = -1f;
        float nextTrailAt;
        int lastGemDistance = -1;
        readonly List<Vector3> burstVertices = new List<Vector3>(192);
        readonly List<Color> burstColors = new List<Color>(192);
        readonly List<int> burstIndices = new List<int>(288);

        void HideLessonVisuals()
        {
            HideArrows();
            if (canvas) canvas.enabled = false;
            if (pin) pin.gameObject.SetActive(false);
            if (gemBurst) gemBurst.gameObject.SetActive(false);
            gemBurstAt = -1f;
            following = false;
        }

        void BuildJourneyReadout()
        {
            journeyHeader = Label(panel, "", new Vector2(146, 15), new Vector2(-59, 82), 10, TextAnchor.MiddleLeft);
            journeyHeader.fontStyle = FontStyle.Bold;
            journeyHeader.color = new Color(.69f, .93f, .95f);
            for (int i = 0; i < GemCount; i++)
            {
                var slot = Box(panel, new Vector2(8, 8), new Vector2(65 + i * 16, 82), Seafoam, true);
                slot.localRotation = Quaternion.Euler(0, 0, 45);
                gemIndicators[i] = slot.GetComponent<Image>();
            }
            routeReadout = Label(panel, "", new Vector2(254, 14), new Vector2(0, -54), 11, TextAnchor.MiddleCenter);
            routeReadout.fontStyle = FontStyle.Bold;
            routeReadout.color = Seafoam;
            BuildDirectionArrow();
        }

        void UpdateLessonHeader()
        {
            journeyHeader.text = combat ? "MARINA  /  PRACTICE" : inviting ? "MARINA  /  TRAINING" :
                $"MOVEMENT  /  {index + 1:00} OF {Titles.Length:00}";
            for (int i = 0; i < GemCount; i++)
            {
                var gem = gemIndicators[i];
                gem.enabled = !combat && !inviting;
                gem.color = i < index || i == index && confirmed != 0 ? Amber :
                    i == index ? Seafoam : new Color(.35f, .48f, .62f, .52f);
            }
            routeReadout.color = confirmed == 0 ? Seafoam : Amber;
            routeReadout.text = combat ? "" : inviting ? "FOLLOW FOUR GEMS THROUGH THE COURSE" :
                confirmed != 0 && index < GemCount ? $"GEM {index + 1} COLLECTED" : "";
            lastGemDistance = -1;
        }

        void UpdateRouteReadout(Camera view)
        {
            if (pin.gameObject.activeSelf && confirmed == 0)
            {
                int distance = Mathf.CeilToInt(Vector3.Distance(LessonFeet(), pin.position));
                if (distance != lastGemDistance)
                {
                    lastGemDistance = distance;
                    string action = index == 0 ? "FIRST GEM" : "NEXT GEM";
                    routeReadout.text = $"{action}  ·  {distance} m";
                }
            }
            UpdateEdgeArrow(view);
        }

        Vector3 LessonFeet()
        {
            var player = Session.Player;
            var capsule = player.gameObject.GetComponent<CharacterController>();
            if (!capsule) return player.transform.position;
            var bounds = capsule.bounds;
            return bounds.center - Vector3.up * bounds.extents.y;
        }

        void UpdateGemMarker()
        {
            var target = index == 0 ? course.position : Top(crates[index - 1]);
            float age = Time.unscaledTime - shownAt;
            pin.position = target + Vector3.up * ((index == 0 ? .84f : .14f) + .075f * Mathf.Sin(age * 3f));
            pin.rotation = Quaternion.Euler(0, age * 61f, 0);
            float reveal = Mathf.SmoothStep(.50f, 1.12f, age / .26f);
            pin.localScale = Vector3.one * (reveal + .065f * Mathf.Sin(age * 4.2f));
        }

        void UpdateFirstTrail(IMovementState motor)
        {
            if (!motor.Grounded)
            {
                HideArrows();
                return;
            }
            if (Time.unscaledTime < nextTrailAt) return;
            nextTrailAt = Time.unscaledTime + .27f;
            ribbon.Clear();
            blush.Clear();
            triangles.Clear();
            var foot = LessonFeet();
            if (TryTrailGround(foot, out var ground))
            {
                float endRange = .92f;
                for (int marker = 0; marker < 8; marker++)
                {
                    var ahead = Vector3.ProjectOnPlane(course.position - ground, Vector3.up);
                    if (ahead.sqrMagnitude <= endRange * endRange) break;
                    var forward = ahead.normalized;
                    if (!TryTrailStep(ground, forward, out var next)) break;
                    AddTrailChevron(next + Vector3.up * .032f, Vector3.ProjectOnPlane(next-ground, Vector3.up).normalized, marker);
                    ground = next;
                }
            }
            arrowMesh.Clear();
            arrowMesh.SetVertices(ribbon);
            arrowMesh.SetColors(blush);
            arrowMesh.SetTriangles(triangles, 0);
            arrows.SetActive(triangles.Count != 0);
        }

        bool TryTrailGround(Vector3 point, out Vector3 ground)
        {
            if (Physics.Raycast(point + Vector3.up * .68f, Vector3.down, out var hit, 1.4f,
                WalkableSurface, QueryTriggerInteraction.Ignore) && hit.normal.y >= .57f &&
                (Services.World == null || hit.point.y > Services.World.WaterHeight(hit.point)))
            {
                ground = hit.point;
                return true;
            }
            ground = default;
            return false;
        }

        bool TryTrailStep(Vector3 ground, Vector3 forward, out Vector3 next)
        {
            float remaining = (Vector3.ProjectOnPlane(course.position - ground, Vector3.up)).sqrMagnitude;
            foreach (var turn in TrailTurns)
            {
                var step = Quaternion.Euler(0, turn, 0) * forward * .9f;
                if (!TryTrailGround(ground + step * .5f, out var half) ||
                    !TryTrailGround(ground + step, out var end) || Mathf.Abs(end.y - half.y) > .37f ||
                    Mathf.Abs(half.y - ground.y) > .37f ||
                    (Vector3.ProjectOnPlane(course.position - end, Vector3.up)).sqrMagnitude >= remaining) continue;
                var span = end-ground;
                if (Physics.SphereCast(ground + Vector3.up * .47f, .23f, span.normalized,
                    out _, span.magnitude, WalkableSurface, QueryTriggerInteraction.Ignore)) continue;
                next = end;
                return true;
            }
            next = default;
            return false;
        }

        void AddTrailChevron(Vector3 at, Vector3 direction, int marker)
        {
            var rightSide = Vector3.Cross(Vector3.up, direction);
            var point = at + direction * .23f;
            var tipInside = at + direction * .10f;
            var back = at - direction * .16f;
            var tint = Color.Lerp(new Color(.30f,.67f,.96f,.78f),Seafoam,
                .53f + .36f*Mathf.Sin(Time.unscaledTime*4f - marker*.6f));
            tint.a = Mathf.Lerp(.96f,.46f,marker / 7f);
            AddQuad(ribbon, blush, triangles, arrows.transform,
                back - rightSide*.19f, back-rightSide*.10f, tipInside, point, tint);
            AddQuad(ribbon, blush, triangles, arrows.transform,
                point, tipInside, back+rightSide*.10f, back+rightSide*.19f, tint);
        }

        static void AddQuad(List<Vector3> vertices, List<Color> colors, List<int> indices, Transform space,
            Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color tint)
        {
            int first = vertices.Count;
            vertices.Add(space.InverseTransformPoint(a));
            vertices.Add(space.InverseTransformPoint(b));
            vertices.Add(space.InverseTransformPoint(c));
            vertices.Add(space.InverseTransformPoint(d));
            colors.Add(tint);
            colors.Add(tint);
            colors.Add(tint);
            colors.Add(tint);
            indices.Add(first);
            indices.Add(first+1);
            indices.Add(first+2);
            indices.Add(first);
            indices.Add(first+2);
            indices.Add(first+3);
        }

        void BeginGemBurst()
        {
            if (!gemBurst)
            {
                var fx = new GameObject("Local gem collection",typeof(MeshFilter),typeof(MeshRenderer));
                gemBurst = fx.transform;
                gemBurst.SetParent(transform,false);
                gemBurstMesh = new Mesh { name = "Tutorial gem reward" };
                gemBurstMesh.MarkDynamic();
                fx.GetComponent<MeshFilter>().sharedMesh = gemBurstMesh;
                var renderer = fx.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = pinMaterial;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
            gemBurst.position = pin.position + Vector3.up * .24f;
            gemBurstAt = Time.unscaledTime;
            gemBurst.gameObject.SetActive(true);
            UpdateGemBurst();
        }

        void UpdateGemBurst()
        {
            if (gemBurstAt < 0 || !gemBurst) return;
            float age = (Time.unscaledTime - gemBurstAt) / .48f;
            if (age >= 1f)
            {
                gemBurst.gameObject.SetActive(false);
                gemBurstAt = -1f;
                return;
            }
            burstVertices.Clear();
            burstColors.Clear();
            burstIndices.Clear();
            float ease = 1f-(1f-age)*(1f-age);
            var center = gemBurst.position;
            float radius = .16f + .40f*ease;
            var halo = Seafoam;
            halo.a = (1f-ease)*.85f;
            for (int i = 0; i < 24; i++)
            {
                float a = i * Mathf.PI / 12f, b = (i+1) * Mathf.PI / 12f;
                var first = Radial(a);
                var second = Radial(b);
                AddQuad(burstVertices, burstColors, burstIndices, gemBurst,
                    center+first*radius,center+second*radius,
                    center+second*(radius+.038f),center+first*(radius+.038f),halo);
            }
            var eye = Session.ActiveCamera.transform;
            for (int i = 0; i < 9; i++)
            {
                float angle = i * 2f * Mathf.PI / 9f;
                var outwards = Radial(angle);
                var at = center + outwards * (.12f + (.34f + (i%3)*.11f)*ease)
                    + Vector3.up * ((i%4+1)*.14f*ease - .21f*age*age);
                float size = .045f*(1f-age*.7f);
                var x = eye.right * size;
                var y = eye.up * size * 1.6f;
                var spark = i%3 == 0 ? Amber : Seafoam;
                spark.a = (1f-age)*.93f;
                AddQuad(burstVertices, burstColors, burstIndices, gemBurst,at+x,at+y,at-x,at-y,spark);
            }
            gemBurstMesh.Clear();
            gemBurstMesh.SetVertices(burstVertices);
            gemBurstMesh.SetColors(burstColors);
            gemBurstMesh.SetTriangles(burstIndices, 0);
        }

        static Vector3 Radial(float angle) => new Vector3(Mathf.Sin(angle), 0, Mathf.Cos(angle));
    }
}
