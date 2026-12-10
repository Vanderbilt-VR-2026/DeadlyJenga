using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.CandyArt.Marina
{
    public sealed partial class MayhemMarina
    {
        const string CoursePath = "MayhemMarina/TrainingCourse/";
        [Serializable] sealed class CourseLayout { public CourseBox[] boxes; public CourseBatch[] batches; }
        [Serializable] sealed class CourseBox { public string name; public float[] center, size; public float yaw; }
        [Serializable] sealed class CourseBatch { public string name, paint; public float[] color; }

        readonly List<Transform> trainingCrateVolumes = new List<Transform>(3);

        void BuildTrainingCourse()
        {
            var layout = JsonUtility.FromJson<CourseLayout>(Resources.Load<TextAsset>(CoursePath + "CourseLayout").text);
            var root = new GameObject("Jump Vault Climb").transform;
            root.SetParent(visual, false);
            var geometry = Resources.Load<TextAsset>(CoursePath + "CourseMesh");
            using var stream = new GZipStream(new MemoryStream(geometry.bytes), CompressionMode.Decompress);
            using var reader = new BinaryReader(stream);
            foreach (var batch in layout.batches)
            {
                var part = ReadStudioBatch(reader, batch.name);
                extraMeshes.Add(part);
                var material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = batch.name };
                extraMaterials.Add(material);
                material.SetFloat("_Smoothness", .74f);
                if (string.IsNullOrEmpty(batch.paint)) material.SetColor("_BaseColor", Tint(batch.color));
                else material.SetTexture("_BaseMap", Resources.Load<Texture2D>(CoursePath + batch.paint));
                var go = new GameObject(batch.name, typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(root, false);
                go.GetComponent<MeshFilter>().sharedMesh = part;
                go.GetComponent<MeshRenderer>().sharedMaterial = material;
            }
            // IslandLobby owns this climbable surface. The trim and lettering need no collision.
            foreach (var box in layout.boxes)
            {
                bool trainingCrate = box.name.StartsWith("Tutorial ", StringComparison.Ordinal);
                if (controls == null || !trainingCrate)
                    mesh.SolidBox(Position(box.center), Position(box.size), Quaternion.Euler(0, box.yaw, 0));
                if (!trainingCrate) continue;
                var target = new GameObject(box.name).transform;
                target.SetParent(root, false);
                target.localPosition = Position(box.center);
                target.localRotation = Quaternion.Euler(0, box.yaw, 0);
                target.localScale = Position(box.size);
                target.gameObject.layer = Layers.Surface;
                trainingCrateVolumes.Add(target);
                if (box.name == "Tutorial Red - Jump")
                {
                    var start = new GameObject("Marina course entrance").transform;
                    start.SetParent(root, false);
                    start.localPosition = target.localPosition + Vector3.right * 2.4f - Vector3.up * (target.localScale.y * .5f);
                }
            }
        }
    }
}
