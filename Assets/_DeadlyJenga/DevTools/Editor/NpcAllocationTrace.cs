using System;
using System.Collections.Generic;
using System.IO;
using Unity.Profiling;
using UnityEditor.Profiling;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.Profiling;

namespace DeadlyJenga.DevTools.Editor
{
    internal sealed class NpcAllocationTrace
    {
        readonly string referenceName;
        readonly ProfilerMarker reference;
        readonly string label;

        public NpcAllocationTrace(string referenceName, string label)
        {
            this.referenceName=referenceName;
            this.label=label;
            reference=new ProfilerMarker(referenceName);
        }
        bool recording,wasEnabled,wasDriver,wasStacks;
        int firstFrame,lastFrame;

        public void Start()
        {
            if(recording)return;
            wasEnabled=Profiler.enabled;
            wasDriver=ProfilerDriver.enabled;
            wasStacks=Profiler.enableAllocationCallstacks;
            firstFrame=ProfilerDriver.lastFrameIndex;
            ProfilerDriver.enabled=true;
            Profiler.enabled=true;
            Profiler.enableAllocationCallstacks=true;
            recording=true;
        }

        public void MarkReference()
        {
            if(!recording)return;
            reference.Begin();
            reference.End();
        }

        public void BeginPeakWindow() => firstFrame=ProfilerDriver.lastFrameIndex+1;

        public void WritePeak(string path)
        {
            Stop();
            int anchor=-1;
            double peak=-1;
            for(int f=Mathf.Max(firstFrame,ProfilerDriver.firstFrameIndex,0);f<=lastFrame;f++)
            {
                using var tree=ProfilerDriver.GetHierarchyFrameDataView(f,0,HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName,HierarchyFrameDataView.columnGcMemory,false);
                if(tree==null || !tree.valid)continue;
                double bytes=tree.GetItemColumnDataAsDouble(tree.GetRootItemID(),HierarchyFrameDataView.columnGcMemory);
                if(bytes<=peak)continue;
                peak=bytes;
                anchor=f;
            }
            WriteFrames(path,anchor,$"{label}: largest main-thread allocation ({peak:F0} bytes) in profiler frames {firstFrame} through {lastFrame}");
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
            for(int f=lastFrame;f>=Mathf.Max(firstFrame,ProfilerDriver.firstFrameIndex,0) && anchor<0;f--)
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
            writer.WriteLine($"{description} profiler reference={anchor}. Thread paths show inclusive allocated bytes. Nested rows overlap.");
            if(anchor<0)throw new InvalidOperationException($"Profiler did not capture {label} reference.");
            var children=new List<int>();
            var stack=new List<ulong>();
            for(int f=Mathf.Max(firstFrame,anchor-2,0);f<=Mathf.Min(lastFrame,anchor+3);f++)
            {
                for(int thread=0;;thread++)
                {
                    using var raw=ProfilerDriver.GetRawFrameDataView(f,thread);
                    if(raw==null || !raw.valid)break;
                    using var tree=ProfilerDriver.GetHierarchyFrameDataView(f,thread,HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName,HierarchyFrameDataView.columnGcMemory,false);
                    if(tree==null || !tree.valid)continue;
                    if(thread!=0 && tree.GetItemColumnDataAsDouble(tree.GetRootItemID(),HierarchyFrameDataView.columnGcMemory)<65536)continue;
                    writer.WriteLine($"Profiler frame={f} relative={f-anchor} thread={raw.threadName} wall={tree.frameTimeMs:F3}ms");
                    WriteAllocationNodes(tree,writer,children,stack);
                    if (thread == 0 && f == anchor) WriteAllocationSites(raw, writer, stack);
                }
            }
        }

        static void WriteAllocationSites(RawFrameDataView raw, StreamWriter writer, List<ulong> stack)
        {
            int marker = raw.GetMarkerId("GC.Alloc");
            var sites = new Dictionary<string, (long bytes, int allocations)>();
            var locations = new Dictionary<ulong, string>();
            long total = 0;
            for (int i = 0; i < raw.sampleCount; i++)
            {
                if (raw.GetSampleMarkerId(i) != marker || raw.GetSampleMetadataCount(i) == 0) continue;
                long bytes = raw.GetSampleMetadataAsLong(i, 0);
                total += bytes;
                stack.Clear();
                raw.GetSampleCallstack(i, stack);
                string location = "No resolved project method";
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
                    location = site;
                    break;
                }
                sites.TryGetValue(location, out var previous);
                sites[location] = (previous.bytes + bytes, previous.allocations + 1);
            }
            var ordered = new List<string>(sites.Keys);
            ordered.Sort((left, right) => sites[right].bytes.CompareTo(sites[left].bytes));
            writer.WriteLine($"Raw GC allocation samples grouped by first resolved project method, total={total} bytes:");
            foreach (var site in ordered)
                writer.WriteLine($"  allocated={sites[site].bytes} count={sites[site].allocations} {site}");
        }

        static void WriteAllocationNodes(HierarchyFrameDataView tree,StreamWriter writer,List<int> children,List<ulong> stack)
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
                if(name=="GC.Alloc")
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
