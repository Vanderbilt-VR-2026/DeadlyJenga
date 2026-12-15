using System;
using System.Collections;
using System.IO;
using DeadlyJenga.Core;
using DeadlyJenga.CandyPlayers;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    [InitializeOnLoad]
    public static class WardrobeFitChecks
    {
        const string Key = "WardrobeFitChecks";
        static WardrobeFitChecks()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (!SessionState.GetBool(Key, false)) return;
                if (state == PlayModeStateChange.EnteredPlayMode)
                    new GameObject(Key).AddComponent<MayhemMarinaChecksDriver>().StartCoroutine(Check());
                if (state != PlayModeStateChange.EnteredEditMode) return;
                SessionState.SetBool(Key, false);
                SessionState.EraseBool(Key + "SecondTrio");
                SessionState.EraseBool(Key + "Hair");
                SessionState.EraseBool(Key + "Studies");
                SessionState.EraseBool(Key + "MoreHair");
                SessionState.EraseBool(Key + "Critters");
                SessionState.EraseBool(Key + "Sampler");
                SessionState.EraseBool(Key + "Accessories");
                SessionState.EraseBool(Key + "Festival");
                SessionState.EraseBool(Key + "Tactical");
                SessionState.EraseBool(Key + "Encore");
                SessionState.EraseBool(Key + "MoreAccessories");
                SessionState.EraseBool(Key + "Clothes");
                int code = SessionState.GetInt(Key + "Exit", 2);
                if (SessionState.GetString("DJWarm.id", "") != "")
                    File.WriteAllText("Logs/Warm/exit.txt", code.ToString());
                else EditorApplication.Exit(code);
            };
        }

        public static void RunClothingStudies()
        {
            SessionState.SetBool(Key + "Clothes", true);
            RunCritters();
        }

        public static void RunEncore()
        {
            SessionState.SetBool(Key + "Encore", true);
            RunCritters();
        }

        public static void RunTactical()
        {
            SessionState.SetBool(Key + "Tactical", true);
            RunCritters();
        }

        public static void RunFestival()
        {
            SessionState.SetBool(Key + "Festival", true);
            RunCritters();
        }

        public static void RunMoreAccessories()
        {
            SessionState.SetBool(Key + "MoreAccessories", true);
            RunCritters();
        }

        public static void RunAccessoryStudies()
        {
            SessionState.SetBool(Key + "Accessories", true);
            RunCritters();
        }

        public static void RunCandySampler()
        {
            SessionState.SetBool(Key + "Sampler", true);
            RunCritters();
        }

        public static void RunCritters()
        {
            SessionState.SetBool(Key + "Critters", true);
            RunBatch();
        }

        public static void RunMoreHair()
        {
            SessionState.SetBool(Key + "MoreHair", true);
            RunHairStudies();
        }

        public static void RunHairStudies()
        {
            SessionState.SetBool(Key + "Studies", true);
            RunBatch();
        }

        public static void RunHair()
        {
            SessionState.SetBool(Key + "Hair", true);
            RunBatch();
        }

        public static void RunSecondTrio()
        {
            SessionState.SetBool(Key + "SecondTrio", true);
            RunBatch();
        }

        public static void RunBatch()
        {
            if (!Application.isBatchMode) throw new InvalidOperationException("Batch only");
            EditorSceneManager.OpenScene(ProjectPath.Find("Lobby.unity"));
            SessionState.SetInt(Key + "Exit", 2);
            SessionState.SetBool(Key, true);
            EditorApplication.EnterPlaymode();
        }

        static IEnumerator Check()
        {
            for (int i = 0; i < 60; i++) yield return null;
            var review = Review();
            while (true)
            {
                try
                {
                    if (!review.MoveNext())
                    {
                        SessionState.SetInt(Key + "Exit", 0);
                        break;
                    }
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                    break;
                }
                yield return review.Current;
            }
            EditorApplication.ExitPlaymode();
        }

        [Serializable]
        sealed class Catalog
        {
            public AvatarAppearance[] skins, hair, headgear, eyewear, back, extras;
        }

        static void CheckCatalog()
        {
            var avatar = Services.Session.Player.gameObject.GetComponent<CandyPlayerAvatar>();
            var data = JsonUtility.FromJson<Catalog>(Resources.Load<TextAsset>("WardrobeCatalog").text);
            var ember = data.skins.Single(s => s.skin == AvatarSkin.EmberDragon);
            if (CandyPlayerAvatar.WithStyle(default, CandyPlayerAvatar.StyleBits(ember)).skin != ember.skin)
                throw new InvalidOperationException("Ember style round trip");
            var items = data.hair.Concat(data.headgear).Concat(data.eyewear).Concat(data.back).Concat(data.extras)
                .Where(item => item.clothing == 0 && !item.poweredArmor).ToArray();
            int fitted = 0, covered = 0;
            foreach (var skin in data.skins)
            foreach (var item in items)
            {
                var look = item;
                look.skin = skin.skin;
                var fit = avatar.EvaluateAppearance(look);
                var got = fit.effective;
                if (got.skin != skin.skin || got.poweredArmor || got.clothing != 0)
                    throw new InvalidOperationException("Invalid resolved skin " + skin.skin);
                if (item.hair == got.hair && item.eyewear == got.eyewear && got.accessories == item.accessories)
                    ++fitted;
                else if (skin.skin == AvatarSkin.Default || string.IsNullOrEmpty(fit.reason))
                    throw new InvalidOperationException("Unexpected hidden item " + item.accessories + " on " + skin.skin);
                else ++covered;
            }
            Debug.Log($"PASS Wardrobe resolver {data.skins.Length} looks x {items.Length} items, {fitted} fitted and {covered} covered");
        }

        static IEnumerator ReviewTrio(CandyPlayerRig rig, Camera camera, CandyAvatarFrame rest)
        {
            foreach (var choice in new[] { AvatarSkin.Dragon, AvatarSkin.EmberDragon })
            {
                var look = new AvatarAppearance { skin = choice };
                var saved = CandyPlayerAvatar.SanitizeAppearance(JsonUtility.FromJson<AvatarAppearance>(JsonUtility.ToJson(look)));
                using var buffer = new MemoryStream();
                using var writer = new BinaryWriter(buffer);
                CharacterNetwork.CharacterWire.WriteSurvivor(writer, rest, 7, saved);
                buffer.Position = 0;
                using var reader = new BinaryReader(buffer);
                CharacterNetwork.CharacterWire.ReadSurvivor(reader, out _, out _, out var received, out _);
                if (saved.skin != choice || received.skin != choice || buffer.Position != buffer.Length)
                    throw new InvalidOperationException("Dragon appearance round trip failed " + choice);
            }
            Debug.Log("PASS Wardrobe green and Ember JSON and survivor packet round trips");
            var ids = SessionState.GetBool(Key + "SecondTrio", false)
                ? new[] { AvatarSkin.Penguin, AvatarSkin.Axolotl, AvatarSkin.Rabbit }
                : new[] { AvatarSkin.Fox, AvatarSkin.Gingerbread, AvatarSkin.Dragon };
            var old = camera.targetTexture;
            rig.gameObject.SetActive(false);
            var prefab = Resources.Load<CandyPlayerRig>("CandyPlayerVisual");
            var originalArt = typeof(CandyAvatarWardrobe).GetProperty("PreviewOriginalArt",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            const int reviewLayer = 30;
            camera.cullingMask = 1 << reviewLayer;
            var target = new RenderTexture(432, 480, 24);
            target.Create();
            var pixels = new Texture2D(432,480,TextureFormat.RGB24,false);
            var strip = new Texture2D(432*6,480*4,TextureFormat.RGB24,false);
            camera.targetTexture = target;
            void Capture(Vector3 focus, Vector3 offset)
            {
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.transform.position = focus + offset;
                camera.transform.LookAt(focus);
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0,0,432,480),0,0);
            }
            foreach (var id in ids)
            for (int pass = 0; pass < 2; pass++)
            {
                string prefix = pass == 0 ? "Fit-before-" : "Fit-";
                rig = Object.Instantiate(prefab);
                if (rig.TryGetComponent<CandyAvatarDetail>(out var detail)) detail.enabled = false;
                rig.SetColor(7);
                if (!rig.TryGetComponent<CandyAvatarWardrobe>(out var wardrobe))
                    wardrobe = rig.gameObject.AddComponent<CandyAvatarWardrobe>();
                originalArt.SetValue(wardrobe, pass == 0 && id != AvatarSkin.Dragon);
                var selected = id == AvatarSkin.Dragon && pass == 1 ? AvatarSkin.EmberDragon : id;
                var skin = Resources.Load<WardrobeSkinAsset>("WardrobeSkins/" + (id == AvatarSkin.EmberDragon ? AvatarSkin.Dragon : id));
                var measurements = new System.Text.StringBuilder();
                foreach (var p in skin.parts)
                {
                    var bounds = p.mesh.bounds;
                    var center = p.position + p.rotation * Vector3.Scale(bounds.center, p.scale);
                    measurements.AppendLine($"{p.anchor} {p.label} {center:F3} {Vector3.Scale(bounds.extents,p.scale):F3} {p.materials.FirstOrDefault()?.name}");
                }
                File.WriteAllText(ProjectPath.Report("Fit-" + id + ".txt"), measurements.ToString());
                rig.SetAppearance(new AvatarAppearance { skin = selected });
                foreach (var part in rig.GetComponentsInChildren<Renderer>()) part.gameObject.layer = reviewLayer;
                for (int i = 0; i < 30; i++) rig.ApplyFrame(rest,true,1f/60);
                RenderTexture.active = null;
                yield return null;
                Capture(rest.feet + Vector3.up * 1.43f, new Vector3(.51f,.12f,2.23f));
                File.WriteAllBytes(ProjectPath.Report(prefix + id + ".png"), pixels.EncodeToPNG());
                Capture(rest.feet + Vector3.up * 1.41f, new Vector3(2.11f,.21f,1.25f));
                File.WriteAllBytes(ProjectPath.Report(prefix + "angle-" + id + ".png"),pixels.EncodeToPNG());
                Capture(rest.feet + Vector3.up * 1.22f, new Vector3(.7f,.39f,-3.6f));
                File.WriteAllBytes(ProjectPath.Report(prefix + "back-" + id + ".png"),pixels.EncodeToPNG());
                if (id == AvatarSkin.Rabbit && pass == 1)
                {
                    var head = rig.HeadAnchor;
                    var focus = head.TransformPoint(new Vector3(0,-.080f,.239f));
                    foreach (int side in new[] { -1, 0, 1 })
                    {
                        Vector3 view = new Vector3(side*1.15f,-.09f,1).normalized;
                        Capture(focus, head.rotation * view * .63f);
                        File.WriteAllBytes(ProjectPath.Report($"Fit-rabbit-lip-{side}.png"),pixels.EncodeToPNG());
                    }
                }
                Vector3 origin = rest.feet;
                float previous = 0;
                float legChange = 0;
                for (int i = 0; i < 120; ++i)
                {
                    float t = i/60f;
                    float jump = .48f * Mathf.Max(0,Mathf.Sin((t-.94f)*Mathf.PI/.63f)) * (t > .94f ? 1 : 0);
                    origin += (i < 48 ? Vector3.forward : Vector3.left) * (i < 98 ? .06f : 0);
                    var sample = rest;
                    var delta = origin - rest.feet + Vector3.up*jump;
                    sample.feet += delta;
                    sample.head += delta;
                    sample.headRotation = Quaternion.Euler(8*Mathf.Sin(t*6),32*Mathf.Sin(t*4),0);
                    sample.left.position += delta;
                    sample.right.position += delta;
                    rig.ApplyFrame(sample,jump == 0,1f/60);
                    if (i % 5 != 4) continue;
                    // Unity updates skinned vertices once per rendered frame. Rigid attachments move immediately.
                    RenderTexture.active = null;
                    yield return null;
                    int n = i/5;
                    Capture(origin + Vector3.up*1.25f,new Vector3(1.5f,.15f,4.3f));
                    float step = rig.AppearanceBone(10).position.y - rig.AppearanceBone(13).position.y;
                    legChange = Mathf.Max(legChange, Mathf.Abs(step - previous));
                    previous = step;
                    strip.SetPixels32(n%6*432,(3-n/6)*480,432,480,pixels.GetPixels32());
                }
                if (legChange < .01f) throw new InvalidOperationException("Missing stride " + id);
                File.WriteAllBytes(ProjectPath.Report(prefix + "run-" + id + ".png"),strip.EncodeToPNG());
                rig.gameObject.SetActive(false);
                Object.Destroy(rig.gameObject);
            }
            camera.targetTexture = old;
            RenderTexture.active = old;
            target.Release();
            Object.Destroy(target);
            Object.Destroy(strip);
            Object.Destroy(pixels);
            Debug.Log("PASS Wardrobe three paired skin portraits and 144 motion samples");
        }

        static IEnumerator ReviewHairStudies(CandyPlayerRig prefab, Camera camera, CandyAvatarFrame frame)
        {
            const int layer = 30;
            var previous = camera.targetTexture;
            var old = RenderTexture.active;
            var target = RenderTexture.GetTemporary(480,528,24);
            var photo = new Texture2D(480,528,TextureFormat.RGB24,false);
            camera.cullingMask = 1 << layer;
            camera.targetTexture = target;
            var block = new MaterialPropertyBlock();
            var blue = new Color32(36,158,238,255);
            var palette = new Color32[] {
                new(244,97,149,255), new(47,151,246,255), new(145,94,239,255), new(255,140,59,255),
                new(78,207,168,255), new(235,86,122,255), new(182,105,70,255), new(255,98,145,255),
                new(96,118,230,255), new(172,93,221,255)
            };
            bool more = SessionState.GetBool(Key + "MoreHair", false);
            int index = more ? CandyAvatarWardrobe.HairStudyNames.Length : 0;
            foreach (var style in more ? CandyAvatarWardrobe.MoreHairNames : CandyAvatarWardrobe.HairStudyNames)
            {
                string prefix = "HairStudy-" + (++index).ToString("D2") + "-";
                void Capture(string view, Vector3 offset)
                {
                    var aim = frame.feet + Vector3.up*1.68f;
                    if (more && (view == "back" || view == "side"))
                    {
                        aim.y -= .115f;
                        offset *= 1.21f;
                    }
                    camera.transform.position = aim+offset;
                    camera.transform.LookAt(aim);
                    camera.Render();
                    RenderTexture.active = target;
                    photo.ReadPixels(new Rect(0,0,480,528),0,0);
                    File.WriteAllBytes(ProjectPath.Report(prefix+view+".png"),photo.EncodeToPNG());
                    RenderTexture.active = old;
                }
                var front = new Vector3(.31f,.075f,1.72f);
                foreach (bool fox in new[] {false,true})
                {
                    var rig = Object.Instantiate(prefab);
                    if (rig.TryGetComponent<CandyAvatarDetail>(out var detail)) detail.enabled=false;
                    rig.SetColor(7);
                    rig.SetTint(blue);
                    var look = new AvatarAppearance {
                        skin = fox ? AvatarSkin.Fox : AvatarSkin.Default,
                        eyewear = fox ? AvatarEyewear.Round : AvatarEyewear.None,
                        hairShade = fox ? AvatarHairShade.Dark : AvatarHairShade.Match
                    };
                    rig.SetAppearance(look);
                    var part = rig.GetComponent<CandyAvatarWardrobe>().PreviewHairStudy(rig,style);
                    var mesh = part.GetComponent<MeshFilter>().sharedMesh;
                    if (!mesh || mesh.vertexCount == 0 || mesh.vertices.Any(v=>!float.IsFinite(v.sqrMagnitude))
                        || part.transform.parent != rig.HeadAnchor || !part.sharedMaterial.shader.isSupported)
                        throw new InvalidOperationException("Invalid style " + style);
                    foreach(var item in rig.GetComponentsInChildren<Renderer>()) item.gameObject.layer=layer;
                    for (int i=0;i<30;i++) rig.ApplyFrame(frame,true,1f/60);
                    yield return null;
                    if (fox) Capture("fox",front);
                    else
                    {
                        Color Shade(AvatarHairShade shade)
                        {
                            look.hairShade = shade;
                            rig.SetAppearance(look);
                            rig.ApplyFrame(frame,true,1f/60);
                            if (!part || !part.gameObject.activeInHierarchy || part.sharedMaterial!=rig.headRenderer.sharedMaterial)
                                throw new InvalidOperationException("Lost hair or shared glaze " + style);
                            part.GetPropertyBlock(block);
                            return block.GetColor("_BaseColor");
                        }
                        var same = Shade(AvatarHairShade.Match);
                        Capture("same", front);
                        var light = Shade(AvatarHairShade.Light);
                        Capture("light",front);
                        var dark = Shade(AvatarHairShade.Dark);
                        Capture("dark",front);
                        Capture("side", new Vector3(-1.72f,.10f,.39f));
                        Capture("back", new Vector3(.73f,.15f,-1.69f));
                        if (same != (Color)blue || dark.grayscale>=same.grayscale || light.grayscale<=same.grayscale
                            || Shade(AvatarHairShade.Match)!=same)
                            throw new InvalidOperationException("Shade switch failed " + style);
                        rig.SetTint(palette[(index-1)%palette.Length]);
                        Shade(AvatarHairShade.Dark);
                        Capture("candy",front);
                    }
                    rig.gameObject.SetActive(false);
                    Object.Destroy(rig.gameObject);
                }
                Debug.Log("PASS " + style + " head mesh, shared glaze, match/light/dark/restore, Fox view");
            }
            camera.targetTexture = previous;
            RenderTexture.active = old;
            Object.Destroy(photo);
            RenderTexture.ReleaseTemporary(target);
        }

        static IEnumerator Review()
        {
            CheckCatalog();
            var prefab = Resources.Load<CandyPlayerRig>("CandyPlayerVisual");
            var rig = Object.Instantiate(prefab);
            var camera = new GameObject(Key).AddComponent<Camera>();
            camera.enabled = false;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.15f, .24f, .34f);
            camera.fieldOfView = 34;
            camera.farClipPlane = 6;
            var target = RenderTexture.GetTemporary(288, 360, 24);
            var old = RenderTexture.active;
            camera.targetTexture = target;
            var pixels = new Texture2D(288, 360, TextureFormat.RGB24, false);
            var feet = Vector3.up * 42;
            var frame = new CandyAvatarFrame { feet = feet, head = feet + Vector3.up * 1.6f,
                scale = 1, headRotation = Quaternion.identity };
            frame.left.position = feet + new Vector3(-.37f, .84f, .15f);
            frame.right.position = feet + new Vector3(.37f, .84f, .15f);
            frame.left.rotation = frame.right.rotation = frame.headRotation;
            frame.left.skeleton = CandyHandSkeleton.Rest(true, .32f);
            frame.right.skeleton = CandyHandSkeleton.Rest(false, .32f);
            rig.SetColor(7);
            bool rear = false;
            void Show(AvatarAppearance look, bool face = false)
            {
                rig.SetAppearance(look);
                rig.ApplyFrame(frame, true, 1f / 60);
                var aim = feet + Vector3.up * (face ? 1.62f : 1.09f);
                camera.transform.position = aim + new Vector3(.25f, .09f, rear ? -1 : 1) * (face ? 1.63f : 3.91f);
                camera.transform.LookAt(aim);
                foreach (var r in rig.GetComponentsInChildren<Renderer>())
                    if (!float.IsFinite(r.bounds.center.x) || r.sharedMaterials.Any(m => !m || !m.shader.isSupported))
                        throw new InvalidOperationException("Invalid renderer " + look.skin + "/" + r.name);
            }
            void Sheet(string name, AvatarAppearance[] looks, bool face, Action<int> afterPose = null)
            {
                int rows = (looks.Length + 7) / 8;
                var sheet = new Texture2D(288 * 8, 360 * rows, TextureFormat.RGB24, false);
                for (int i = 0; i < looks.Length; i++)
                {
                    Show(looks[i], face);
                    afterPose?.Invoke(i);
                    camera.Render();
                    RenderTexture.active = target;
                    pixels.ReadPixels(new Rect(0, 0, 288, 360), 0, 0);
                    sheet.SetPixels32(i % 8 * 288, (rows - 1 - i / 8) * 360, 288, 360, pixels.GetPixels32());
                }
                File.WriteAllBytes(ProjectPath.Report("Fit-" + name + ".png"), sheet.EncodeToPNG());
                Object.Destroy(sheet);
            }
            if (SessionState.GetBool(Key + "Studies", false))
            {
                rig.gameObject.SetActive(false);
                var studies = ReviewHairStudies(prefab,camera,frame);
                while (studies.MoveNext()) yield return studies.Current;
                Cleanup();
                yield break;
            }
            if (SessionState.GetBool(Key + "Critters", false))
            {
                const int layer = 30;
                camera.cullingMask = 1 << layer;
                var portrait = RenderTexture.GetTemporary(576, 672, 24);
                camera.targetTexture = portrait;
                var photo = new Texture2D(576,672,TextureFormat.RGB24,false);
                bool sampler = SessionState.GetBool(Key + "Sampler", false);
                bool accessories = SessionState.GetBool(Key + "Accessories", false);
                bool clothes = SessionState.GetBool(Key + "Clothes", false);
                bool more = SessionState.GetBool(Key + "MoreAccessories", false);
                bool enc = SessionState.GetBool(Key + "Encore", false);
                bool tac = SessionState.GetBool(Key + "Tactical", false);
                bool festival = SessionState.GetBool(Key + "Festival", false);
                var kinds = tac ? CandyAvatarWardrobe.TacticalNames : enc ? CandyAvatarWardrobe.EncoreNames : festival ? CandyAvatarWardrobe.FestivalNames : more ? CandyAvatarWardrobe.MoreAccessoryStudies : clothes ? CandyAvatarWardrobe.ClothingStudies : accessories ? CandyAvatarWardrobe.AccessoryStudies : sampler ? CandyAvatarWardrobe.CandySamplerNames : new[] { "Lime Frog", "Honeybee", "Berry Bat" };
                foreach (string kind in kinds)
                {
                    if (rig.TryGetComponent<CandyAvatarDetail>(out var detail)) detail.enabled = false;
                    rig.SetAppearance(default);
                    var model = rig.GetComponent<CandyAvatarWardrobe>();
                    if (enc) model.PreviewEncore(rig,kind);
                    else if (tac) model.PreviewTactical(rig,kind);
                    else if (festival) model.PreviewFestival(rig,kind);
                    else if (more) model.PreviewMoreAccessory(rig,kind);
                    else if (clothes) model.PreviewClothingStudy(rig,kind);
                    else if (accessories) model.PreviewAccessoryStudy(rig,kind);
                    else if (sampler) model.PreviewCandySampler(rig,kind);
                    else model.PreviewCandyCritter(rig,kind);
                    foreach (var part in rig.GetComponentsInChildren<Renderer>())
                    {
                        part.gameObject.layer = layer;
                        if (!part.sharedMaterial || !part.sharedMaterial.shader.isSupported)
                            throw new InvalidOperationException("Invalid material on " + part.name);
                    }
                    for (int step=0;step<30;step++) rig.ApplyFrame(frame,true,1f/60);
                    yield return null;
                    void Snap(string angle, float height, Vector3 offset)
                    {
                        var aim = feet + Vector3.up * height;
                        camera.transform.position = aim + offset;
                        camera.transform.LookAt(aim);
                        camera.Render();
                        RenderTexture.active = portrait;
                        photo.ReadPixels(new Rect(0,0,576,672),0,0);
                        File.WriteAllBytes(ProjectPath.Report("Critter-" + kind.Replace(" ","") + "-" + angle + ".png"),photo.EncodeToPNG());
                        RenderTexture.active = old;
                    }
                    if (tac)
                    {
                        int item=Array.IndexOf(kinds,kind);
                        bool head=item>=10 && item<17;
                        var kit=rig.GetComponentsInChildren<Renderer>().Where(p=>p.name.StartsWith("Visual - "+kind+" ")).ToArray();
                        if (kit.Length<2 || kit.Any(p=>head ? p.transform.parent!=rig.AppearanceBone(1) :
                            !(p is SkinnedMeshRenderer skin) || !skin.sharedMesh || skin.sharedMesh.vertexCount==0 ||
                            skin.sharedMesh.boneWeights.Any(w=>Mathf.Abs(w.weight0+w.weight1+w.weight2+w.weight3-1)>.001f)))
                            throw new InvalidOperationException("Invalid tactical mount on "+kind);
                        Snap("front",1.23f,new Vector3(.33f,.09f,2.82f));
                        Snap("side",1.24f,new Vector3(-2.52f,.16f,1.21f));
                        Snap("rear",1.24f,new Vector3(.45f,.18f,-2.8f));
                        Snap("face",head ? 1.48f : item==1 ? .875f : 1.07f,head ? new Vector3(.39f,.1f,1.70f) : new Vector3(.42f,.1f,item>=17 ? -2.38f : 2.20f));
                    }
                    else if (festival || enc)
                    {
                        var parts = rig.GetComponentsInChildren<MeshFilter>()
                            .Where(m => m.name.StartsWith("Visual - " + kind + " ")).ToArray();
                        if (!parts.Any(m => m.transform.parent == rig.AppearanceBone(1)) ||
                            !parts.Any(m => m.transform.parent == rig.AppearanceBone(0)) ||
                            parts.Any(m => !m.sharedMesh || m.sharedMesh.vertexCount == 0))
                            throw new InvalidOperationException("Incomplete skin " + kind);
                        Snap("front",1.41f,new Vector3(.31f,.10f,2.68f));
                        Snap("side",1.40f,new Vector3(-2.17f,.19f,1.35f));
                        Snap("rear",1.38f,new Vector3(.57f,.21f,-2.66f));
                        Snap("face",1.68f,new Vector3(.14f,.07f,1.73f));
                    }
                    else if (clothes)
                    {
                        var layers = rig.GetComponentsInChildren<SkinnedMeshRenderer>()
                            .Where(r => r.name.StartsWith("Visual - " + kind)).ToArray();
                        if (layers.Length < 2 || layers.Any(r => r.sharedMesh.vertexCount == 0 ||
                            r.sharedMesh.boneWeights.Any(w => Mathf.Abs(w.weight0+w.weight1+w.weight2+w.weight3-1) > .001f)))
                            throw new InvalidOperationException("Missing or unweighted clothing on " + kind);
                        Snap("front",1.19f,new Vector3(.28f,.08f,2.49f));
                        Snap("side",1.13f,new Vector3(-2.33f,.19f,1.04f));
                        Snap("rear",1.13f,new Vector3(.43f,.15f,-2.49f));
                        Snap("detail",1.035f,new Vector3(.14f,.06f,1.93f));
                        Snap("pack",1.07f,new Vector3(1.56f,.13f,1.93f));
                    }
                    else if (more)
                    {
                        var mounted = rig.GetComponentsInChildren<MeshFilter>()
                            .Where(m => m.name.StartsWith("Visual - " + kind + " ")).ToArray();
                        int bone = Array.IndexOf(kinds, kind) >= 20 ? 0 : 1;
                        if (mounted.Length < 2 || mounted.Any(m => m.transform.parent != rig.AppearanceBone(bone)
                            || !m.sharedMesh || m.sharedMesh.vertexCount == 0))
                            throw new InvalidOperationException("Accessory mount failed for " + kind);
                        Snap("front",1.42f,new Vector3(.44f,.09f,2.61f));
                        Snap("side",1.41f,new Vector3(-2.42f,.21f,.81f));
                        Snap("rear",1.32f,new Vector3(.49f,.18f,-2.87f));
                        Snap("detail",1.70f,new Vector3(.39f,.12f,1.80f));
                        Snap("pack",1.15f,new Vector3(.49f,.15f,-2.52f));
                    }
                    else if (accessories)
                    {
                        Snap("front",1.42f,new Vector3(.44f,.09f,2.61f));
                        Snap("side",1.41f,new Vector3(-2.42f,.21f,.81f));
                        Snap("rear",1.32f,new Vector3(.49f,.18f,-2.87f));
                        Snap("detail",1.70f,new Vector3(.39f,.12f,1.69f));
                        Snap("pack",1.15f,new Vector3(.49f,.15f, -2.52f));
                    }
                    else
                    {
                        Snap("front",1.394f,new Vector3(.33f,.12f,sampler ? 2.43f : 2.28f));
                        Snap("side",1.38f,new Vector3(-1.98f,.20f,1.30f));
                        Snap("rear",1.35f,new Vector3(.58f,.21f,-2.46f));
                        Snap("face",1.665f,new Vector3(.13f,.06f,sampler ? 1.47f : 1.36f));
                    }
                    Snap("full",1.02f,new Vector3(.74f,.12f,3.87f));
                    Debug.Log("PASS Wardrobe preview " + kind + " on " + rig.headRenderer.sharedMaterial.shader.name);
                    rig.gameObject.SetActive(false);
                    Object.Destroy(rig.gameObject);
                    rig = Object.Instantiate(prefab);
                }
                camera.targetTexture = target;
                RenderTexture.ReleaseTemporary(portrait);
                Object.Destroy(photo);
                Cleanup();
                yield break;
            }
            if (SessionState.GetBool(Key + "Hair", false))
            {
                var looks = Enum.GetValues(typeof(AvatarHair)).Cast<AvatarHair>().Where(h => h != AvatarHair.None)
                    .Select(h => new AvatarAppearance { hair = h }).ToArray();
                Debug.Log("Hair order " + string.Join(", ", looks.Select(l => l.hair)));
                void CheckHair(int i)
                {
                    var hair = rig.GetComponentsInChildren<Renderer>().Single(r => r.name == "Visual - hair " + looks[i].hair);
                    if (hair.sharedMaterial != rig.headRenderer.sharedMaterial)
                        throw new InvalidOperationException("Hair surface differs from head on " + looks[i].hair);
                }
                Sheet("hair", looks, true, CheckHair);
                rear = true;
                Sheet("hair-back", looks, true);
                rear = false;
                Sheet("hair-side", looks, true, i =>
                {
                    var aim = feet + Vector3.up * 1.62f;
                    camera.transform.position = aim + new Vector3(1.60f, .12f, .29f);
                    camera.transform.LookAt(aim);
                });
                Sheet("hair-mix", looks.Select(l => new AvatarAppearance { skin = AvatarSkin.Fox,
                    hair = l.hair, eyewear = AvatarEyewear.Round }).ToArray(), true);
                Sheet("hair-wide", looks, true, i =>
                {
                    var aim = feet + Vector3.up * 1.58f;
                    camera.transform.position = aim + new Vector3(-1.52f, .24f, -1.98f);
                    camera.transform.LookAt(aim);
                });
                var wardrobe = rig.GetComponent<CandyAvatarWardrobe>();
                var recolor = typeof(CandyAvatarWardrobe).GetMethod("ApplyColors",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                var foxColor = Resources.Load<WardrobeSkinAsset>("WardrobeSkins/Fox").bodyMaterials[0].GetColor("_BaseColor");
                var block = new MaterialPropertyBlock();
                foreach (var look in looks.Append(new AvatarAppearance { accessories = AvatarAccessory.Mohawk }))
                {
                    Show(new AvatarAppearance { skin = AvatarSkin.Fox, hair = look.hair, accessories = look.accessories }, true);
                    string label = look.hair == AvatarHair.None ? "Attachment - Mohawk" : "Visual - hair " + look.hair;
                    var part = rig.GetComponentsInChildren<Renderer>().Single(r => r.name == label);
                    var ties = rig.GetComponentsInChildren<Renderer>().SingleOrDefault(r => r.name == "Visual - hair ties");
                    if ((look.hair == AvatarHair.TwinTails || look.hair == AvatarHair.Braids) && !ties)
                        throw new InvalidOperationException("Missing ties for " + label);
                    foreach (var team in new Color?[] { null, Color.red, Color.cyan, null })
                    {
                        recolor.Invoke(wardrobe, new object[] { rig, team });
                        part.GetPropertyBlock(block);
                        if (block.GetColor("_BaseColor") != (team ?? foxColor) || rig.CosmeticAccent != foxColor ||
                            part.sharedMaterial.shader.name != "DeadlyJenga/Avatar/FruitGlaze")
                            throw new InvalidOperationException("Hair finish or team color mismatch on " + label);
                        if (!ties) continue;
                        ties.GetPropertyBlock(block);
                        if (ties.sharedMaterial != part.sharedMaterial || block.GetColor("_BaseColor") != new Color(.70f, .20f, .28f))
                            throw new InvalidOperationException("Hair ties changed on " + label);
                    }
                }
                Debug.Log("PASS Fox hair and mohawk through red, cyan and restore");
                Debug.Log($"PASS Wardrobe hair sheets for {looks.Length} styles");
                Cleanup();
                yield break;
            }
            var skins = (AvatarSkin[])Enum.GetValues(typeof(AvatarSkin));
            foreach (var id in skins)
            {
                var skin = Resources.Load<WardrobeSkinAsset>("WardrobeSkins/" + (id == AvatarSkin.EmberDragon ? AvatarSkin.Dragon : id));
                if (!skin) { Debug.Log($"Fit asset {id} procedural"); continue; }
                var labels = string.Join(",", skin.parts.Select(p => p.anchor + ":" + p.label));
                var mat = skin.bodyMaterials.FirstOrDefault();
                Debug.Log($"Fit asset {id} {skin.headScale} body={skin.bodyMesh?.name} head={skin.headMesh?.name} visible={skin.bodyVisible}/{skin.headVisible} mat={mat?.name}/{mat?.shader.name} {labels}");
            }
            Sheet("skins", skins.Select(s => new AvatarAppearance { skin = s }).ToArray(), false);
            var samples = new[] { AvatarSkin.Default, AvatarSkin.Penguin, AvatarSkin.Axolotl, AvatarSkin.Dragon,
                AvatarSkin.Snowman, AvatarSkin.Rabbit, AvatarSkin.Fox, AvatarSkin.Gorilla };
            Sheet("mix", samples.SelectMany(s => new[] {
                new AvatarAppearance { skin = s, hair = AvatarHair.Bob, eyewear = AvatarEyewear.Round },
                new AvatarAppearance { skin = s, accessories = AvatarAccessory.Crown, eyewear = AvatarEyewear.Star },
                new AvatarAppearance { skin = s, hair = AvatarHair.Spikes, eyewear = AvatarEyewear.Aviator },
                new AvatarAppearance { skin = s, accessories = AvatarAccessory.TopHat, eyewear = AvatarEyewear.Heart }
            }).ToArray(), true);
            Sheet("items", Enumerable.Range(1,15).Select(i => new AvatarAppearance { hair = (AvatarHair)i })
                .Concat(Enumerable.Range(1,15).Select(i => new AvatarAppearance { eyewear = (AvatarEyewear)i }))
                .Concat(Enumerable.Range(0,32).Select(i => new AvatarAppearance { accessories = (AvatarAccessory)(1u << i) }))
                .ToArray(), true);
            Sheet("small-hats", skins.Where(s => s is AvatarSkin.Fox or AvatarSkin.Koala or AvatarSkin.Cat or
                AvatarSkin.Leopard or AvatarSkin.Raccoon or AvatarSkin.Axolotl or AvatarSkin.Monkey or AvatarSkin.Elephant)
                .SelectMany(s => new[] { AvatarAccessory.Crown, AvatarAccessory.TopHat, AvatarAccessory.PartyHat }
                    .Select(id => new AvatarAppearance { skin = s, accessories = id })).ToArray(), true);
            Sheet("fitted", skins.Select(s => new AvatarAppearance { skin = s, hair = AvatarHair.SidePart,
                eyewear = AvatarEyewear.Round, accessories = AvatarAccessory.AngelWings,
                hairShade = AvatarHairShade.Dark }).ToArray(), true);
            var back = new[] { AvatarAccessory.Cape, AvatarAccessory.AngelWings,
                AvatarAccessory.DragonWings, AvatarAccessory.ButterflyWings };
            rear = true;
            Sheet("back", new[] { AvatarSkin.Default, AvatarSkin.Penguin, AvatarSkin.Snowman, AvatarSkin.Axolotl }
                .SelectMany(s => back.Select(id => new AvatarAppearance { skin = s, accessories = id })).ToArray(), false);
            rear = false;
            Show(new AvatarAppearance { skin = AvatarSkin.Ghost, hair = AvatarHair.Spikes, eyewear = AvatarEyewear.Heart });
            var resolved = rig.GetComponent<CandyAvatarAttachments>();
            if (resolved.Appearance.hair != 0 || resolved.Appearance.eyewear != 0)
                throw new InvalidOperationException("Head pieces on torso-anchored ghost");
            Show(new AvatarAppearance { skin = AvatarSkin.Axolotl, accessories = AvatarAccessory.Cape });
            if (resolved.Appearance.accessories != 0) throw new InvalidOperationException("Cape intersects tail");
            var ward = rig.GetComponent<CandyAvatarWardrobe>();
            var mounts = rig.GetComponent<CandyAvatarAttachments>();
            var refresh = typeof(CandyAvatarWardrobe).GetMethod("ApplyColors",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            void CheckPigment(string label, Color expected)
            {
                var part = rig.GetComponentsInChildren<Renderer>().Single(r => r.name == label);
                var block = new MaterialPropertyBlock();
                part.GetPropertyBlock(block);
                if (block.GetColor("_BaseColor") != expected)
                    throw new InvalidOperationException($"Wrong {label} pigment on {mounts.Appearance.skin}, expected {expected}");
            }
            var fox = Resources.Load<WardrobeSkinAsset>("WardrobeSkins/Fox").bodyMaterials[0].GetColor("_BaseColor");
            var colors = new Color?[] { null, new Color(.94f,.082f,.19f), new Color(.04f,.66f,.83f), null };
            Sheet("fox-colors", Enumerable.Range(0, 8).Select(i => new AvatarAppearance { skin = AvatarSkin.Fox,
                hair = i < 4 ? AvatarHair.Bob : AvatarHair.None,
                accessories = i < 4 ? AvatarAccessory.None : AvatarAccessory.Mohawk | AvatarAccessory.AngelWings
            }).ToArray(), true, i =>
            {
                var team = colors[i % 4];
                refresh.Invoke(ward, new object[] { rig, team });
                CheckPigment(i < 4 ? "Visual - hair Bob" : "Attachment - Mohawk", team ?? fox);
                if (i >= 4) CheckPigment("Attachment - AngelWings", team ?? fox);
                if (rig.CosmeticAccent != fox) throw new InvalidOperationException("Equipment lost Fox color");
            });
            Debug.Log("PASS Wardrobe Fox body, hair, mohawk and wing pigment through two team colors and restore");
            int checkedSkins = 0, glazed = 0;
            foreach (var id in skins)
            {
                var skin = Resources.Load<WardrobeSkinAsset>("WardrobeSkins/" + (id == AvatarSkin.EmberDragon ? AvatarSkin.Dragon : id));
                if (!skin) continue;
                var desired = new AvatarAppearance { skin = id, hair = AvatarHair.Bob, eyewear = AvatarEyewear.Round,
                    accessories = AvatarAccessory.Cape, clothing = AvatarClothing.PufferVest };
                Show(desired, true);
                var effective = mounts.Appearance;
                if (effective.clothing != 0 || effective.skin != id || !float.IsFinite(rig.CosmeticAccent.r))
                    throw new InvalidOperationException("Bad fitted appearance " + id);
                if (effective.eyewear != 0 && !rig.GetComponentsInChildren<Renderer>().Any(r => r.name == "Visual - eyewear Round"))
                    throw new InvalidOperationException("Missing frames " + id);
                if (effective.hair != 0 && !rig.GetComponentsInChildren<Renderer>().Any(r => r.name == "Visual - hair Bob"))
                    throw new InvalidOperationException("Missing hair " + id);
                var signature = rig.CosmeticAccent;
                Color expected = id == AvatarSkin.EmberDragon ? (Color)new Color32(255,161,22,255)
                    : skin.bodyMaterials[0].GetColor("_BaseColor");
                if (signature != expected)
                    throw new InvalidOperationException("Signature differs from native body " + id);
                if (effective.hair != 0) CheckPigment("Visual - hair Bob", signature);
                var surface = rig.bodyRenderer.sharedMaterial;
                if (surface.shader.name.EndsWith("/FruitGlaze")) glazed++;
                if (surface != skin.bodyMaterials[0] && surface.name != skin.bodyMaterials[0].name + " glaze")
                    throw new InvalidOperationException("Stale material after skin swap " + id + " " + surface.name);
                if (id == AvatarSkin.Penguin)
                    Debug.Log($"Wardrobe surface {surface.name} shader {surface.shader.name}, queue {surface.renderQueue}");
                var team = new Color(.83f,.12f,.36f);
                refresh.Invoke(ward, new object[] { rig, team });
                if (effective.hair != 0) CheckPigment("Visual - hair Bob", team);
                var tint = new MaterialPropertyBlock();
                rig.bodyRenderer.GetPropertyBlock(tint, 0);
                if (signature != rig.CosmeticAccent || tint.GetColor("_BaseColor") != team)
                    throw new InvalidOperationException("Palette channels crossed " + id);
                refresh.Invoke(ward, new object[] { rig, null });
                rig.bodyRenderer.GetPropertyBlock(tint, 0);
                if (effective.hair != 0) CheckPigment("Visual - hair Bob", signature);
                if (id == AvatarSkin.EmberDragon ? tint.GetColor("_BaseColor") != expected : !tint.isEmpty) throw new InvalidOperationException("Team tint persisted " + id);
                checkedSkins++;
            }
            if (checkedSkins != 58 || glazed == 0) throw new InvalidOperationException($"Skins {checkedSkins} glaze {glazed}");
            Debug.Log($"PASS Wardrobe fitted geometry and fallback team accents on {checkedSkins} approved skins, {glazed} glazed bodies");
            var sequence = ReviewTrio(rig, camera, frame);
            while (sequence.MoveNext()) yield return sequence.Current;
            Cleanup();
            void Cleanup()
            {
                RenderTexture.active = old;
                camera.targetTexture = null;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(pixels);
                Object.Destroy(camera.gameObject);
                Object.Destroy(rig.gameObject);
            }
            Debug.Log($"PASS Wardrobe fit sheets for {skins.Length} skin IDs, 15 hair and 15 eyewear IDs, 32 accessory flags");
        }
    }
}
