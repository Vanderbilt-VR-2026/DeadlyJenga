using DeadlyJenga.CandyArt;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.XR;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace DeadlyJenga.Presentation
{
    internal sealed partial class LobbyLiveMap
    {
        const float ZoomRange = 2.8f;
        const float ZoomFactor = 1.27f;
        enum SurfaceKind { Ocean, Lava, Sand, Ice, Snow }

        Material mapSurface, beaconMaterial;
        Mesh surfaceMesh, beaconMesh, islandMesh;
        MeshRenderer mapSurfaceSource;
        SurfaceKind surfaceKind;
        RectTransform zoomHint;
        Text zoomBinding, zoomTitle, zoomKey;
        RawImage gripDiagram;
        Image zoomProgress;
        bool zoomArmed, zoomHeld, zoomInputFocused;
        float zoom;

        void BuildDisplayDetails(Shader unlit)
        {
            zoomInputFocused = Application.isFocused;
            mapSurface = new Material(Resources.Load<Shader>("MarinaTableSurface") ?? unlit);
            surfaceMesh = new Mesh { name = "Tabletop environment tile" };
            surfaceMesh.vertices = new[] { new Vector3(-.5f, 0, -.5f), new Vector3(.5f, 0, -.5f),
                new Vector3(-.5f, 0, .5f), new Vector3(.5f, 0, .5f) };
            surfaceMesh.uv = new[] { Vector2.zero, Vector2.right, Vector2.up, Vector2.one };
            surfaceMesh.triangles = new[] { 0, 2, 1, 1, 2, 3 };
            surfaceMesh.RecalculateBounds();

            beaconMaterial = new Material(unlit) { name = "Translucent live map beacon" };
            beaconMaterial.SetOverrideTag("RenderType", "Transparent");
            beaconMaterial.SetFloat("_Surface", 1);
            beaconMaterial.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            beaconMaterial.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            beaconMaterial.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            beaconMaterial.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            beaconMaterial.SetFloat("_ZWrite", 0);
            beaconMaterial.renderQueue = (int)RenderQueue.Transparent;
            const int sides = 8;
            var vertices = new Vector3[sides + 1];
            var indices = new int[sides * 3];
            vertices[sides] = Vector3.up;
            for (int i = 0; i < sides; i++)
            {
                float angle = i * Mathf.PI * 2 / sides;
                vertices[i] = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * .5f;
                indices[i * 3] = i;
                indices[i * 3 + 1] = sides;
                indices[i * 3 + 2] = (i + 1) % sides;
            }
            beaconMesh = new Mesh { name = "Tapered live map beacon", vertices = vertices, triangles = indices };
            beaconMesh.RecalculateBounds();
        }

        static bool IsWater(string shader) => shader is "Candy Tropical/Ocean" or "Candy Tropical/Flow Water"
            or "DeadlyJenga/Shrine City/Moonlit Water" or "DeadlyJenga/Ninja/Water";

        void BuildMapSurface(Transform root, MeshRenderer[] renderers, CandyEnvironment environment, bool showIsland)
        {
            SurfaceKind kind = SurfaceKind.Ocean;
            MeshRenderer source = environment?.waterRenderer as MeshRenderer;
            int priority = 0;
            foreach (var renderer in renderers)
            {
                if (!renderer.enabled || renderer == environment?.sandRenderer) continue;
                var material = renderer.sharedMaterial;
                if (!material || !material.shader) continue;
                string shader = material.shader.name;
                if (shader == "DeadlyJenga/Needlefrost/Sea" && material.GetFloat("_ContactFoam") > .5f) continue;
                int rank = shader switch
                {
                    "DeadlyJenga/Caldera/Lava" or "DeadlyJenga/Sphinx Junction/Dry flowing sand"
                        or "DeadlyJenga/Needlefrost/Sea" => 3,
                    _ => IsWater(shader) ? 2 : 0
                };
                var bounds = renderer.bounds;
                if (rank <= priority || bounds.size.x < footprint.size.x * .7f ||
                    bounds.size.z < footprint.size.z * .7f || !WithinFootprint(bounds.center)) continue;
                source = renderer;
                priority = rank;
                kind = shader switch
                {
                    "DeadlyJenga/Caldera/Lava" => SurfaceKind.Lava,
                    "DeadlyJenga/Sphinx Junction/Dry flowing sand" => SurfaceKind.Sand,
                    "DeadlyJenga/Needlefrost/Sea" => SurfaceKind.Ice,
                    _ => SurfaceKind.Ocean
                };
            }

            if (priority == 0 && root.GetComponentInChildren<ChristmasTownAtmosphere>()) kind = SurfaceKind.Snow;
            else if (priority == 0 && (!source || !source.enabled)) kind = SurfaceKind.Sand;
            surfaceKind = kind;
            mapSurfaceSource = source;
            var src = source ? source.sharedMaterial : null;
            appearance.Clear();
            if (source) source.GetPropertyBlock(appearance);
            Color Read(string name, Color fallback)
            {
                int id = Shader.PropertyToID(name);
                if (appearance.HasColor(id)) return appearance.GetColor(id);
                return src && src.HasProperty(id) ? src.GetColor(id) : fallback;
            }

            var (deep, shallow, edge) = kind switch
            {
                SurfaceKind.Lava => (new Color(.12f, .035f, .025f), new Color(.88f, .12f, .014f), new Color(1f, .63f, .11f)),
                SurfaceKind.Sand => (new Color(.66f, .39f, .20f), new Color(.97f, .76f, .47f), new Color(1f, .89f, .64f)),
                SurfaceKind.Snow => (new Color(.54f, .66f, .77f), new Color(.91f, .95f, .98f), Color.white),
                SurfaceKind.Ice => (new Color(.05f, .13f, .24f), new Color(.24f, .48f, .64f), new Color(.73f, .88f, .94f)),
                _ => (Read("_Deep", new Color(.025f, .23f, .44f)), Read("_Shallow", new Color(.06f, .67f, .67f)),
                    Read("_Foam", new Color(.81f, .98f, .94f)))
            };
            var layer = MakeMesh("Live map surface - " + kind, surfaceMesh, mapSurface);
            layer.transform.SetParent(miniature, false);
            float width = 1.79f / scale;
            layer.transform.localScale = new Vector3(width, 1, width);
            layer.transform.localPosition = Vector3.down * (.001f / scale);
            var props = new MaterialPropertyBlock();
            props.SetColor("_BaseColor", deep);
            props.SetColor("_Shallow", shallow);
            props.SetColor("_Edge", edge);
            props.SetFloat("_Kind", (int)kind);
            if (kind == SurfaceKind.Sand && src && src.HasProperty("_SandTex") && src.GetTexture("_SandTex") is Texture sand)
            {
                props.SetTexture("_Terrain", sand);
                props.SetFloat("_UseTexture", 1);
            }
            if (kind == SurfaceKind.Ocean && showIsland && appearance.HasVector(Shader.PropertyToID("_Island")))
            {
                var island = appearance.GetVector("_Island");
                props.SetVector("_Island", new Vector4((island.x - origin.x) / width, (island.y - origin.z) / width,
                    island.z / width, island.w / width));
            }
            layer.SetPropertyBlock(props);
        }

        void BuildIslandSurface(MeshRenderer sand)
        {
            if (!sand || !sand.enabled || !sand.TryGetComponent<CandySandbar>(out var shore) ||
                !shore.profile || shore.HalfSize.x <= 0) return;

            const int steps = 48;
            const int row = steps + 1;
            float width = 1.79f / scale;
            var vertices = new Vector3[row * row];
            var triangles = new int[steps * steps * 6];
            int index = 0;
            for (int z = 0; z < row; z++)
                for (int x = 0; x < row; x++)
                {
                    var point = origin + new Vector3((x / (float)steps - .5f) * width, 0,
                        (z / (float)steps - .5f) * width);
                    var local = shore.transform.InverseTransformPoint(point);
                    local.y = shore.SampleHeight(new Vector2(local.x, local.z));
                    var height = shore.transform.TransformPoint(local).y - origin.y;
                    int i = z * row + x;
                    vertices[i] = new Vector3(point.x - origin.x, Mathf.Max(-.008f / scale, height), point.z - origin.z);
                    if (x == steps || z == steps) continue;
                    triangles[index++] = i;
                    triangles[index++] = i + row;
                    triangles[index++] = i + 1;
                    triangles[index++] = i + 1;
                    triangles[index++] = i + row;
                    triangles[index++] = i + row + 1;
                }

            islandMesh = new Mesh { name = "Clipped match shoreline", vertices = vertices, triangles = triangles };
            islandMesh.RecalculateNormals();
            var replica = MakeMesh("Miniature island terrain", islandMesh, sand.sharedMaterial);
            replica.transform.SetParent(miniature, false);
            appearance.Clear();
            sand.GetPropertyBlock(appearance);
            appearance.SetFloat("_WaterHeight", miniature.position.y - .001f);
            appearance.SetFloat("_CoastShadowReady", 0);
            replica.SetPropertyBlock(appearance);
        }

        void AddBeacon(Participant participant)
        {
            participant.beaconRenderer = MakeMesh("Player locator beacon", beaconMesh, beaconMaterial);
            var beam = participant.beaconRenderer.transform;
            beam.SetParent(participant.marker, false);
            beam.localPosition = Vector3.up * .35f;
            beam.localScale = new Vector3(.91f, 4.2f, .91f);
        }

        void SetMarkerColor(Participant participant, Color playerColor)
        {
            var tint = Color.Lerp(playerColor, Color.white, .18f);
            tint.a = 1;
            color.SetColor("_BaseColor", tint);
            participant.markerRenderer.SetPropertyBlock(color);
            tint.a = .42f;
            color.SetColor("_BaseColor", tint);
            participant.beaconRenderer.SetPropertyBlock(color);
        }

        static bool ReadGrip(bool left, out bool held)
        {
            bool found = false;
            held = false;
            foreach (var device in InputSystem.devices)
            {
                if (device is not XRController controller || !controller.isTracked.isPressed) continue;
                foreach (var usage in controller.usages)
                {
                    if (usage != (left ? CommonUsages.LeftHand : CommonUsages.RightHand)) continue;
                    var button = controller.TryGetChildControl<ButtonControl>("gripPressed")
                        ?? controller.TryGetChildControl<ButtonControl>("gripButton");
                    var analog = controller.TryGetChildControl<AxisControl>("grip");
                    if (button == null && analog == null) continue;
                    found = true;
                    held |= button?.isPressed == true || (analog != null && analog.ReadValue() >= .55f);
                }
            }
            return found;
        }

        void UpdateZoom(Camera eye)
        {
            var delta = transform.position + Vector3.up * .23f - eye.transform.position;
            bool nearby = delta.sqrMagnitude <= ZoomRange * ZoomRange;
            bool facing = Vector3.Dot(eye.transform.forward, delta.normalized) >= (zoomHeld ? .72f : .83f);
            bool vr = viewer.IsVR;
            bool left = viewer.Player?.gameObject.GetComponent<IBlasterControls>()?.LeftHanded != true;
            bool held;
            bool available = vr ? ReadGrip(left, out held) : ReadKeyboard(out held);
            bool canZoom = nearby && facing && available && !viewer.MenuOpen &&
                viewer.Player?.InputSuspended == false && !EmoteWheel.IsOpen && zoomInputFocused;
            if (!canZoom) zoomArmed = false;
            else if (!held) zoomArmed = true;
            zoomHeld = zoomArmed && held;
            zoom = Mathf.MoveTowards(zoom, zoomHeld ? 1 : 0, Time.unscaledDeltaTime * 3.5f);
            miniature.localScale = Vector3.one * (scale * Mathf.Lerp(1, ZoomFactor, Mathf.SmoothStep(0, 1, zoom)));
            if (zoomHint) zoomHint.gameObject.SetActive(canZoom);
            if (!canZoom) return;

            if (!zoomHint) BuildZoomHint();
            zoomTitle.text = zoomHeld ? "LIVE MAP · ZOOMED" : "LIVE MAP";
            zoomBinding.text = zoomHeld ? "Release to reset" : (vr ? left ? "Hold left grip to zoom" : "Hold right grip to zoom" : "Hold Z to zoom");
            gripDiagram.texture = CandyHudVisuals.ControllerDiagram(4, left);
            gripDiagram.gameObject.SetActive(vr);
            zoomKey.gameObject.SetActive(!vr);
            zoomProgress.fillAmount = zoom;
            Vector3 horizontal = Vector3.ProjectOnPlane(delta, Vector3.up).normalized;
            if (horizontal.sqrMagnitude < .1f) horizontal = transform.forward;
            zoomHint.position = transform.position - horizontal * 1.04f + Vector3.up * .18f;
            zoomHint.rotation = Quaternion.LookRotation(zoomHint.position - eye.transform.position, Vector3.up);
        }

        static bool ReadKeyboard(out bool held)
        {
            held = Keyboard.current?.zKey.isPressed == true;
            return Keyboard.current != null;
        }

        void OnEnable() => CandyDisasterVisuals.FireAppearanceChanged += MarkFireAppearanceDirty;

        void OnDisable()
        {
            CandyDisasterVisuals.FireAppearanceChanged -= MarkFireAppearanceDirty;
            if (miniature) ResetReplica();
        }

        void OnApplicationFocus(bool focused)
        {
            zoomInputFocused = focused;
            if (!focused) ClearZoom();
        }

        void ClearZoom()
        {
            zoomHeld = zoomArmed = false;
            zoom = 0;
            if (zoomHint) zoomHint.gameObject.SetActive(false);
            if (miniature && scale > 0) miniature.localScale = Vector3.one * scale;
        }

        void BuildZoomHint()
        {
            var node = new GameObject("Live map zoom hint", typeof(RectTransform), typeof(Canvas));
            zoomHint = (RectTransform)node.transform;
            zoomHint.SetParent(transform, false);
            zoomHint.sizeDelta = new Vector2(340, 98);
            zoomHint.localScale = Vector3.one * .00165f;
            node.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            Image Plate(string name, Vector2 position, Vector2 size, Color tint)
            {
                var child = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                child.transform.SetParent(zoomHint, false);
                child.rectTransform.anchoredPosition = position;
                child.rectTransform.sizeDelta = size;
                child.sprite = CandyHudVisuals.Pill;
                child.type = Image.Type.Sliced;
                child.color = tint;
                child.raycastTarget = false;
                return child;
            }
            Plate("Mint border", Vector2.zero, new Vector2(340, 98), CandyHudVisuals.Mint);
            Plate("Ink panel", Vector2.zero, new Vector2(335, 93), new Color(.045f, .09f, .145f, .98f));
            Plate("Control keycap", new Vector2(-126, 0), new Vector2(58, 58), new Color(.13f, .23f, .29f));
            gripDiagram = new GameObject("Grip diagram", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            gripDiagram.transform.SetParent(zoomHint, false);
            gripDiagram.rectTransform.anchoredPosition = new Vector2(-126, 0);
            gripDiagram.rectTransform.sizeDelta = new Vector2(54, 54);
            gripDiagram.raycastTarget = false;

            Text Label(string name, int size, float y, Color tint)
            {
                var label = new GameObject(name, typeof(RectTransform), typeof(Text)).GetComponent<Text>();
                label.transform.SetParent(zoomHint, false);
                label.rectTransform.anchoredPosition = new Vector2(28, y);
                label.rectTransform.sizeDelta = new Vector2(244, 33);
                label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                label.fontSize = size;
                label.fontStyle = FontStyle.Bold;
                label.alignment = TextAnchor.MiddleLeft;
                label.color = tint;
                label.raycastTarget = false;
                return label;
            }
            zoomKey = Label("Keyboard key", 28, 0, CandyHudVisuals.Mint);
            zoomKey.rectTransform.anchoredPosition = new Vector2(-126, 0);
            zoomKey.alignment = TextAnchor.MiddleCenter;
            zoomKey.text = "Z";
            zoomTitle = Label("Title", 22, 15, CandyHudVisuals.Mint);
            zoomBinding = Label("Binding", 20, -15, Color.white);
            zoomProgress = Plate("Zoom progress", new Vector2(28, -36), new Vector2(240, 4), CandyHudVisuals.Mint);
            zoomProgress.type = Image.Type.Filled;
            zoomProgress.fillMethod = Image.FillMethod.Horizontal;
        }

        void DestroyDisplayDetails()
        {
            if (islandMesh) Destroy(islandMesh);
            Destroy(surfaceMesh);
            Destroy(mapSurface);
            Destroy(beaconMesh);
            Destroy(beaconMaterial);
        }
    }
}
