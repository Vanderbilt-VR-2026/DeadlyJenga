using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using DeadlyJenga.Core;
using DeadlyJenga.Core.Testing;
using DeadlyJenga.CastleBots;

namespace DeadlyJenga.CastlePrototype.Editor
{
    public static class BotHazardRiskValidation
    {
        sealed class State:IDisasterState {public DisasterFrame frame;public int calls;public DisasterFrame Capture(){calls++;return frame;}}
        sealed class WaveStandIn:IWaveState {public WaveFrame frame;public WaveFrame Wave=>frame;}
        sealed class ProfileWave:IWaveState,IWaveSurfaceProfile
        {
            public WaveFrame Wave { get; set; }
            public float CrestAlong => 0;
            public float SurfaceFraction(float along,float lateral) =>
                Mathf.Clamp01(1-2*Mathf.Abs(along))*Mathf.Clamp01(1-2*Mathf.Abs(lateral));
        }
        public static void RunBatch()
        {
            var report=new StringBuilder();int failed=0;var old=Services.World;var host=new GameObject("Temporary Core hazard standins");
            var state=new State();var wave=new WaveStandIn();
            void Check(bool pass,string text){report.AppendLine((pass?"PASS ":"FAIL ")+text);if(!pass)failed++;}
            try
            {
                var world=host.AddComponent<FakeWorldQuery>();Services.World=world;world.playableBounds=new Bounds(Vector3.zero,Vector3.one*100);
                var block=GameObject.CreatePrimitive(PrimitiveType.Cube);block.transform.SetParent(host.transform);block.transform.position=new Vector3(10,2,10);block.AddComponent<Rigidbody>().isKinematic=true;world.blocks.Add(block.GetComponent<Rigidbody>());Physics.SyncTransforms();
                DisasterStates.Active.Add(state);Tracked.Waves.Add(wave);
                state.frame=new DisasterFrame{kind="Fire",blocks=new[]{0}};BotHazardRisk.Reset();
                Check(BotHazardRisk.Cost(block.transform.position)>0&&BotHazardRisk.Cost(new Vector3(-20,2,-20))==0,"Burning block cells penalize nearby footing, not distant safe platforms");
                Check(BotHazardRisk.Cost(block.transform.position-Vector3.up*2.2f)>0 &&
                    BotHazardRisk.Cost(block.transform.position-Vector3.up*3f)==0,
                    "Fire touching the standing survivor overhead is distinguished from a clear underpass");
                var neighboringFooting=block.transform.position+Vector3.right*1.7f;
                Check(BotHazardRisk.Cost(neighboringFooting)==0 &&
                    BotHazardRisk.Cost(block.transform.position+Vector3.right*.75f)>0,
                    "Reachable clear footing and the burning contact margin are distinguished inside the same grid cell");
                var nearSide = new Vector3(6, 2, 10);
                var farSide = new Vector3(14, 2, 10);
                Check(BotHazardRisk.Cost(nearSide) == 0 && BotHazardRisk.Cost(farSide) == 0 &&
                    BotHazardRisk.CorridorCost(nearSide, farSide) > 0,
                    "Safe endpoints do not hide a burning segment between them");
                Check(BotHazardRisk.CorridorCost(nearSide, nearSide + Vector3.right) == 0,
                    "A nearby corridor that avoids the burning cells remains safe");
                var burningEdge=block.transform.position-Vector3.right;
                var clearExit=block.transform.position+Vector3.right*2;
                Check(BotHazardRisk.Cost(clearExit)==0 && BotHazardRisk.Cost(burningEdge)>=8 &&
                    BotHazardRisk.CorridorCost(burningEdge,clearExit)>BotHazardRisk.Cost(burningEdge)+.15f &&
                    BotHazardRisk.EscapeCorridorSafe(burningEdge,clearExit) &&
                    !BotHazardRisk.EscapeCorridorSafe(clearExit,burningEdge) &&
                    !BotHazardRisk.EscapeCorridorSafe(nearSide,farSide),
                    "An actor already burning can exit across its support; dry actors still reject flame crossings");
                int calls=state.calls;for(int i=0;i<1000;i++)BotHazardRisk.Cost(Vector3.zero);Check(state.calls==calls,"1000 route queries reuse shared half-second capture cache");
                var clustered=new int[7];
                for(int i=0;i<clustered.Length;i++)
                {
                    var burning=UnityEngine.Object.Instantiate(block,host.transform);
                    burning.transform.localScale=Vector3.one*.2f;
                    burning.transform.position=new Vector3(8.5f+i*.35f,2,8.8f);
                    clustered[i]=world.blocks.Count;
                    world.blocks.Add(burning.GetComponent<Rigidbody>());
                }
                Physics.SyncTransforms();
                state.frame.blocks=clustered;BotHazardRisk.Reset();
                bool everyBlockBurns=true;
                foreach(int index in clustered)
                    everyBlockBurns &= BotHazardRisk.Cost(world.blocks[index].position)>=8;
                var side=new Vector3(9.5f,2,10.5f);
                Check(everyBlockBurns && BotHazardRisk.Cost(side)==0 &&
                    BotHazardRisk.Cost(new Vector3(9.5f,3.5f,8.8f))==0 &&
                    BotHazardRisk.CorridorCost(side,side+Vector3.forward)==0 &&
                    BotHazardRisk.CorridorCost(side,side-Vector3.forward*3)>=8,
                    "Seven burning blocks in one cell preserve side and overhead clearance and reject a crossing");
                for(int i=0;i<clustered.Length;i++)
                    world.blocks[clustered[i]].position=new Vector3(i<4?8.5f:11.4f,2,9+i%2);
                Physics.SyncTransforms();BotHazardRisk.Reset();
                var gap=new Vector3(10,2,9.5f);
                Check(BotHazardRisk.Cost(gap)==0 && BotHazardRisk.CorridorCost(gap,gap+Vector3.forward)==0 &&
                    BotHazardRisk.Cost(new Vector3(11.4f,2,9.7f))>=8 &&
                    BotHazardRisk.CorridorCost(gap,new Vector3(11.4f,2,9.7f))>=8,
                    "Disjoint crowded fires leave an actual escape lane between burning blocks");
                state.frame.blocks=new[]{0};BotHazardRisk.Reset();
                Check(BotHazardRisk.Cost(new Vector3(8.5f,2,8.8f))==0,
                    "A refreshed fire index releases old overlapping bounds");
                foreach(float width in new[]{24f,80f})
                {
                    block.transform.localScale=new Vector3(width,1,width);
                    Physics.SyncTransforms();BotHazardRisk.Reset();
                    Vector3 center=block.transform.position, nearerEdge=center+Vector3.right*(width*.4f);
                    Check(BotHazardRisk.Cost(center)>BotHazardRisk.Cost(nearerEdge)+.15f &&
                        BotHazardRisk.Cost(nearerEdge)>=8 && BotHazardRisk.CorridorCost(center,nearerEdge)<=BotHazardRisk.Cost(center)+.15f,
                        "A bot can reduce exposure in successive steps across a burning platform of width "+width);
                }
                block.transform.localScale=new Vector3(.2f,80,80);
                Physics.SyncTransforms();BotHazardRisk.Reset();
                var wallStart=block.transform.position-Vector3.right*12.5f;
                var wallEnd=wallStart+Vector3.right*40;
                Check(BotHazardRisk.Cost(wallStart)==0 && BotHazardRisk.Cost(wallEnd)==0 &&
                    BotHazardRisk.CorridorCost(wallStart,wallEnd)>=8 &&
                    BotHazardRisk.CorridorCost(wallEnd,wallStart)>=8 &&
                    BotHazardRisk.CorridorCost(wallStart,wallStart+Vector3.right*10)==0 &&
                    BotHazardRisk.CorridorCost(wallStart+Vector3.forward*42,wallEnd+Vector3.forward*42)==0,
                    "A thin arena-scale burning wall rejects crossings between samples in either direction while preserving clear paths");
                block.SetActive(false);BotHazardRisk.Reset();
                Check(BotHazardRisk.Cost(block.transform.position)==0 && BotHazardRisk.Cost(Vector3.zero)==0,
                    "An unloaded burning block leaves no danger at its old position or the world origin");
                state.frame=new DisasterFrame{kind="MeteorShower",points=new[]{new DisasterPoint{position=new Vector3(0,20,0),velocity=Vector3.down*20,size=2}}};BotHazardRisk.Reset();
                Check(BotHazardRisk.Cost(new Vector3(0,10,0))>0&&BotHazardRisk.Cost(new Vector3(20,10,0))==0,"Meteor risk predicts incoming trajectory without map-wide penalties");
                state.frame=new DisasterFrame{kind="Tornado",center=Vector3.zero,values=new[]{20f,10f,1f,12f}};BotHazardRisk.Reset();
                Check(BotHazardRisk.Cost(new Vector3(2,3,2))>BotHazardRisk.Cost(new Vector3(25,3,25)),"Tornado risk declines beyond actual pull reach");
                foreach (var dragon in new[]{"DragonAttack", "FlyingDragon"})
                {
                    var mouth = new Vector3(0, .8f, 0);
                    var impact = mouth + Vector3.forward * 10;
                    var points = new[]{new DisasterPoint{size=4}, new DisasterPoint{id=1,position=mouth,velocity=impact}};
                    state.frame = new DisasterFrame{kind=dragon, points=points};
                    BotHazardRisk.Reset();
                    var crossing = new Vector3(0, 0, 5);
                    Check(BotHazardRisk.Cost(crossing) > 0 && BotHazardRisk.Cost(crossing+Vector3.up*4) == 0 &&
                        BotHazardRisk.Cost(Vector3.forward*13) == 0, dragon+" breath ends at the published impact and leaves overhead routes safe");
                    Check(BotHazardRisk.CorridorCost(crossing-Vector3.right*3,crossing+Vector3.right*47)>0 &&
                        BotHazardRisk.CorridorCost(Vector3.back*3,Vector3.forward*20)>0 &&
                        BotHazardRisk.CorridorCost(crossing+Vector3.right*3,crossing+Vector3.right*47)==0,
                        dragon+" rejects lateral and parallel crossings while preserving a clear corridor");
                    points[1] = new DisasterPoint{id=0,position=mouth,velocity=impact,size=1};
                    BotHazardRisk.Reset();
                    Check(BotHazardRisk.Cost(crossing)==0, dragon+" steam and inactive breath allow normal travel");
                }
                state.frame=null;wave.frame=new WaveFrame{active=true,center=Vector3.zero,direction=Vector3.forward,width=10,depth=2,height=5,speed=10,waterHeight=0};BotHazardRisk.Reset();
                Check(BotHazardRisk.Cost(new Vector3(0,2,4))>0&&BotHazardRisk.Cost(new Vector3(0,8,4))==0&&BotHazardRisk.Cost(new Vector3(15,2,4))==0,"Wave risk favors lateral escape and high ground above the crest");
                var inWave = new Vector3(0, 2, 4);
                var lateralExit = new Vector3(8, 2, 4);
                Check(BotHazardRisk.Cost(inWave + Vector3.up) < BotHazardRisk.Cost(inWave) - .15f &&
                    BotHazardRisk.Cost(inWave + Vector3.right * 4) < BotHazardRisk.Cost(inWave) - .15f,
                    "Intermediate high ground and a partial lateral exit qualify as safer landings");
                Check(BotHazardRisk.Cost(inWave) > BotHazardRisk.Cost(lateralExit) &&
                    BotHazardRisk.CorridorCost(inWave, lateralExit) <= BotHazardRisk.Cost(inWave),
                    "Lateral escape reduces exposure without crossing a worse wave segment");
                var ahead=new Vector3(0,2,12);
                Check(BotHazardRisk.Cost(ahead)>1 && BotHazardRisk.Cost(ahead+Vector3.forward*2)<BotHazardRisk.Cost(ahead)-.15f &&
                    BotHazardRisk.Cost(ahead+Vector3.forward*6)==0,"A visible advancing wave gives advance warning and distinguishes time gained by moving away");
                wave.frame.speed=0;BotHazardRisk.Reset();
                Check(BotHazardRisk.Cost(ahead)==0 && BotHazardRisk.Cost(new Vector3(0,2,0))>0,
                    "A stationary wave penalizes its footprint without predicting forward travel");
                var shaped=new ProfileWave {Wave=new WaveFrame{active=true,center=Vector3.zero,direction=Vector3.forward,width=20,depth=10,height=10,speed=4}};
                Tracked.Waves.Remove(wave);Tracked.Waves.Add(shaped);
                try
                {
                    BotHazardRisk.Reset();
                    var climbApproach=new Vector3(0,5,20);
                    Check(BotHazardRisk.Cost(climbApproach)>=1 &&
                        BotHazardRisk.Cost(climbApproach+Vector3.right*8)==0 &&
                        BotHazardRisk.Cost(climbApproach+Vector3.up*6)==0 &&
                        BotHazardRisk.Cost(new Vector3(0,5,40))==0,
                        "Shaped crest gives a five-second climb warning limited to wet ground and bounded travel");
                    var dry=new Vector3(8,5,0);
                    Check(BotHazardRisk.Cost(dry)==0 && BotHazardRisk.Cost(new Vector3(0,5,0))>=1,
                        "High ground beside the tapered wave stays dry while the central crest threatens equal-height ground");
                    Check(BotHazardRisk.Cost(new Vector3(0,5,6))>=1 && BotHazardRisk.Cost(new Vector3(0,5,-4))==0,
                        "The approaching crest is anticipated and the departing shallow tail does not trigger evasion");
                }
                finally{Tracked.Waves.Remove(shaped);}
            }
            catch(Exception error){report.AppendLine("FAIL "+error);failed++;}
            finally{DisasterStates.Active.Remove(state);Tracked.Waves.Remove(wave);UnityEngine.Object.DestroyImmediate(host);Services.World=old;BotHazardRisk.Reset();}
            Directory.CreateDirectory("Logs/Validation");
            report.AppendLine("Failures="+failed+"; Core standins only, actual shelter execution is a separate runtime check.");
            File.WriteAllText("Logs/Validation/BotHazardRisk.txt",report.ToString());
            string warmId = SessionState.GetString("DJWarm.id","");
            if (Guid.TryParseExact(warmId,"N",out _))
            {
                string evidence = Path.Combine("Logs","Validation","NpcHazardRisk",warmId);
                Directory.CreateDirectory(evidence);
                File.WriteAllText(Path.Combine(evidence,"BotHazardRisk.txt"),report.ToString());
                Debug.Log("NPC EVIDENCE end "+evidence);
                Directory.CreateDirectory("Logs/Warm");
                File.WriteAllText("Logs/Warm/exit.txt",failed == 0 ? "0" : "1");
            }
            else if(Application.isBatchMode)EditorApplication.Exit(failed==0?0:1);
        }
    }
}


