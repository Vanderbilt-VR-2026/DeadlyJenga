using System;
using System.Collections;
using System.IO;
using System.Linq;
using DeadlyJenga.CandyArt.Marina;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEditor;
using UnityEngine;

namespace DeadlyJenga.DevTools.Editor
{
    // Quest playtest Q60: the main (cinema) terminal is as tall as the JOIN/HOST cabinets, centred
    // between them, its buttons still reachable, and its blocker matches the frame.
    // Batch entry: MayhemMarinaChecks.RunTerminalSize.
    public static partial class MayhemMarinaChecks
    {
        public static void RunTerminalSize()
        {
            SessionState.SetBool(Key + "TerminalSize", true);
            RunLayout(false);
        }

        static IEnumerator CheckTerminalSize(IslandLobby lobby)
        {
            File.WriteAllText(TerminalReport, "Q60 main terminal size, centring, reach and blocker in the actual Mayhem Marina lobby.\n");
            var marina = lobby.GetComponent<MayhemMarina>();
            TerminalCheck(marina && marina.Built, "Mayhem Marina art is built");
            var root = marina.transform;
            Physics.SyncTransforms();

            // Height: the cinema frame against the cabinets (floor to hood top).
            float cabinet = MayhemMarina.CabinetTop - MayhemMarina.CinemaFloor;
            float frame = MayhemMarina.CinemaFrameSize.y;
            float bottom = MayhemMarina.CinemaCenter.y - frame * .5f, top = MayhemMarina.CinemaCenter.y + frame * .5f;
            TerminalNote($"Cinema frame {MayhemMarina.CinemaFrameSize} y {bottom:F3}..{top:F3}; cabinets y {MayhemMarina.CinemaFloor:F3}..{MayhemMarina.CabinetTop:F3}\n");
            TerminalCheck(Mathf.Abs(frame - cabinet) <= cabinet * .05f, $"Cinema frame height {frame:F2} m matches the cabinets' {cabinet:F2} m within 5%");
            TerminalCheck(Mathf.Abs(bottom - MayhemMarina.CinemaFloor) < .05f && Mathf.Abs(top - MayhemMarina.CabinetTop) < .05f,
                "Cinema frame spans the same heights as the cabinets");

            // The baked brass/timber trim follows the frame: nothing in the terminal batch rises above the cabinets.
            var finish = lobby.GetComponentsInChildren<Transform>(true).Single(t => t.name == "Terminal cabinet finishes");
            float trimTop = finish.GetComponentsInChildren<MeshRenderer>().Max(r => r.bounds.max.y);
            float trimTopLocal = root.InverseTransformPoint(new Vector3(0, trimTop, 0)).y;
            TerminalNote($"Terminal finish batch top y {trimTopLocal:F3}\n");
            TerminalCheck(trimTopLocal <= MayhemMarina.CabinetTop + cabinet * .05f, $"Cinema trim no longer rises above the cabinets (top {trimTopLocal:F2} m)");

            // The live UI shrank with the frame and fits inside it.
            var canvas = lobby.GetComponentsInChildren<RectTransform>(true).Single(r => r.name == "Marina · live cinema terminal");
            var corners = new Vector3[4];
            canvas.GetWorldCorners(corners);
            var low = root.InverseTransformPoint(corners[0]);
            var high = root.InverseTransformPoint(corners[2]);
            TerminalNote($"Cinema UI local x {low.x:F3}..{high.x:F3} y {low.y:F3}..{high.y:F3} z {low.z:F3}\n");
            TerminalCheck(high.y - low.y <= frame && high.y - low.y >= frame * .8f && low.y >= bottom && high.y <= top,
                $"Cinema UI ({high.y - low.y:F2} m tall) shrank with the frame and stays inside it");

            // Centred between the JOIN and HOST cabinet screens, with equal gaps.
            var join = lobby.GetComponentsInChildren<RectTransform>(true).Single(r => r.name == "Lavender Join display");
            var host = lobby.GetComponentsInChildren<RectTransform>(true).Single(r => r.name == "Mint Host display");
            float joinX = root.InverseTransformPoint(join.position).x, hostX = root.InverseTransformPoint(host.position).x;
            float middle = (low.x + high.x) * .5f;
            TerminalCheck(Mathf.Abs(middle - (joinX + hostX) * .5f) < .02f, $"Cinema is centred between the cabinets (centre x {middle:F3})");
            float halfFrame = MayhemMarina.CinemaFrameSize.x * .5f, cabinetHalf = 1.09f;
            float leftGap = (-halfFrame) - (joinX + cabinetHalf), rightGap = (hostX - cabinetHalf) - halfFrame;
            TerminalCheck(leftGap > .3f && Mathf.Abs(leftGap - rightGap) < .02f, $"Equal walkable gaps beside the cinema ({leftGap:F2} / {rightGap:F2} m)");
            TerminalCheck(Mathf.Abs(join.lossyScale.x - .0095f * root.lossyScale.x) < .0001f && Mathf.Abs(host.lossyScale.x - .0095f * root.lossyScale.x) < .0001f,
                "Cabinet faces keep their own size");

            // The blocker matches the frame and sits behind the screen so pointer rays reach it.
            var blocker = lobby.GetComponentsInChildren<BoxCollider>(true).Where(b => !b.isTrigger && b.name.StartsWith("Island blocker", StringComparison.Ordinal))
                .OrderBy(b => (b.bounds.center - root.TransformPoint(MayhemMarina.CinemaCenter)).sqrMagnitude).FirstOrDefault();
            TerminalCheck(blocker, "Cinema blocker exists");
            // Blockers are world copies of the marina's pose, so center and size are in marina space.
            var blockMin = blocker.center - blocker.size * .5f;
            var blockMax = blocker.center + blocker.size * .5f;
            TerminalNote($"Cinema blocker local {blockMin} .. {blockMax}\n");
            TerminalCheck(Mathf.Abs((blockMax.x - blockMin.x) - MayhemMarina.CinemaFrameSize.x) <= MayhemMarina.CinemaFrameSize.x * .05f &&
                Mathf.Abs((blockMax.y - blockMin.y) - frame) <= frame * .05f &&
                Mathf.Abs(blockMin.y - bottom) < .05f && Mathf.Abs(blockMin.x + blockMax.x) < .02f,
                "Cinema blocker matches the frame's visual bounds");
            TerminalCheck(blockMin.z > low.z, $"Cinema blocker front ({blockMin.z:F3}) is behind the screen UI ({low.z:F3})");

            // Every main button is reachable by the game's own pointer pick from where players stand.
            var screen = lobby.GetComponent<MarinaScreen>();
            var pick = typeof(MarinaScreen).GetMethod("PickTarget", AnyMember);
            string[] ids = { "marina-modes", "marina-maps", "marina-play", "marina-settings", "marina-style" };
            Vector3[] eyes = { new(0, MayhemMarina.CinemaFloor + 1.6f, 6.5f), new(-2, MayhemMarina.CinemaFloor + 1.6f, 6.5f),
                new(2, MayhemMarina.CinemaFloor + 1.6f, 6.5f), new(-2.4f, MayhemMarina.CinemaFloor + 1.2f, 9.6f) };
            int tried = 0, reached = 0;
            foreach (var id in ids)
            {
                var face = lobby.GetComponentsInChildren<RectTransform>(true).Single(r => r.name == id);
                if (!face.gameObject.activeInHierarchy) continue;
                float tall = face.rect.height * face.lossyScale.y;
                TerminalCheck(tall >= .2f, $"{id} is {tall:F2} m tall (big enough to aim at)");
                foreach (var eye in eyes)
                {
                    var origin = root.TransformPoint(eye);
                    var target = face.TransformPoint(face.rect.center);
                    var ray = new Ray(origin, (target - origin).normalized);
                    // Same rule as MarinaScreen: solid surfaces cut the ray short.
                    float range = 11;
                    if (Physics.Raycast(ray, out var wall, range, 1 << Layers.Surface, QueryTriggerInteraction.Ignore))
                        range = Mathf.Min(range, wall.distance + .05f);
                    var hit = pick.Invoke(screen, new object[] { ray, range });
                    tried++;
                    if ((string)hit?.GetType().GetField("id").GetValue(hit) == id) reached++;
                    else TerminalNote($"MISS {id} from {eye} (range {range:F2})\n");
                }
            }
            TerminalCheck(tried >= eyes.Length * 2 && reached == tried, $"Main terminal buttons reached by the pointer from every standing spot ({reached}/{tried})");

            // The MAP + MODE page that opens on the cinema shrank with it.
            var setup = lobby.GetComponentsInChildren<RectTransform>(true).Single(r => r.name == "MAP + MODE");
            setup.GetWorldCorners(corners);
            float pageTall = root.InverseTransformPoint(corners[2]).y - root.InverseTransformPoint(corners[0]).y;
            TerminalCheck(pageTall <= frame && root.InverseTransformPoint(setup.position).z < blockMin.z,
                $"MAP + MODE page ({pageTall:F2} m tall) fits the smaller cinema in front of its blocker");

            captureOrigin = lobby.transform.position;
            lobby.Player.Place(lobby.transform.TransformPoint(new Vector3(-3.8f, 1.87f, 5.4f)), Quaternion.identity);
            lobby.SurvivorBots?.Clear();
            yield return Wait(2);
            // Same poses as RunArcade's Marina-Candy-Arcade captures, for before/after comparison.
            TerminalCapture(new Vector3(0, 3.51f, 3.40f), new Vector3(0, 3.95f, 10.7f), 52, "Q60-Terminal-After-Arcade.png");
            TerminalCapture(new Vector3(0, 3.76f, 6.12f), new Vector3(0, 3.94f, 10.97f), 43, "Q60-Terminal-After-Screen.png");
            TerminalCapture(new Vector3(0, MayhemMarina.CinemaFloor + 1.6f, 6.5f), new Vector3(0, MayhemMarina.CinemaCenter.y, 10.97f), 60, "Q60-Terminal-After-Standing.png");
            TerminalNote("COMPLETE terminal checks passed\n");
        }

        // This check keeps its own report beside the shared MayhemMarina.txt.
        static string TerminalReport => ProjectPath.Report("LobbyTerminalSize.txt");
        static void TerminalNote(string line) { File.AppendAllText(TerminalReport, line); File.AppendAllText(Report, line); }
        static void TerminalCheck(bool value, string message)
        {
            if (!value) File.AppendAllText(TerminalReport, "FAIL " + message + "\n");
            Check(value, message);
            File.AppendAllText(TerminalReport, "PASS " + message + "\n");
        }

        static void TerminalCapture(Vector3 eye, Vector3 target, float fieldOfView, string filename)
        {
            Capture(eye, target, fieldOfView, filename);
            TerminalNote("CAPTURE FILE " + Path.GetFullPath(ProjectPath.Report(filename)) + "\n");
        }
    }
}
