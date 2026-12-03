using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using DeadlyJenga.Core;
using UnityEditor;
using UnityEngine;

namespace DeadlyJenga.DevTools.Editor
{
    public static partial class NpcMapReachabilityAudit
    {
        const string ExhaustiveKey = "NpcMapReachabilityAudit.Exhaustive";
        static string ExhaustivePlan => NpcFixtureEvidence.Output(Evidence, "NpcExhaustivePlan.csv");
        static string ExhaustiveResults => NpcFixtureEvidence.Output(Evidence, "NpcExhaustiveResults.csv");
        static ExhaustiveSelection exhaustiveSelection;
        static Transform exhaustiveLayout;
        static string exhaustiveGraph, exhaustiveProfile;
        static int exhaustiveTotal;

        [Serializable]
        sealed class ExhaustiveSelection
        {
            public string sourceCommit, requiredGraph;
            public int offset, count;
            public bool tikiPier, entirePier, tikiSkybridge, fossilCamp, shipBow;
            public bool FullWindow => entirePier || tikiSkybridge || fossilCamp || shipBow;
        }

        sealed class PinnedHitOrder : IComparer<RaycastHit>
        {
            public static readonly PinnedHitOrder Instance = new PinnedHitOrder();
            public int Compare(RaycastHit left, RaycastHit right)
            {
                int height = right.point.y.CompareTo(left.point.y);
                return height != 0 ? height : string.CompareOrdinal(PathOf(left.collider.transform), PathOf(right.collider.transform));
            }
        }

        public static void RunExhaustiveActorBatch()
        {
            RequireBatchEditor();
            string mapId = ExhaustiveOption("-npcExhaustiveMap");
            if (!CatalogIds().Contains(mapId))
                throw new ArgumentException("-npcExhaustiveMap must name a live catalog map.");
            Begin(new[] { mapId }, true, ReadExhaustiveSelection(false));
        }

        public static void RunExhaustiveTikiPierBatch()
        {
            RequireBatchEditor();
            Begin(new[] { "mode-tiki-resort" }, true, ReadExhaustiveSelection(true));
        }

        public static void RunEntireTikiPierBatch()
        {
            RequireBatchEditor();
            var selection = new ExhaustiveSelection { sourceCommit = ReadCheckoutSha(), tikiPier = true, entirePier = true };
            Begin(new[] { "mode-tiki-resort" }, true, selection);
        }

        public static void RunTikiLookoutCrossingsBatch()
        {
            RequireBatchEditor();
            var selection = new ExhaustiveSelection { sourceCommit = ReadCheckoutSha(), tikiSkybridge = true };
            Begin(new[] { "mode-tiki-resort" }, true, selection);
        }

        public static void RunShipBowSpawnCrossingsBatch()
        {
            RequireBatchEditor();
            Begin(new[] { "deck-ship" }, true, new ExhaustiveSelection { sourceCommit = ReadCheckoutSha(), shipBow = true });
        }

        public static void RunMovingShipBowSpawnCrossingsBatch()
        {
            RequireBatchEditor();
            var selection = new ExhaustiveSelection { sourceCommit = ReadCheckoutSha(), shipBow = true };
            Begin(new[] { "deck-ship" }, true, selection, movingActors: true);
        }

        public static void RunFossilCampCrossingsBatch()
        {
            RequireBatchEditor();
            var selection = new ExhaustiveSelection { sourceCommit = ReadCheckoutSha(), fossilCamp = true };
            Begin(new[] { "fossil-basin" }, true, selection);
        }

        static ExhaustiveSelection ReadExhaustiveSelection(bool tikiPier)
        {
            string actual = ReadCheckoutSha();
            string required = ExhaustiveOption("-npcExhaustiveSource");
            if (!tikiPier && string.IsNullOrEmpty(required))
                throw new ArgumentException("Provide -npcExhaustiveSource with the exact checkout commit.");
            if (!string.IsNullOrEmpty(required) && !string.Equals(required, actual, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Requested source {required} does not match checkout {actual}.");
            int offset = ReadOption("-npcExhaustiveOffset", 0);
            int count = ReadOption("-npcExhaustiveCount", 4);
            string expectedGraph = ExhaustiveOption("-npcExhaustiveGraph");
            if (offset < 0 || count < 1 || count > 4)
                throw new ArgumentException("Use a nonnegative -npcExhaustiveOffset and -npcExhaustiveCount between one and four.");
            if (offset > 0 && string.IsNullOrEmpty(expectedGraph))
                throw new ArgumentException("Resuming requires -npcExhaustiveGraph from the pinned audit plan.");
            return new ExhaustiveSelection { sourceCommit = actual, requiredGraph = expectedGraph,
                offset = offset, count = count, tikiPier = tikiPier };
        }

        static string ExhaustiveOption(string name)
        {
            var args = Environment.GetCommandLineArgs();
            int position = Array.IndexOf(args, name);
            if (position < 0) return "";
            if (position + 1 >= args.Length || args[position + 1].StartsWith("-", StringComparison.Ordinal))
                throw new ArgumentException($"{name} requires a value.");
            return args[position + 1];
        }

        static string ReadCheckoutSha()
        {
            var start = new ProcessStartInfo
            {
                FileName = "git",
                Arguments = "rev-parse HEAD",
                WorkingDirectory = Path.GetDirectoryName(Application.dataPath),
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            using var git = Process.Start(start);
            if (git == null || !git.WaitForExit(5000) || git.ExitCode != 0)
                throw new InvalidOperationException("Unable to verify the checked-out Git source for this exhaustive case window.");
            string sha = git.StandardOutput.ReadToEnd().Trim();
            if (sha.Length != 40 || !sha.All(Uri.IsHexDigit))
                throw new InvalidOperationException("Unable to read an exact Git source commit.");
            return sha.ToLowerInvariant();
        }

        static void StartExhaustiveOutput(ExhaustiveSelection selection)
        {
            SessionState.SetString(ExhaustiveKey, selection == null ? "" : JsonUtility.ToJson(selection));
            if (selection == null) return;
            File.WriteAllText(ExhaustivePlan, "ordinal,sourceCommit,graphSha256,geometryProfile,caseKey,selected,spawn,kind,destinationNode,directedSamplePath,originX,originY,originZ,targetX,targetY,targetZ,originSupport,targetSupport\n");
            File.WriteAllText(ExhaustiveResults, "sourceCommit,graphSha256,geometryProfile,caseKey,status,reason\n");
        }

        static void RestoreExhaustiveSelection()
        {
            string saved = SessionState.GetString(ExhaustiveKey, "");
            exhaustiveSelection = string.IsNullOrEmpty(saved) ? null : JsonUtility.FromJson<ExhaustiveSelection>(saved);
            exhaustiveLayout = null;
            if (exhaustiveSelection?.tikiPier == true)
            {
                exhaustiveLayout = (world as Component)?.transform.Find("Collision");
                if (!exhaustiveLayout) throw new InvalidOperationException("Unable to freeze the authored Tiki pier geometry scope.");
            }
        }

        static bool InExhaustiveScope(Support node)
        {
            if (exhaustiveSelection?.fossilCamp == true)
                return node.collider.name.Contains("Open excavation camp deck ", StringComparison.Ordinal);
            if (exhaustiveSelection?.tikiSkybridge == true)
                return node.collider.name.EndsWith("lookout floor", StringComparison.Ordinal) ||
                    node.collider.name.EndsWith("Skybridge", StringComparison.Ordinal);
            if (exhaustiveSelection?.tikiPier != true) return true;
            Vector3 local = exhaustiveLayout.InverseTransformPoint(node.feet);
            return Mathf.Abs(local.x) <= 1.8f && local.z <= -12 && local.z >= -34.8f && Mathf.Abs(local.y) <= .1f;
        }

        static void PlanExhaustiveTrials(string spawn, RaycastHit floor, int anchor,
            Dictionary<int, int> parents, Dictionary<int, int> hops)
        {
            foreach (int target in hops.Keys.OrderBy(node => node))
            {
                var path = new List<int>();
                for (int node = target; node >= 0; node = parents[node]) path.Add(node);
                path.Reverse();
                float distance = Vector3.Distance(floor.point, Supports[anchor].feet);
                for (int i = 1; i < path.Count; i++)
                    distance += Vector3.Distance(Supports[path[i - 1]].feet, Supports[path[i]].feet);
                Trials.Add(new ActorTrial
                {
                    originKind = spawn, originSupport = floor.collider, origin = floor.point, destination = target,
                    originPose = movingActorCases ? new SupportPose(floor.collider, floor.point) : default,
                    hops = hops[target], stratum = "exhaustive-region", seed = Seed + Trials.Count,
                    seconds = Mathf.Max(9, 5 + distance * 1.7f / Mathf.Max(.5f, avatar.EffectiveWalkSpeed)),
                    sampledPath = string.Join(">", path), exhaustiveKey = $"{selected.id}/{spawn}/stand-{target}"
                });
            }
            foreach (int start in hops.Keys.OrderBy(node => node))
            {
                var from = Supports[start];
                foreach (int target in from.walkTo.Where(node => hops.ContainsKey(node)).OrderBy(node => node))
                    Trials.Add(new ActorTrial
                    {
                        originKind = spawn, origin = from.feet, originSupport = from.collider, destination = target,
                        originPose = from.pose,
                        hops = 1, stratum = "exhaustive-edge", seed = Seed + Trials.Count, seconds = 9,
                        sampledPath = $"{start}>{target}", checkDirectedEdge = true,
                        exhaustiveKey = $"{selected.id}/{spawn}/edge-{start}-to-{target}"
                    });
            }
        }

        static void PrepareExhaustiveWindow()
        {
            string scope = exhaustiveSelection.shipBow ? "ship-registered-spawn-component" : exhaustiveSelection.fossilCamp ? "fossil-excavation-camp" : exhaustiveSelection.tikiPier ? "tiki-pier" : exhaustiveSelection.tikiSkybridge ? "tiki-lookouts-and-skybridge" : "map-bounds";
            if (movingActorCases) scope += "-support-local";
            if (exhaustiveSelection.tikiPier)
                Append("EXHAUSTIVE EVIDENCE TikiRuntimeChecks independently capsule-casts the continuous pier; authored deck and landing colliders supply the explicit slice and initial supported anchor.");
            exhaustiveProfile = Digest(FormattableString.Invariant($"scope={scope}|seed={Seed}|grid={countX}x{countZ}|cell={cellX:F6}/{cellZ:F6}|radius={radius:F6}|height={height:F6}|skin={skin:F6}|step={step:F6}|slope={slope:F6}|mask={mask}|linkSampling=resumable|anchorProbeLimit={MaximumImmediateProbeSamples}|arrival={ArrivalRadius:F6}|vertical={VerticalTolerance:F6}"));
            var graph = new StringBuilder();
            graph.Append($"{selected.id}|{avatar.gameObject.scene.name}|{MatchChoices.ModeId}|{exhaustiveProfile}").Append('\n');
            for (int i = 0; i < Supports.Count; i++)
            {
                var node = Supports[i];
                if (!InExhaustiveScope(node)) continue;
                graph.Append(FormattableString.Invariant($"{i}|{node.feet.x:F4}|{node.feet.y:F4}|{node.feet.z:F4}|{PathOf(node.collider.transform)}|{string.Join(",", node.walkTo.Where(next => InExhaustiveScope(Supports[next])).OrderBy(next => next))}")).Append('\n');
            }
            foreach (var trial in Trials)
                graph.Append(FormattableString.Invariant($"{trial.exhaustiveKey}|{trial.sampledPath}|{trial.origin.x:F4}|{trial.origin.y:F4}|{trial.origin.z:F4}|{PathOf(trial.originSupport.transform)}")).Append('\n');
            exhaustiveGraph = Digest(graph.ToString());
            int stands = Trials.Count(trial => !trial.checkDirectedEdge);
            int scopedSupports = Supports.Count(node => InExhaustiveScope(node));
            Append($"EXHAUSTIVE PIN source={exhaustiveSelection.sourceCommit} graph={exhaustiveGraph} geometryProfile={exhaustiveProfile} scope={scope} scopedSampledSupports={scopedSupports} spawnToStandCases={stands} directedEdgeCases={Trials.Count - stands} total={Trials.Count} offset={exhaustiveSelection.offset} count={exhaustiveSelection.count}. Inspect the geometry columns and links for unresolved or unsampled surfaces.");
            if (!string.IsNullOrEmpty(exhaustiveSelection.requiredGraph) &&
                !string.Equals(exhaustiveSelection.requiredGraph, exhaustiveGraph, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Live graph digest changed. The requested case offsets belong to a different snapshot.");
            if (Trials.Count == 0)
            {
                SessionState.SetBool(Failed, true);
                Append("EXHAUSTIVE UNRESOLVED no independently anchored cases available for this scope.");
                return;
            }
            if (exhaustiveSelection.FullWindow)
            {
                if (exhaustiveSelection.shipBow)
                {
                    // Keep the independently surveyed bow decks and directed transitions in the denominator.
                    bool hasDeck(string name) => Trials.Any(trial => !trial.checkDirectedEdge &&
                        Supports[trial.destination].collider.name == name);
                    if (stands < 5 || Trials.Count - stands < 10 || !hasDeck("Bow deck 1") || !hasDeck("Bow deck 3"))
                    {
                        Append("EXHAUSTIVE UNRESOLVED registered ship spawn lost previously sampled bow coverage.");
                        SessionState.SetBool(Failed, true);
                    }
                }
                else if (exhaustiveSelection.fossilCamp)
                {
                    // Preserve all four sampled decks and the six independently walked connections.
                    bool allFourDecks = Enumerable.Range(0, 4).All(number => Trials.Any(trial => !trial.checkDirectedEdge &&
                        Supports[trial.destination].collider.name.EndsWith($"Open excavation camp deck {number}", StringComparison.Ordinal)));
                    if (!allFourDecks || stands < 14 || Trials.Count - stands < 36 || stands != scopedSupports)
                    {
                        Append("EXHAUSTIVE UNRESOLVED the camp graph lost historical coverage or contains disconnected standing samples.");
                        SessionState.SetBool(Failed, true);
                    }
                }
                else if (stands < 20 || Trials.Count - stands < (exhaustiveSelection.tikiSkybridge ? 42 : 56))
                    throw new InvalidOperationException("The live Tiki plan lost previously sampled coverage.");
                exhaustiveSelection.count = Trials.Count;
            }
            if (exhaustiveSelection.offset >= Trials.Count)
                throw new ArgumentException("Requested exhaustive case offset is outside the pinned plan.");
            InterleaveExhaustiveCases();
            exhaustiveTotal = Trials.Count;
            int from = exhaustiveSelection.offset;
            int end = Math.Min(Trials.Count, from + exhaustiveSelection.count);
            using (var writer = File.AppendText(ExhaustivePlan))
                for (int i = 0; i < Trials.Count; i++)
                {
                    var trial = Trials[i];
                    var target = Supports[trial.destination];
                    writer.WriteLine(FormattableString.Invariant($"{i},{ExhaustivePrefix},{Quote(trial.exhaustiveKey)},{i >= from && i < end},{trial.originKind},{trial.stratum},{trial.destination},{trial.sampledPath},{trial.origin.x:F6},{trial.origin.y:F6},{trial.origin.z:F6},{target.feet.x:F6},{target.feet.y:F6},{target.feet.z:F6},{Quote(PathOf(trial.originSupport.transform))},{Quote(PathOf(target.collider.transform))}"));
                }
            var window = Trials.Skip(from).Take(exhaustiveSelection.count).ToArray();
            Trials.Clear();
            Trials.AddRange(window);
            Append($"EXHAUSTIVE WINDOW first={from} selected={Trials.Count} remainingOutsideWindow={Math.Max(0, exhaustiveTotal - Trials.Count)}.");
        }

        static void InterleaveExhaustiveCases()
        {
            var regions = new Queue<ActorTrial>(Trials.Where(trial => !trial.checkDirectedEdge));
            var edges = new Queue<ActorTrial>(Trials.Where(trial => trial.checkDirectedEdge));
            Trials.Clear();
            while (regions.Count > 0 || edges.Count > 0)
            {
                if (regions.Count > 0) Trials.Add(regions.Dequeue());
                if (edges.Count > 0) Trials.Add(edges.Dequeue());
            }
        }

        static string ExhaustivePrefix => $"{exhaustiveSelection.sourceCommit},{exhaustiveGraph},{exhaustiveProfile}";

        static string Digest(string value)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(value))).Replace("-", "").ToLowerInvariant();
        }

        static void RecordExhaustiveResult(ActorTrial trial, string status, string reason)
        {
            File.AppendAllText(ExhaustiveResults, $"{ExhaustivePrefix},{Quote(trial.exhaustiveKey)},{status},{Quote(reason)}\n");
            if (trialIndex >= Trials.Count)
                Append($"EXHAUSTIVE RESUME nextOffset={exhaustiveSelection.offset + trialIndex} total={exhaustiveTotal} graph={exhaustiveGraph} unresolvedInWindow={unresolvedTrials}. Merge windows by the source, graph, geometry profile and case key.");
        }

        static bool InDirectedCorridor(Vector3 from, Vector3 to, Vector3 position, float witnessJumpRise)
        {
            Vector3 horizontal = Vector3.ProjectOnPlane(to - from, Vector3.up);
            float along = Mathf.Clamp01(Vector3.Dot(position - from, horizontal) / Mathf.Max(horizontal.sqrMagnitude, .001f));
            Vector3 offset = position - Vector3.Lerp(from, to, along);
            float tolerance = Mathf.Max(step * 3, .3f);
            return Vector3.ProjectOnPlane(offset, Vector3.up).magnitude <= Mathf.Max(radius * 2.5f, .35f) &&
                offset.y >= -tolerance && offset.y <= tolerance + witnessJumpRise;
        }
    }
}
