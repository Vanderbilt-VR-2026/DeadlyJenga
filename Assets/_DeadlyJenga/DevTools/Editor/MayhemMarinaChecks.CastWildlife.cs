using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeadlyJenga.CandyArt.Marina;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    // Quest playtest Q26 (Marina cast), Q28 (land wildlife) and Q29 (sea creatures) in the actual Marina.
    // Batch entry: MayhemMarinaChecks.RunCastWildlife. Measured values are written to the report.
    public static partial class MayhemMarinaChecks
    {
        public static void RunCastWildlife()
        {
            SessionState.SetBool(Key + "CastWildlife", true);
            RunLayout(false);
        }

        static void Note(string line) { File.AppendAllText(Report, line + "\n"); Debug.Log(line); }

        static IEnumerator CheckCastWildlife(IslandLobby lobby)
        {
            var player = lobby.Player.transform;
            float playerHeight = Height(player.gameObject);
            Note($"PLAYER height={playerHeight:F2}");
            var animals = lobby.GetComponentsInChildren<DeadlyJenga.Wildlife.IslandAnimal>().ToArray();
            var start = animals.Select(a => a.DistanceTravelled).ToArray();
            var startPos = animals.Select(a => a.transform.position).ToArray();

            // Cast: every resident must actually animate, be heard and stand at player scale.
            var residents = lobby.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("Marina resident ")).ToArray();
            Check(residents.Length == 7, $"Seven Marina residents ({residents.Length})");
            var poses = new Dictionary<Transform, Vector3[]>();
            foreach (var r in residents)
            {
                var bones = r.GetComponentsInChildren<SkinnedMeshRenderer>(true).SelectMany(s => s.bones).Where(b => b).Distinct().ToArray();
                poses[r] = bones.Select(b => r.InverseTransformPoint(b.position)).ToArray();
                var anim = r.GetComponentInChildren<Animation>(true);
                var clips = anim ? string.Join(",", anim.Cast<AnimationState>().Select(s => $"{s.name}:{s.length:F1}s")) : "none";
                var source = r.GetComponent<AudioSource>();
                Note($"RESIDENT {r.name} height={Height(r.gameObject):F2} renderers={r.GetComponentsInChildren<Renderer>(true).Length} " +
                     $"bones={bones.Length} culling={(anim ? anim.cullingType.ToString() : "-")} clips={clips} " +
                     $"audio={(source ? $"min{source.minDistance} max{source.maxDistance} {source.rolloffMode}" : "none")}");
            }

            // Sea life: where the creatures swim relative to the lobby, and whether their recordings load.
            var sea = lobby.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Marina sea life");
            foreach (var name in new[] { "Skipper_call", "Skipper_breach", "Pebble_reentry-splash", "Polaris_blow", "Polaris_fluke-slap", "Polaris_submerge" })
                Note($"SEA clip {name} loaded={(bool)Resources.Load<AudioClip>("CandyAudio/" + name)}");

            float seaWatch = Time.realtimeSinceStartup + 40, maxDolphin = 0, minDolphin = float.MaxValue;
            // Bone motion is sampled all the way through: the loops are whole seconds long, so two
            // snapshots 40 s apart land on the same frame and would hide any motion.
            var motion = residents.ToDictionary(r => r, r => 0f);
            var skeletons = residents.ToDictionary(r => r, r => r.GetComponentsInChildren<SkinnedMeshRenderer>(true).SelectMany(s => s.bones).Where(b => b).Distinct().ToArray());
            while (Time.realtimeSinceStartup < seaWatch)
            {
                foreach (var r in residents)
                {
                    var bones = skeletons[r];
                    var before = poses[r];
                    for (int i = 0; i < Mathf.Min(bones.Length, before.Length); i++)
                        motion[r] = Mathf.Max(motion[r], (r.InverseTransformPoint(bones[i].position) - before[i]).magnitude);
                }
                if (sea)
                    foreach (Transform t in sea)
                        if (t.name == "Dolphin" && t.gameObject.activeInHierarchy)
                        {
                            float d = Vector2.Distance(new Vector2(t.position.x, t.position.z), new Vector2(player.position.x, player.position.z));
                            maxDolphin = Mathf.Max(maxDolphin, d); minDolphin = Mathf.Min(minDolphin, d);
                        }
                yield return Wait(.25f);
            }
            Note($"SEA dolphins seen {minDolphin:F0}-{maxDolphin:F0} m from the player");
            var cue = DeadlyJenga.CandyAudio.CandyWildlifeAudio.BeachCue(DeadlyJenga.CandyAudio.CandyWildlifeAudio.BeachCall.DolphinBreach);
            Check(maxDolphin > 0 && maxDolphin < 170 && cue.maxDistance > maxDolphin + 60,
                $"Dolphins surface within sight ({maxDolphin:F0} m) and their calls carry to {cue.maxDistance} m");

            foreach (var r in residents)
            {
                float moved = motion[r];
                var anim = r.GetComponentInChildren<Animation>(true);
                string playing = anim ? string.Join(",", anim.Cast<AnimationState>().Where(s => anim.IsPlaying(s.name)).Select(s => s.name)) : "";
                Note($"RESIDENT {r.name} bone motion over 40s={moved:F3} m playing={playing}");
                // The Drifter lounges with a slow sway, so a smaller reach still means it is moving.
                Check(anim && anim.cullingType == AnimationCullingType.AlwaysAnimate && moved > (r.name.EndsWith("Drifter") ? .015f : .05f), $"{r.name} actually animates ({moved:F3} m)");
                if (r.name.EndsWith("Cashier") || r.name.EndsWith("Worker")) { var c = r.GetComponent<CapsuleCollider>(); Check(c && c.height < .8f, $"{r.name} is gift-shop size ({(c ? c.height : 0):F2} m capsule)"); }
            }
            var band = residents.First(r => r.name.EndsWith("Trumpet")).GetComponent<AudioSource>();
            Check(band && band.minDistance >= 6 && band.maxDistance >= 30, "Mariachi set carries across the plaza");

            for (int i = 0; i < animals.Length; i++)
            {
                var a = animals[i];
                Note($"WILD {a.Species} travelled={a.DistanceTravelled - start[i]:F1} m net={Vector3.Distance(startPos[i], animals[i].transform.position):F1} " +
                     $"at={lobby.transform.InverseTransformPoint(animals[i].transform.position)}");
                if (a.Species != "tortoise") Check(a.DistanceTravelled - start[i] > 5, $"{a.Species} keeps moving");
            }
            var spots = animals.Select(a => lobby.transform.InverseTransformPoint(a.transform.position)).ToArray();
            int west = spots.Count(p => p.x < -18);
            Check(west <= 4 && spots.Max(p => p.x) - spots.Min(p => p.x) > 20, $"Wildlife spreads along the beach ({west} on the west shore)");
        }

        static float Height(GameObject root)
        {
            var renderers = root.GetComponentsInChildren<Renderer>(false).Where(r => r.enabled && !(r is ParticleSystemRenderer)).ToArray();
            if (renderers.Length == 0) return 0;
            var b = renderers[0].bounds;
            foreach (var r in renderers) b.Encapsulate(r.bounds);
            return b.size.y;
        }
    }
}
