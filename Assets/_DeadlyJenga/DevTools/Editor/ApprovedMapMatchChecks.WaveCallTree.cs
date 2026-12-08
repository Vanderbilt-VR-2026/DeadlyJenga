using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor.Profiling;
using UnityEditorInternal;
using UnityEngine.Profiling;

namespace DeadlyJenga.DevTools.Editor
{
    public static partial class ApprovedMapMatchChecks
    {
        const string WaveCallTree = "wave-call-tree";
        public static void RunEgyptianWaveCallTree() => Start("mode-sphinx-junction::" + WaveCallTree);
        public static void RunPileupWaveCallTree() => Start("block-spires::" + WaveCallTree);

        sealed class WaveProfilerWindow : IDisposable
        {
            readonly string mapId;
            readonly bool driverEnabled = ProfilerDriver.enabled;
            readonly bool profileEditor = ProfilerDriver.profileEditor;
            readonly bool profilerEnabled = Profiler.enabled;
            readonly int first;

            public WaveProfilerWindow(string mapId)
            {
                this.mapId = mapId;
                ProfilerDriver.profileEditor = false;
                ProfilerDriver.enabled = true;
                Profiler.enabled = true;
                first = ProfilerDriver.lastFrameIndex + 1;
            }

            public void Report()
            {
                int last = ProfilerDriver.lastFrameIndex;
                int start = Math.Max(first, Math.Max(ProfilerDriver.firstFrameIndex, last - 31));
                var totals = new Dictionary<string, (double total, double self, int frames)>();
                int waveFrames = 0, expandedFrames = 0;
                for (int frame = start; frame <= last; frame++)
                {
                    using var view = ProfilerDriver.GetHierarchyFrameDataView(frame, 0,
                        HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName,
                        HierarchyFrameDataView.columnTotalTime, false);
                    if (view == null || !view.valid) continue;

                    var seen = new Dictionary<string, (double total, double self)>();
                    var todo = new Stack<(int id, string waveRoot, int depth)>();
                    var children = new List<int>();
                    todo.Push((view.GetRootItemID(), null, 0));
                    bool hasWave = false, expanded = false;
                    while (todo.Count > 0)
                    {
                        var (id, waveRoot, depth) = todo.Pop();
                        string name = view.GetItemName(id);
                        bool waveSection = name is "DJ.Tsunami.CollectTargets" or "DJ.Tsunami.ApplyForces";
                        if (waveSection)
                        {
                            hasWave = true;
                            waveRoot = name;
                            depth = 0;
                        }
                        if (waveRoot != null)
                        {
                            string key = depth == 0 ? waveRoot : $"{waveRoot} / {depth} / {name}";
                            seen.TryGetValue(key, out var sum);
                            seen[key] = (sum.total + view.GetItemColumnDataAsDouble(id, HierarchyFrameDataView.columnTotalTime),
                                sum.self + view.GetItemColumnDataAsDouble(id, HierarchyFrameDataView.columnSelfTime));
                            expanded |= depth > 0;
                        }
                        if (waveRoot != null && depth >= 5) continue;
                        children.Clear();
                        view.GetItemChildren(id, children);
                        foreach (int child in children) todo.Push((child, waveRoot, depth + 1));
                    }
                    if (!hasWave) continue;
                    waveFrames++;
                    if (expanded) expandedFrames++;
                    foreach (var (key, value) in seen)
                    {
                        totals.TryGetValue(key, out var sum);
                        totals[key] = (sum.total + value.total, sum.self + value.self, sum.frames + 1);
                    }
                }
                Note($"WAVE TREE {mapId} editor overlap buffer={start}–{last} waveFrames={waveFrames} expandedFrames={expandedFrames} " +
                     "inclusive/self means over wave frames; nested timings and observer overhead are diagnostic");
                if (waveFrames == 0) Note("WAVE TREE unavailable: no wave roots in retained main-thread frames");
                else if (expandedFrames == 0) Note("WAVE TREE unavailable: wave roots exposed no child samples");
                foreach (var (key, value) in totals.OrderByDescending(item => item.Value.self).Take(36))
                    Note($"WAVE TREE {key} total={value.total / waveFrames:F3}ms self={value.self / waveFrames:F3}ms frames={value.frames}");
            }

            public void Dispose()
            {
                Profiler.enabled = profilerEnabled;
                ProfilerDriver.enabled = driverEnabled;
                ProfilerDriver.profileEditor = profileEditor;
            }
        }
    }
}
