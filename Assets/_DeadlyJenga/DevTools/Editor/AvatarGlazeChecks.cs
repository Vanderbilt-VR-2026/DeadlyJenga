using System;
using System.Collections;
using System.IO;
using DeadlyJenga.CandyPlayers;
using DeadlyJenga.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    [InitializeOnLoad]
    public static class AvatarGlazeChecks
    {
        const string Key = "AvatarGlazeChecks.Pending";

        static AvatarGlazeChecks()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Key, false)) return;
                SessionState.SetBool(Key, false);
                new GameObject("Glaze checks").AddComponent<MayhemMarinaChecksDriver>().StartCoroutine(Run());
            };
        }

        public static void RunBatch()
        {
            if (!Application.isBatchMode) throw new InvalidOperationException("Batch only");
            EditorSceneManager.OpenScene(ProjectPath.Find("Lobby.unity"));
            SessionState.SetBool(Key, true);
            EditorApplication.EnterPlaymode();
        }

        static IEnumerator Run()
        {
            for (int i = 0; i < 30; i++) yield return null;
            try
            {
                Check();
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(2);
            }
        }

        static void Check()
        {
            var prefab = Resources.Load<CandyPlayerRig>("CandyPlayerVisual");
            var anchor = Services.Session?.ActiveCamera;
            if (!anchor) throw new InvalidOperationException("Missing lobby camera");
            var facing = Quaternion.Euler(0, 156, 0);
            var center = anchor.transform.position + Vector3.up * 9;
            var platform = GameObject.CreatePrimitive(PrimitiveType.Cube);
            platform.GetComponent<Collider>().enabled = false;
            platform.transform.SetPositionAndRotation(center - Vector3.up * .1f, facing);
            platform.transform.localScale = new Vector3(4, .2f, 2);
            platform.GetComponent<Renderer>().material.color = new Color(.24f, .39f, .44f);
            var camera = new GameObject("Glaze comparison").AddComponent<Camera>();
            camera.enabled = false;
            camera.transform.position = center + facing * new Vector3(0, 1.34f, 3.1f);
            camera.transform.LookAt(center + Vector3.up * .89f);
            camera.fieldOfView = 36;
            var target = new RenderTexture(1200, 800, 24);
            camera.targetTexture = target;
            var subjects = new CandyPlayerRig[3];
            for (int i = 0; i < subjects.Length; i++)
            {
                var rig = subjects[i] = Object.Instantiate(prefab);
                rig.SetColor(new[] { 0, 7, 5 }[i]);
                rig.SetAppearance(default);
                var feet = center + facing * Vector3.right * ((i - 1) * .88f);
                var frame = new CandyAvatarFrame
                {
                    scale = 1, feet = feet, head = feet + Vector3.up * 1.6f, headRotation = facing,
                    left = Hand(-1), right = Hand(1)
                };
                CandyHandPose Hand(int side) => new CandyHandPose
                {
                    position = feet + facing * new Vector3(.29f * side, .78f, .08f),
                    rotation = facing, skeleton = CandyHandSkeleton.Rest(side < 0, .35f), skeletonTracked = true
                };
                rig.ApplyFrame(frame, true, 0);
                RequireGlaze(rig);
                var palm = rig.LeftPalm.position;
                var head = rig.HeadAnchor.position;
                rig.SetAppearance(new AvatarAppearance { skin = AvatarSkin.Penguin });
                if (rig.bodyRenderer.sharedMaterial.shader.name == "DeadlyJenga/Avatar/FruitGlaze")
                    throw new InvalidOperationException("Full skin retained glaze");
                rig.SetAppearance(default);
                rig.ApplyFrame(frame, true, 0);
                RequireGlaze(rig);
                if (Vector3.Distance(palm, rig.LeftPalm.position) > .0001f ||
                    Vector3.Distance(head, rig.HeadAnchor.position) > .0001f)
                    throw new InvalidOperationException("Anchor drift after skin swap");
            }
            var wide = camera.transform.position;
            var rotation = camera.transform.rotation;
            Capture("AvatarGlaze-After.png");
            CloseView("AvatarGlaze-Detail.png");
            camera.transform.SetPositionAndRotation(wide, rotation);
            foreach (var rig in subjects)
            {
                rig.bodyRenderer.sharedMaterial = rig.headRenderer.sharedMaterial = rig.style.material;
                rig.SpineBone.localScale = rig.ChestBone.localScale = rig.BodyAnchor.localScale;
            }
            Capture("AvatarGlaze-Before.png");
            CloseView("AvatarGlaze-DetailBefore.png");
            Debug.Log("PASS Avatar glaze in Lobby, three palette colors, Penguin round trip and head/palm continuity");

            void CloseView(string name)
            {
                camera.transform.position = center + facing * new Vector3(.43f, 1.45f, 1.46f);
                camera.transform.LookAt(center + Vector3.up * 1.24f);
                Capture(name);
            }

            void Capture(string name)
            {
                camera.Render();
                var prior = RenderTexture.active;
                RenderTexture.active = target;
                var pixels = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
                pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                RenderTexture.active = prior;
                File.WriteAllBytes(ProjectPath.Report(name), pixels.EncodeToPNG());
                Object.Destroy(pixels);
            }
        }

        internal static void RequireGlaze(CandyPlayerRig rig)
        {
            var material = rig.bodyRenderer.sharedMaterial;
            if (!material || material != rig.headRenderer.sharedMaterial ||
                material.shader.name != "DeadlyJenga/Avatar/FruitGlaze" || ShaderUtil.ShaderHasError(material.shader))
                throw new InvalidOperationException("Glaze binding or shader compilation failed");
        }
    }
}
