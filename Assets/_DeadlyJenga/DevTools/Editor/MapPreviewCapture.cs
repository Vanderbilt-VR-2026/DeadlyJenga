using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeadlyJenga.Core;
using UnityEditor;
using UnityEngine;

namespace DeadlyJenga.DevTools.Editor
{
    // Overview pictures of every Play Approved map, taken in the real game (Game.unity in Play Mode,
    // the map's own lighting and sky, no player, bots or HUD) by MapLiveCapture.
    // Each picture keeps the aspect ratio of the map's current LobbyPreviews image and is rendered at
    // twice that size when the image is small. Pictures go to Logs/Captures/MapPreviews-<time>; nothing
    // in Assets is changed. Copy the ones you approve over Presentation/Resources/LobbyPreviews/<id>.png.
    //
    // Run on demand only:
    //   Tools > Deadly Jenga > Maps > Map Pictures > Play Approved Overviews (to Logs)
    //   -executeMethod DeadlyJenga.DevTools.Editor.MapPreviewCapture.CaptureApproved
    public static class MapPreviewCapture
    {
        // Size used when a map has no preview image yet (the usual 16:9 lobby picture).
        const int DefaultWidth = 1024, DefaultHeight = 576, SmallWidth = 1280;

        // Optional per-map framing: yaw (degrees around the map, 0 = from the south), elevation (degrees),
        // zoom (<1 closer, >1 farther) and how high the camera aims inside the map (0 = bottom, 1 = top).
        // The default (-40) is the south-east corner, the same side as the older lobby pictures.
        sealed class Framing { public float yaw = -40, elevation = 30, zoom = 1, aimHeight = .35f; }

        static readonly Dictionary<string, Framing> framings = new()
        {
            // Wide, flat map: lower and closer so the circuit fills the 3:1 picture.
            ["tidal-circuit"] = new Framing { yaw = -10, elevation = 26, zoom = .58f, aimHeight = .3f },
            // Low enough to show the sunset sea and cliffs behind the dig site.
            ["fossil-basin"] = new Framing { yaw = -15, elevation = 20, zoom = .85f, aimHeight = .3f },
            ["mode-sphinx-junction"] = new Framing { yaw = -40, elevation = 28, zoom = .72f, aimHeight = .3f },
            ["mode-twin-caldera"] = new Framing { yaw = -40, elevation = 30, zoom = .65f, aimHeight = .3f },
            ["mode-gingerbread-kingdom"] = new Framing { yaw = -40, elevation = 30, zoom = .62f, aimHeight = .3f },
        };

        // Maps re-shot after review (a full run of every map is close to the 10-minute job limit).
        static readonly string[] retakes = { "tidal-circuit", "fossil-basin", "mode-sphinx-junction", "mode-twin-caldera", "mode-gingerbread-kingdom" };

        public static void CaptureRetakes() => Capture(retakes.Where(PlayApprovedMaps.Contains).ToList());

        [MenuItem("Tools/Deadly Jenga/Maps/Map Pictures/Play Approved Overviews (to Logs)")]
        static void Menu() => CaptureApproved();

        public static void CaptureApproved() => Capture(PlayApprovedMaps.Ids.ToList());

        static void Capture(List<string> ids)
        {
            var sizes = new Dictionary<string, Vector2Int>();
            foreach (var id in ids) sizes[id] = SizeFor(id);
            string output = Path.GetFullPath(Path.Combine("Logs", "Captures", "MapPreviews-" + DateTime.Now.ToString("yyyyMMdd-HHmmss")));
            Directory.CreateDirectory(output);
            File.WriteAllLines(Path.Combine(output, "sizes.txt"), ids.Select(id => id + " " + sizes[id].x + "x" + sizes[id].y));
            Debug.Log("MAP PREVIEW OUTPUT " + output + " maps: " + string.Join(", ", ids));
            MapLiveCapture.BatchMapsSized(ids, output, new[] { "preview" }, sizes, 8);
        }

        // The current preview's source size; doubled when it is small.
        static Vector2Int SizeFor(string id)
        {
            int w = DefaultWidth, h = DefaultHeight;
            var texture = Resources.Load<Texture2D>("LobbyPreviews/" + id);
            if (texture && AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(texture)) is TextureImporter importer)
                importer.GetSourceTextureWidthAndHeight(out w, out h);
            if (w < SmallWidth) { w *= 2; h *= 2; }
            return new Vector2Int(w, h);
        }

        // Elevated three-quarter view; the camera backs off until the whole map box fits with a margin.
        internal static void Frame(Camera camera, string id, Bounds bounds, float aspect)
        {
            if (!framings.TryGetValue(id, out var f)) f = new Framing();
            camera.aspect = aspect;
            camera.fieldOfView = 34;
            var focus = bounds.center;
            focus.y = Mathf.Lerp(bounds.min.y, bounds.max.y, f.aimHeight);
            var direction = Quaternion.Euler(f.elevation, f.yaw, 0) * Vector3.back;
            var corners = new List<Vector3>();
            for (int i = 0; i < 8; i++)
                corners.Add(new Vector3((i & 1) == 0 ? bounds.min.x : bounds.max.x, (i & 2) == 0 ? bounds.min.y : bounds.max.y, (i & 4) == 0 ? bounds.min.z : bounds.max.z));
            bool Fits(float distance)
            {
                camera.transform.position = focus + direction * distance;
                camera.transform.LookAt(focus);
                foreach (var c in corners)
                {
                    var v = camera.WorldToViewportPoint(c);
                    if (v.z <= camera.nearClipPlane || v.x < .04f || v.x > .96f || v.y < .04f || v.y > .96f) return false;
                }
                return true;
            }
            float near = 1, far = Mathf.Max(50, bounds.extents.magnitude * 20);
            for (int step = 0; step < 40; step++) { float mid = (near + far) * .5f; if (Fits(mid)) far = mid; else near = mid; }
            float final = far * f.zoom;
            camera.transform.position = focus + direction * final;
            camera.transform.LookAt(focus);
        }
    }
}
