using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.Presentation
{
    // The approved pickup looks: weapon bubble orb (cyan/pink), speed bolt (lime) and jump arrow (violet).
    // Shared meshes and materials live in CandyPickupArt; this file builds and animates each pickup.
    public sealed partial class CandyEquipmentView
    {
        const float PadHeight = -.195f;
        // The sugar lattice sits just inside the bubble.
        internal const float HologramRadius = .96f;
        const float BubbleMargin = .035f;

        // Q95: the weapon's farthest point plus a small margin, the same on desktop and Quest.
        static float WeaponBubbleRadius(float modelRadius) => Mathf.Clamp(modelRadius + BubbleMargin, .2f, .5f);
        static Mesh bubbleSphere;
        static MaterialPropertyBlock pickupBlock;

        static Mesh BubbleSphere => bubbleSphere ? bubbleSphere :
            bubbleSphere = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");

        static MeshRenderer PickupPart(Transform parent, string name, Mesh mesh, Material material)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return renderer;
        }

        static Transform PickupComet(Transform parent, Mesh mesh, float radius)
        {
            var orbit = new GameObject("Comet orbit").transform;
            orbit.SetParent(parent, false);
            PickupPart(orbit, "Pickup comet", mesh, CandyPickupArt.Ribbon).transform.localScale = Vector3.one * radius;
            return orbit;
        }

        // The pad (and light column) stay on the ground while the core bobs.
        static void PickupGround(PickupVisual view, Material pad, float diameter)
        {
            view.fx = new GameObject("Pickup ground fx").transform;
            view.fx.SetParent(view.root, false);
            view.padRenderer = PickupPart(view.fx, "Pickup pad", CandyPickupArt.Quad, pad);
            view.pad = view.padRenderer.transform;
            view.pad.localPosition = Vector3.up * PadHeight;
            view.pad.localScale = new Vector3(diameter, 1, diameter);
        }

        static ParticleSystem IdleSparkles(Transform parent, string name, int max, float rate, Vector2 life,
            Vector2 speed, Vector2 size, params Color[] colors)
        {
            var system = CandyPickupParticles.Create(parent, name, max, CandyPickupArt.Sparkle);
            var main = system.main;
            main.loop = true;
            main.prewarm = true;
            main.duration = 2;
            main.startLifetime = new ParticleSystem.MinMaxCurve(life.x, life.y);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed.x, speed.y);
            main.startSize = new ParticleSystem.MinMaxCurve(size.x, size.y);
            main.startColor = CandyPickupParticles.Pick(colors);
            var emission = system.emission;
            emission.rateOverTime = rate;
            CandyPickupParticles.FadeOut(system, .2f);
            return system;
        }

        // Weapon: one thin soap-film shell, sugar lattice, sparkles and two comets, over a glowing pad.
        bool BuildWeaponBubble(PickupVisual view, float modelRadius)
        {
            if (!CandyPickupArt.Ready) return false;
            view.look = PickupLook.Weapon;
            // Q95: the bubble hugs the weapon and its sugar lattice. The old .42 m minimum (a clearance radius from the
            // first orb) kept every pickup bigger than its weapon; orbRadius is now the visible bubble itself.
            float radius = view.orbRadius = WeaponBubbleRadius(modelRadius);
            view.orb = new GameObject("Weapon pickup orb").transform;
            view.orb.SetParent(view.root, false);

            view.shell = PickupPart(view.orb, "Pickup bubble shell", BubbleSphere, CandyPickupArt.Bubble);
            // Scale by the sphere mesh's own size (the built-in sphere is not always unit diameter).
            float sphereRadius = Mathf.Max(.01f, BubbleSphere.bounds.extents.x);
            view.shell.transform.localScale = Vector3.one * (radius / sphereRadius);
            view.core = PickupPart(view.orb, "Pickup sugar lattice", CandyPickupArt.Lattice, CandyPickupArt.Sparkle).transform;
            view.core.localScale = Vector3.one * (radius * HologramRadius);

            view.spinA = PickupComet(view.orb, CandyPickupArt.CometCyan, radius * .90f);
            view.tiltA = Quaternion.Euler(24, 0, 10);
            view.spinB = PickupComet(view.orb, CandyPickupArt.CometPink, radius * .80f);
            view.tiltB = Quaternion.Euler(-38, 50, -20);

            var sparkles = IdleSparkles(view.orb, "Pickup sugar sparkles", 36, 18, new Vector2(1.2f, 2.4f),
                new Vector2(.02f, .06f), new Vector2(.012f, .028f),
                Color.white, CandyPickupArt.Sugar, CandyPickupArt.Cyan, CandyPickupArt.Pink);
            var shape = sparkles.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = radius * .85f;
            CandyPickupParticles.Start(sparkles);

            PickupGround(view, CandyPickupArt.WeaponPad, radius * 2.2f);
            return true;
        }

        // Speed: lime candy bolt, forward-leaning helix streaks, speed-line sparks, ink pad and light column.
        void BuildSpeedPickup(PickupVisual view)
        {
            if (!CandyPickupArt.Ready || !CandyPickupArt.Core) return;
            view.look = PickupLook.Speed;
            view.orbRadius = SpeedLook.Clearance;
            view.orb = new GameObject("Speed pickup").transform;
            view.orb.SetParent(view.root, false);

            view.coreRenderer = PickupPart(view.orb, "Speed bolt core", CandyPickupArt.Bolt, CandyPickupArt.Core);
            view.core = view.coreRenderer.transform;

            view.spinA = new GameObject("Speed streak helix").transform;
            view.spinA.SetParent(view.orb, false);
            view.tiltA = Quaternion.Euler(0, 0, -25);
            view.spinA.localRotation = view.tiltA;
            PickupPart(view.spinA, "Speed streaks", CandyPickupArt.SpeedStreaks, CandyPickupArt.Ribbon);

            var sparks = IdleSparkles(view.orb, "Speed line sparks", 26, 40, new Vector2(.35f, .6f),
                Vector2.zero, new Vector2(.012f, .022f),
                CandyPickupArt.Lime, CandyPickupArt.Lemon, CandyPickupArt.Ice, Color.white);
            var shape = sparks.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(.5f, .8f, .3f);
            CandyPickupParticles.Velocity(sparks, new Vector2(-2.4f, -1.6f), Vector2.zero, Vector2.zero);
            CandyPickupParticles.Stretch(sparks, .12f, 2f);
            CandyPickupParticles.Start(sparks);

            PickupGround(view, CandyPickupArt.SpeedPad, .95f);
            PickupPart(view.fx, "Speed light column", CandyPickupArt.SpeedColumn, CandyPickupArt.Column);
        }

        // Jump: violet double arrow on a spring inside a clear egg, climbing halo rings, rising sparkles,
        // ink pad and a light column that starts above the egg.
        void BuildJumpPickup(PickupVisual view)
        {
            if (!CandyPickupArt.Ready || !CandyPickupArt.Core || !CandyPickupArt.Rings) return;
            view.look = PickupLook.Jump;
            view.orbRadius = JumpLook.Clearance;
            view.orb = new GameObject("Jump pickup").transform;
            view.orb.SetParent(view.root, false);

            view.coreRenderer = PickupPart(view.orb, "Jump arrow core", CandyPickupArt.Arrow, CandyPickupArt.Core);
            view.core = view.coreRenderer.transform;
            view.shell = PickupPart(view.orb, "Pickup bubble shell", BubbleSphere, CandyPickupArt.Bubble);
            // .56 x .98 m egg; divide by the sphere mesh's diameter (the built-in sphere is not always 1 m).
            float sphereDiameter = Mathf.Max(.02f, BubbleSphere.bounds.size.x);
            view.shell.transform.localScale = new Vector3(.56f, .98f, .56f) / sphereDiameter;
            PickupPart(view.orb, "Jump halo rings", CandyPickupArt.Halo, CandyPickupArt.Rings);

            var sparks = IdleSparkles(view.orb, "Jump rising sparkles", 32, 20, new Vector2(1f, 1.8f),
                new Vector2(.35f, .75f), new Vector2(.014f, .028f),
                CandyPickupArt.Magenta, Color.white, CandyPickupArt.Violet);
            var shape = sparks.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 10;
            shape.radius = .2f;
            shape.position = new Vector3(0, -.4f, 0);
            shape.rotation = new Vector3(-90, 0, 0);
            CandyPickupParticles.Stretch(sparks, .25f, 1.4f);
            CandyPickupParticles.Start(sparks);

            PickupGround(view, CandyPickupArt.JumpPad, 1f);
            PickupPart(view.fx, "Jump light column", CandyPickupArt.JumpColumn, CandyPickupArt.Column);
        }

        // Colours only change when a pickup is focused or dropped, so this runs rarely.
        void StylePickup(PickupVisual view, bool focused)
        {
            int style = (focused ? 1 : 0) | (view.dropped ? 2 : 0);
            if (view.style == style) return;
            view.style = style;
            pickupBlock ??= new MaterialPropertyBlock();
            float glow = focused ? 1.55f : 1;
            bool jump = view.look == PickupLook.Jump;
            if (view.look == PickupLook.Weapon)
            {
                // The orbit ribbons and lattice read as a second outline against the dropped bubble.
                bool showAccents = !view.dropped;
                view.spinA.gameObject.SetActive(showAccents);
                view.spinB.gameObject.SetActive(showAccents);
                view.core.gameObject.SetActive(showAccents);
            }
            if (view.shell)
            {
                var high = jump ? CandyPickupArt.Magenta : view.dropped ? DroppedColor : CandyPickupArt.Cyan;
                if (focused) high = Color.Lerp(high, Color.white, .2f);
                pickupBlock.Clear();
                pickupBlock.SetColor("_RimHigh", high);
                pickupBlock.SetColor("_RimLow", jump ? CandyPickupArt.Violet : CandyPickupArt.Pink);
                pickupBlock.SetFloat("_Glow", glow);
                pickupBlock.SetFloat("_Egg", jump ? .6f : 0);
                pickupBlock.SetFloat("_Center", .03f);
                pickupBlock.SetFloat("_Film", jump ? .45f : .6f);
                view.shell.SetPropertyBlock(pickupBlock);
            }
            if (view.padRenderer)
            {
                var tint = view.look == PickupLook.Weapon ? (view.dropped ? DroppedColor : CandyPickupArt.Cyan) : Color.white;
                tint *= glow;
                tint.a = 1;
                pickupBlock.Clear();
                pickupBlock.SetColor("_BaseColor", tint);
                view.padRenderer.SetPropertyBlock(pickupBlock);
            }
            if (view.coreRenderer)
            {
                pickupBlock.Clear();
                pickupBlock.SetFloat("_Glow", focused ? 1.6f : 1);
                view.coreRenderer.SetPropertyBlock(pickupBlock);
            }
        }

        // Per-frame motion. No allocations here.
        void AnimatePickup(PickupVisual view, int id, float time)
        {
            if (!view.orb.gameObject.activeSelf) return;
            if (view.look == PickupLook.Weapon)
            {
                if (view.dropped) return;
                view.spinA.localRotation = view.tiltA * Quaternion.Euler(0, -time * 95 - id * 37, 0);
                view.spinB.localRotation = view.tiltB * Quaternion.Euler(0, -time * 68 + id * 53, 0);
                view.core.localRotation = Quaternion.Euler(0, time * 6, 0);
                return;
            }

            // Speed and jump cores turn to face the viewer so their shapes stay readable.
            var horizontalView = eye ? Vector3.ProjectOnPlane(eye.transform.forward, Vector3.up) : Vector3.forward;
            if (horizontalView.sqrMagnitude > .01f)
                view.orb.rotation = Quaternion.LookRotation(horizontalView);
            if (view.look == PickupLook.Speed)
            {
                view.spinA.localRotation = view.tiltA * Quaternion.Euler(0, -time * 160 - id * 29, 0);
                view.core.localRotation = Quaternion.Euler(0, 0, -12 + 4 * Mathf.Sin(time * 3.1f + id));
                // The pad's chevrons point the same way the streaks lean.
                if (view.pad) view.pad.rotation = view.orb.rotation;
            }
            else
            {
                view.core.localRotation = Quaternion.Euler(0, 18 * Mathf.Sin(time * .9f + id), 0);
                view.core.localPosition = Vector3.up * (.025f * Mathf.Abs(Mathf.Sin(time * 2.6f + id)));
            }
        }

        // Called when a pickup disappears during play. Only pops if it was ready and a character stood close
        // (so it was collected, not timed out or cleared).
        void PlayCollectBurst(PickupVisual view)
        {
            if (view.look == PickupLook.Classic || !view.ready || !view.root) return;
            if (view.expiresIn > 0 && view.expiresIn < .3f) return;
            var position = view.orb ? view.orb.position : view.root.position;
            if (!NearCharacter(position, 2.5f)) return;
            var style = view.look == PickupLook.Speed ? CandyPickupBurst.Style.Speed :
                view.look == PickupLook.Jump ? CandyPickupBurst.Style.Jump : CandyPickupBurst.Style.Weapon;
            CandyPickupBurst.Spawn(transform, style, position, view.root.position.y + PadHeight, view.orbRadius);
        }

        static bool NearCharacter(Vector3 point, float reach)
        {
            foreach (var mover in Tracked.Movers)
                if (mover is Component body && body && (body.transform.position - point).sqrMagnitude < reach * reach)
                    return true;
            return false;
        }
    }
}
