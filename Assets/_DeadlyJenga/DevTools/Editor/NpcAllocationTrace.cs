using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Linq;
using UnityEditor;
using Unity.Profiling;
using UnityEditor.Profiling;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.Profiling;

namespace DeadlyJenga.DevTools.Editor
{
    internal sealed class NpcAllocationTrace : IDeathFrameTrace
    {
        const string CandyStartupKey = "NpcCandyStartup";
        const string CandyWarmupMarker = "DJ.Death.CandyPieces.Warmup";
        const string CandyUpdateMarker = "DeadlyJenga.Presentation.dll!DeadlyJenga.CastlePrototype::EliminationEffects.Update() [Invoke]";
        static int nextCandyFrame, firstCandyFrame;

        public static void RunCandyStartupCombatParityBatch()
        {
            NpcFixtureEvidence.Begin(CandyStartupKey, "NpcCandyStartup");
            SessionState.SetBool(CandyStartupKey + ".previous", ProfilerDriver.enabled);
            SessionState.SetBool(CandyStartupKey + ".active", true);
            try { BotModeBehaviorChecks.RunSolidCombatDeathBatch(); }
            catch
            {
                FinishCandyStartup();
                throw;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void StartCandyStartupCapture()
        {
            if (!SessionState.GetBool(CandyStartupKey + ".active", false)) return;
            ProfilerDriver.enabled = true;
            firstCandyFrame = -1;
            nextCandyFrame = Math.Max(0, ProfilerDriver.lastFrameIndex + 1);
            EditorApplication.update += ObserveCandyStartup;
            EditorApplication.playModeStateChanged += CandyStartupPlayModeChanged;
        }

        static void ObserveCandyStartup()
        {
            if (!EditorApplication.isPlaying) return;
            int last = ProfilerDriver.lastFrameIndex;
            while (firstCandyFrame < 0 && nextCandyFrame <= last)
            {
                using var raw = ProfilerDriver.GetRawFrameDataView(nextCandyFrame, 0);
                if (raw != null && raw.valid && CandyMarkerTime(raw, CandyUpdateMarker) > 0)
                    firstCandyFrame = nextCandyFrame;
                nextCandyFrame++;
            }

            if (firstCandyFrame < 0 || last < firstCandyFrame + 4) return;
            using var writer = new StreamWriter(NpcFixtureEvidence.Output(CandyStartupKey, "CandyStartupFrames.csv"));
            writer.WriteLine("profile_frame,relative_to_first_piece_update,main_ms,elimination_update_ms,candy_warmup_ms");
            for (int frame = Math.Max(ProfilerDriver.firstFrameIndex, firstCandyFrame - 4); frame <= firstCandyFrame + 4; frame++)
            {
                using var raw = ProfilerDriver.GetRawFrameDataView(frame, 0);
                if (raw == null || !raw.valid) continue;
                writer.WriteLine(FormattableString.Invariant($"{frame},{frame - firstCandyFrame},{raw.frameTimeMs:F3},{CandyMarkerTime(raw, CandyUpdateMarker):F3},{CandyMarkerTime(raw, CandyWarmupMarker):F3}"));
            }
            FinishCandyStartup();
        }

        static double CandyMarkerTime(RawFrameDataView raw, string name)
        {
            int marker = raw.GetMarkerId(name);
            if (marker < 0) return 0;
            double time = 0;
            for (int sample = 0; sample < raw.sampleCount; sample++)
                if (raw.GetSampleMarkerId(sample) == marker)
                    time += raw.GetSampleTimeMs(sample);
            return time;
        }

        static void CandyStartupPlayModeChanged(PlayModeStateChange change)
        {
            if (change != PlayModeStateChange.ExitingPlayMode) return;
            File.WriteAllText(NpcFixtureEvidence.Output(CandyStartupKey, "CandyStartupUnresolved.txt"),
                "No complete first candy-update frame window was recorded.");
            FinishCandyStartup();
        }

        static void FinishCandyStartup()
        {
            EditorApplication.update -= ObserveCandyStartup;
            EditorApplication.playModeStateChanged -= CandyStartupPlayModeChanged;
            ProfilerDriver.enabled = SessionState.GetBool(CandyStartupKey + ".previous", false);
            SessionState.SetBool(CandyStartupKey + ".active", false);
            NpcFixtureEvidence.Announce(CandyStartupKey, "end");
        }

        public static void AnalyzePlayerDeathCapturesBatch() => AnalyzePlayerDeaths(false);
        public static void ComparePlayerDeathCapturesBatch() => AnalyzePlayerDeaths(true);
        public static void AnalyzeCandyComparisonBatch() => AnalyzePlayerDeaths(true, true);
        public static void AnalyzeDeathWarmComparisonBatch() => AnalyzePlayerDeaths(true, true, true);
        public static void AnalyzeWorldLabelControlBatch() => AnalyzePlayerDeaths(true, true, true, true);
        public static void AnalyzePaletteResidualBatch() => AnalyzePlayerDeaths(true, true, true, true, "NpcPaletteResidual");

        static void AnalyzePlayerDeaths(bool compare, bool candy = false, bool warm = false, bool worldLabel = false,
            string profileName = null)
        {
            const string evidenceKey="NpcPlayerDeathCpu.Analysis";
            int code=1;
            bool wasRecording=ProfilerDriver.enabled;
            try
            {
                string suite = profileName ?? (worldLabel ? "NpcWorldLabelCpu" : warm ? "NpcDeathWarmCpu" :
                    candy ? "NpcCandyNativeCpu" : "NpcPlayerDeathCpu");
                string inputVariable = worldLabel ? "DJ_NPC_DEATH_WORLD_LABEL_PROFILE_DIR" :
                    warm ? "DJ_NPC_DEATH_WARM_PROFILE_DIR" :
                    candy ? "DJ_NPC_CANDY_PROFILE_DIR" : "DJ_NPC_DEATH_PROFILE_DIR";
                string defaultInput = worldLabel ? "DeadlyJenga-NpcDeathWorldLabelControlProfile" :
                    warm ? "DeadlyJenga-NpcDeathWarmProfile" :
                    candy ? "DeadlyJenga-NpcCandyProfile" : "DeadlyJenga-NpcDeathProfile";
                NpcFixtureEvidence.Begin(evidenceKey, suite);
                var source = Environment.GetEnvironmentVariable(inputVariable);
                if (profileName != null)
                    source = Path.Combine(Path.GetTempPath(), "DeadlyJenga-" + profileName);
                else if (string.IsNullOrEmpty(source))
                    source = Path.Combine(Path.GetTempPath(), defaultInput);
                ProfilerDriver.enabled=false;
                foreach(string label in new[]{"sand-control","sand-death","solid-death"})
                {
                    AnalyzeCapture(Path.Combine(source,label+".raw"),label,NpcFixtureEvidence.Output(evidenceKey,label),candy,worldLabel);
                    if(compare) AnalyzeCapture(Path.Combine(source,"candidate",label+".raw"),label,
                        NpcFixtureEvidence.Output(evidenceKey,"candidate-"+label),candy,worldLabel);
                }
                if (warm)
                {
                    WriteWarmFrames(source, NpcFixtureEvidence.Output(evidenceKey, "reference-warm.csv"));
                    WriteWarmFrames(Path.Combine(source, "candidate"),
                        NpcFixtureEvidence.Output(evidenceKey, "candidate-warm.csv"));
                }
                code=0;
            }
            catch(Exception error){Debug.LogException(error);}
            finally
            {
                ProfilerDriver.enabled=wasRecording;
                NpcFixtureEvidence.Announce(evidenceKey,"end code="+code);
                if(string.IsNullOrEmpty(SessionState.GetString("DJWarm.id","")))EditorApplication.Exit(code);
                else
                {
                    Directory.CreateDirectory("Logs/Warm");
                    File.WriteAllText("Logs/Warm/exit.txt",code.ToString(CultureInfo.InvariantCulture));
                }
            }
        }

        static void WriteWarmFrames(string source, string output)
        {
            string[] markers =
            {
                "DJ.Death.CandyPieces.Warmup", "DJ.Death.MatchRules.Warmup", "DJ.Death.Visuals.Warmup",
                "DJ.Death.BodyBurst.Warmup", "DJ.Death.WorldGlyphs.Warmup", "DJ.Death.CandyPalette.Warmup",
                "Font.CacheFontForText"
            };
            using var csv = new StreamWriter(output);
            csv.WriteLine("capture,profile_frame,main_frame_ms," + string.Join(",", markers));
            foreach (string capture in new[] { "startup", "sand-control" })
            {
                var path = Path.Combine(source, capture + ".raw");
                if (capture == "startup" && !File.Exists(path)) continue;
                if (!File.Exists(path) || !ProfilerDriver.LoadProfile(path, false))
                    throw new IOException("Could not load warmup capture " + path);
                for (int frame = Math.Max(0, ProfilerDriver.firstFrameIndex); frame <= ProfilerDriver.lastFrameIndex; frame++)
                {
                    using var raw = ProfilerDriver.GetRawFrameDataView(frame, 0);
                    if (raw == null || !raw.valid) continue;
                    csv.Write(FormattableString.Invariant($"{capture},{frame},{raw.frameTimeMs:F3}"));
                    foreach (string marker in markers)
                        csv.Write(FormattableString.Invariant($",{CandyMarkerTime(raw, marker):F3}"));
                    csv.WriteLine();
                }
            }
        }

        static void AnalyzeCapture(string path,string label,string output,bool candy,bool worldLabel)
        {
            if(!File.Exists(path) || !ProfilerDriver.LoadProfile(path,false))throw new IOException("Could not load "+path);
            var frames=new List<(int frame,double ms,double sound,double load,int loads,double open,double read)>();
            var fontPeaks = new List<(int frame, double time)>();
            int reference=-1;
            for(int frame=Math.Max(0,ProfilerDriver.firstFrameIndex);frame<=ProfilerDriver.lastFrameIndex;frame++)
            {
                using var raw=ProfilerDriver.GetRawFrameDataView(frame,0);
                if(raw==null || !raw.valid)continue;
                int marker=raw.GetMarkerId("DJ.Death.AllocationReference."+label);
                int sound=raw.GetMarkerId("DJ.Feedback.MatchSound"),load=raw.GetMarkerId("SoundManager.LoadFMODSound");
                int open=raw.GetMarkerId("File.Open"),read=raw.GetMarkerId("File.Read");
                double soundMs=0,loadMs=0,openMs=0,readMs=0;
                int loads=0;
                for(int sample=0;sample<raw.sampleCount;sample++)
                {
                    int id=raw.GetSampleMarkerId(sample);
                    if(id<0)continue;
                    if(id==marker)reference=frame;
                    else if(id==sound)soundMs+=raw.GetSampleTimeMs(sample);
                    else if(id==load){loadMs+=raw.GetSampleTimeMs(sample);loads++;}
                    else if(id==open)openMs+=raw.GetSampleTimeMs(sample);
                    else if(id==read)readMs+=raw.GetSampleTimeMs(sample);
                }
                frames.Add((frame,raw.frameTimeMs,soundMs,loadMs,loads,openMs,readMs));
                if (worldLabel && label == "sand-control")
                {
                    double glyphTime = CandyMarkerTime(raw, "Font.CacheFontForText");
                    if (glyphTime > .5) fontPeaks.Add((frame, glyphTime));
                }
            }
            if(reference<0)throw new InvalidDataException("Reference missing from "+path);
            using(var csv=new StreamWriter(output+"-frames.csv"))
            {
                csv.WriteLine("profile_frame,relative_to_reference,main_frame_ms,match_sound_ms,fmod_load_ms,fmod_load_calls,file_open_ms,file_read_ms");
                foreach(var frame in frames)
                    csv.WriteLine(FormattableString.Invariant($"{frame.frame},{frame.frame-reference},{frame.ms:F3},{frame.sound:F3},{frame.load:F3},{frame.loads},{frame.open:F3},{frame.read:F3}"));
            }
            using var writer=new StreamWriter(output+"-threads.txt");
            var selected=new SortedSet<int>(frames.OrderByDescending(f=>f.ms).Take(3).Select(f=>f.frame));
            var selectedFontPeaks = new HashSet<int>(fontPeaks.OrderByDescending(item => item.time)
                .Take(3).Select(item => item.frame));
            selected.UnionWith(selectedFontPeaks);
            for(int frame=reference-1;frame<=reference+1;frame++)if(frames.Exists(f=>f.frame==frame))selected.Add(frame);
            var children=new List<int>();
            foreach(int frame in selected)
            {
                for(int thread=0;;thread++)
                {
                    using var raw=ProfilerDriver.GetRawFrameDataView(frame,thread);
                    if(raw==null || !raw.valid)break;
                    using var tree=ProfilerDriver.GetHierarchyFrameDataView(frame,thread,
                        HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName,HierarchyFrameDataView.columnTotalTime,false);
                    if(tree==null || !tree.valid)continue;
                    writer.WriteLine($"frame={frame} relative={frame-reference} thread={raw.threadName} frameMs={tree.frameTimeMs:F3}");
                    double cutoff = candy && thread == 0 &&
                        (Math.Abs(frame - reference) <= 1 || selectedFontPeaks.Contains(frame)) ? .15 : 2;
                    WriteCpuNodes(tree,writer,children,cutoff);
                }
            }
        }

        readonly string referenceName;
        readonly ProfilerMarker reference;
        readonly string label;
        readonly bool profileCpu;

        public NpcAllocationTrace(string referenceName, string label, bool profileCpu = false)
        {
            this.referenceName=referenceName;
            this.label=label;
            this.profileCpu=profileCpu;
            reference=new ProfilerMarker(referenceName);
        }
        bool recording,wasEnabled,wasDriver,wasStacks;
        int firstFrame,lastFrame,firstUnityFrame,referenceUnityFrame;

        public void Start()
        {
            if(recording)return;
            wasEnabled=Profiler.enabled;
            wasDriver=ProfilerDriver.enabled;
            wasStacks=Profiler.enableAllocationCallstacks;
            firstUnityFrame=Time.frameCount;
            firstFrame=ProfilerDriver.lastFrameIndex;
            ProfilerDriver.enabled=true;
            Profiler.enabled=true;
            Profiler.enableAllocationCallstacks=!profileCpu;
            recording=true;
        }

        public void MarkReference()
        {
            if(!recording)return;
            referenceUnityFrame=Time.frameCount;
            reference.Begin();
            reference.End();
        }

        int lastPeakScan = -1, peakReference = -1;

        public System.Collections.IEnumerator MarkPeakWindow()
        {
            // The fixture ticks in the editor. Put the reference inside the actual player loop.
            yield return null;
            MarkReference();
        }

        public bool HasPeakWindow(int frameCount)
        {
            int newest = ProfilerDriver.lastFrameIndex;
            if (peakReference < 0 && newest != lastPeakScan)
            {
                int oldest = Mathf.Max(ProfilerDriver.firstFrameIndex, 0, newest - 64);
                if (newest > lastPeakScan) oldest = Mathf.Max(oldest, lastPeakScan + 1);
                for (int f = newest; f >= oldest; f--)
                {
                    using var raw = ProfilerDriver.GetRawFrameDataView(f, 0);
                    if (raw == null || !raw.valid) continue;
                    int marker = raw.GetMarkerId(referenceName);
                    if (marker < 0) continue;
                    for (int i = 0; i < raw.sampleCount; i++)
                    {
                        if (raw.GetSampleMarkerId(i) != marker) continue;
                        peakReference = f;
                        break;
                    }
                    if (peakReference >= 0) break;
                }
                lastPeakScan = newest;
            }
            return peakReference >= 0 && newest >= peakReference + frameCount - 1;
        }

        public void WritePeak(string path, int frameCount)
        {
            Stop();
            firstFrame = peakReference;
            lastFrame = peakReference + frameCount - 1;
            int anchor=-1;
            double peak=-1;
            for(int f=Mathf.Max(firstFrame,ProfilerDriver.firstFrameIndex,0);f<=lastFrame;f++)
            {
                using var tree=ProfilerDriver.GetHierarchyFrameDataView(f,0,HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName,HierarchyFrameDataView.columnGcMemory,false);
                if(tree==null || !tree.valid)throw new InvalidOperationException($"Missing native main-thread frame {f} in {label}.");
                double bytes=tree.GetItemColumnDataAsDouble(tree.GetRootItemID(),HierarchyFrameDataView.columnGcMemory);
                if(bytes<=peak)continue;
                peak=bytes;
                anchor=f;
            }
            WriteFrames(path,anchor,$"{label}: largest main-thread allocation ({peak:F0} bytes) in profiler frames {firstFrame} through {lastFrame}");
            using var window = new StreamWriter(Path.ChangeExtension(path, ".frames.txt"));
            var locations = new Dictionary<ulong, string>();
            var stack = new List<ulong>();
            for (int frame = firstFrame; frame <= lastFrame; frame++)
            {
                using var raw = ProfilerDriver.GetRawFrameDataView(frame, 0);
                if (raw == null || !raw.valid) throw new InvalidOperationException($"Missing allocation samples for frame {frame}.");
                window.WriteLine($"Main-thread allocation sites for profiler frame {frame}, relative to peak {frame-anchor}:");
                WriteAllocationSites(raw, window, stack, locations);
            }
        }

        public void Stop()
        {
            if(!recording)return;
            lastFrame=ProfilerDriver.lastFrameIndex;
            Profiler.enableAllocationCallstacks=wasStacks;
            Profiler.enabled=wasEnabled;
            ProfilerDriver.enabled=wasDriver;
            recording=false;
        }

        public void Write(string path,int unityFrame)
        {
            Stop();
            int anchor=-1;
            for(int f=lastFrame;f>=Mathf.Max(ProfilerDriver.firstFrameIndex,0) && anchor<0;f--)
            {
                using var raw=ProfilerDriver.GetRawFrameDataView(f,0);
                if(raw==null || !raw.valid)continue;
                int marker=raw.GetMarkerId(referenceName);
                if(marker<0)continue;
                for(int i=0;i<raw.sampleCount;i++)
                    if(raw.GetSampleMarkerId(i)==marker){anchor=f;break;}
            }
            WriteFrames(path,anchor,$"{label} Unity frame={unityFrame}");
        }

        void WriteFrames(string path,int anchor,string description)
        {
            using var writer=new StreamWriter(path);
            writer.WriteLine($"{description} profiler reference={anchor}, start={firstFrame}, savedEnd={lastFrame}, available={ProfilerDriver.firstFrameIndex}..{ProfilerDriver.lastFrameIndex}. Thread paths show inclusive allocated bytes. Nested rows overlap.");
            if(anchor<0)throw new InvalidOperationException($"Profiler did not capture {label} reference.");
            var children=new List<int>();
            var stack=new List<ulong>();
            int begin = profileCpu ? anchor - (referenceUnityFrame - firstUnityFrame) - 1 : anchor - 2;
            int end = profileCpu ? lastFrame : Mathf.Min(lastFrame,anchor+3);
            for(int f=Mathf.Max(ProfilerDriver.firstFrameIndex,begin,0);f<=end;f++)
            {
                for(int thread=0;;thread++)
                {
                    using var raw=ProfilerDriver.GetRawFrameDataView(f,thread);
                    if(raw==null || !raw.valid)break;
                    using var tree=ProfilerDriver.GetHierarchyFrameDataView(f,thread,HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName,HierarchyFrameDataView.columnGcMemory,false);
                    if(tree==null || !tree.valid)continue;
                    bool cpuThread=profileCpu && (thread==0 || raw.threadName=="Render Thread");
                    if(!cpuThread && thread!=0 && tree.GetItemColumnDataAsDouble(tree.GetRootItemID(),HierarchyFrameDataView.columnGcMemory)<65536)continue;
                    writer.WriteLine($"Profiler frame={f} relative={f-anchor} thread={raw.threadName} wall={tree.frameTimeMs:F3}ms");
                    WriteAllocationNodes(tree,writer,children,stack);
                    if (!profileCpu && thread == 0 && f == anchor)
                        WriteAllocationSites(raw, writer, stack, new Dictionary<ulong, string>());
                    if(cpuThread)WriteCpuNodes(tree,writer,children);
                }
            }
        }

        static void WriteAllocationSites(RawFrameDataView raw, StreamWriter writer, List<ulong> stack, Dictionary<ulong, string> locations)
        {
            int marker = raw.GetMarkerId("GC.Alloc");
            var sites = new Dictionary<string, (long bytes, int allocations)>();
            var callers = new Dictionary<(string site, string caller, string parent), (long bytes, int allocations)>();
            long total = 0;
            for (int i = 0; i < raw.sampleCount; i++)
            {
                if (raw.GetSampleMarkerId(i) != marker || raw.GetSampleMetadataCount(i) == 0) continue;
                long bytes = raw.GetSampleMetadataAsLong(i, 0);
                total += bytes;
                stack.Clear();
                raw.GetSampleCallstack(i, stack);
                string location = null;
                string caller = null;
                string parent = null;
                foreach (var address in stack)
                {
                    if (!locations.TryGetValue(address, out var site))
                    {
                        var info = raw.ResolveMethodInfo(address);
                        site = info.methodName?.Contains("DeadlyJenga.") == true
                            ? $"{info.methodName} {info.sourceFileName}:{info.sourceFileLine}" : null;
                        locations[address] = site;
                    }
                    if (site == null) continue;
                    if (location == null) location = site;
                    else if (caller == null) caller = site;
                    else
                    {
                        parent = site;
                        break;
                    }
                }
                location ??= "No resolved project method";
                var key = (location, caller ?? "unresolved", parent ?? "unresolved");
                callers.TryGetValue(key, out var counts);
                callers[key] = (counts.bytes + bytes, counts.allocations + 1);
                sites.TryGetValue(location, out var previous);
                sites[location] = (previous.bytes + bytes, previous.allocations + 1);
            }
            var ordered = new List<string>(sites.Keys);
            ordered.Sort((left, right) => sites[right].bytes.CompareTo(sites[left].bytes));
            writer.WriteLine($"Raw GC allocation samples grouped by first resolved project method, total={total} bytes:");
            foreach (var site in ordered)
                writer.WriteLine($"  allocated={sites[site].bytes} count={sites[site].allocations} {site}");
            var pairs = new List<(string site, string caller, string parent)>(callers.Keys);
            pairs.Sort((left, right) => callers[right].bytes.CompareTo(callers[left].bytes));
            writer.WriteLine("The same samples grouped by allocation site and the next two resolved project methods on its call stack:");
            foreach (var pair in pairs)
                writer.WriteLine($"  bytes={callers[pair].bytes} count={callers[pair].allocations} {pair.site} called by {pair.caller} from {pair.parent}");
        }

        static void WriteCpuNodes(HierarchyFrameDataView tree,StreamWriter writer,List<int> children,double cutoff=2)
        {
            var pending=new Stack<(int id,string parent)>();
            pending.Push((tree.GetRootItemID(),""));
            while(pending.Count>0)
            {
                var (id,parent)=pending.Pop();
                double ms=tree.GetItemColumnDataAsDouble(id,HierarchyFrameDataView.columnTotalTime);
                if(ms<cutoff)continue;
                double self=tree.GetItemColumnDataAsDouble(id,HierarchyFrameDataView.columnSelfTime);
                string name=tree.GetItemName(id);
                string path=parent.Length==0?name:parent+" / "+name;
                writer.WriteLine($"  CPU inclusive={ms:F3}ms self={self:F3}ms {path}");
                children.Clear();tree.GetItemChildren(id,children);
                for(int i=children.Count-1;i>=0;i--)pending.Push((children[i],path));
            }
        }

        void WriteAllocationNodes(HierarchyFrameDataView tree,StreamWriter writer,List<int> children,List<ulong> stack)
        {
            var pending=new Stack<(int id,string parent)>();
            pending.Push((tree.GetRootItemID(),""));
            while(pending.Count>0)
            {
                var (id,parent)=pending.Pop();
                string name=tree.GetItemName(id);
                double bytes=tree.GetItemColumnDataAsDouble(id,HierarchyFrameDataView.columnGcMemory);
                if(bytes<65536 && parent.Length!=0)continue;
                string node=parent.Length==0?name:parent+" / "+name;
                writer.WriteLine($"  {bytes:F0} bytes {node}");
                if(name=="GC.Alloc" && !profileCpu)
                {
                    stack.Clear();tree.GetItemCallstack(id,stack);
                    foreach(ulong address in stack)
                    {
                        var method=tree.ResolveMethodInfo(address);
                        writer.WriteLine($"    {method.methodName} {method.sourceFileName} {method.sourceFileLine}");
                    }
                }
                children.Clear();tree.GetItemChildren(id,children);
                for(int i=children.Count-1;i>=0;i--)pending.Push((children[i],node));
            }
        }
    }
}
