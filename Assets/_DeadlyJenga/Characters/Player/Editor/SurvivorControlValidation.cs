using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using DeadlyJenga.Core;
using DeadlyJenga.CandyPlayers;
using FlyingHand;
using Object=UnityEngine.Object;

namespace DeadlyJenga.CastlePrototype.Editor
{
    [InitializeOnLoad]
    public static class SurvivorControlValidation
    {
        const string Key="SurvivorControlValidation";
        static double started;
        static bool errors;
        static readonly StringBuilder report=new StringBuilder();
        static SurvivorControlValidation()
        {
            EditorApplication.playModeStateChanged+=state=>
            {
                if(state==PlayModeStateChange.EnteredEditMode && SessionState.GetBool(Key+"Returning",false))
                {
                    SessionState.EraseBool(Key+"Returning");
                    string scene=SessionState.GetString(Key+"Scene","");
                    if(!string.IsNullOrEmpty(scene))EditorSceneManager.OpenScene(scene);
                    Directory.CreateDirectory("Logs/Warm");
                    File.WriteAllText("Logs/Warm/exit.txt",SessionState.GetInt(Key+"Exit",1).ToString());
                    return;
                }
                if(!SessionState.GetBool(Key,false))return;
                if(state==PlayModeStateChange.EnteredPlayMode)
                {started=EditorApplication.timeSinceStartup;Application.logMessageReceived+=Log;EditorApplication.update+=Wait;}
                if(state==PlayModeStateChange.EnteredEditMode)
                {File.AppendAllText(ProjectPath.Report("SurvivorControls.txt"),"FAIL: Play Mode was interrupted before completion.\n");SessionState.SetBool(Key,false);if(Application.isBatchMode)EditorApplication.Exit(1);}
            };
        }
        public static void RunBatch() => Begin(false);
        public static void RunNpcBatch() => Begin(true);
        static void Begin(bool npcOnly)
        {
            report.Clear();errors=false;
            SessionState.SetBool(Key+"NpcOnly",npcOnly);
            File.WriteAllText(ProjectPath.Report("SurvivorControls.txt"),"Tower player controls: awaiting Play Mode\n");
            SessionState.SetString(Key+"Scene",UnityEngine.SceneManagement.SceneManager.GetActiveScene().path);
            EditorSceneManager.OpenScene(ProjectPath.Find("Game.unity"));
            SessionState.SetBool(Key,true);EditorApplication.EnterPlaymode();
        }
        static void Log(string message,string trace,LogType type)
        {if(type==LogType.Error||type==LogType.Exception||type==LogType.Assert){errors=true;report.AppendLine("ERROR "+message);}}
        static void Check(bool ok,string text){if(!ok)throw new Exception(text);report.AppendLine("PASS "+text);}
        static GameObject Box(GameObject fixture,Vector3 position,Vector3 size)
        {var box=GameObject.CreatePrimitive(PrimitiveType.Cube);box.transform.SetParent(fixture.transform);box.transform.position=position;box.transform.localScale=size;return box;}
        static void CheckGroundSupport(CastleSurvivor motor, GameObject fixture)
        {
            var origin = new Vector3(1030, 1000, 1030);
            var floor = Box(fixture, origin - Vector3.up * .5f, new Vector3(8, 1, 8));
            floor.layer = Layers.Surface;
            var support = floor.GetComponent<Collider>();
            motor.Teleport(origin + Vector3.up * .05f, Quaternion.identity);
            for (int i = 0; i < 10; i++) motor.Simulate(Vector2.zero, false, .02f);
            Check(motor.Grounded && motor.StandingSurface == support && Vector3.up.Equals(motor.GroundNormal),
                "Bot acquires the exact normal and collider of a flat floor");
            var before = motor.transform.position;
            var heading = motor.MovementForward;
            motor.Simulate(Vector2.up, false, .1f);
            Check(Vector3.Distance(motor.transform.position - before, heading * (motor.walkSpeed * .1f)) < .01f,
                "Flat support preserves walking speed, heading and elevation");

            floor.transform.position += Vector3.right * 20;
            motor.Simulate(Vector2.zero, false, .02f);
            Check(!motor.Grounded && motor.StandingSurface == null,
                "The next simulation in the same frame sees an external support transform write");

            var ramp = Box(fixture, origin, new Vector3(8, 1, 8));
            ramp.layer = Layers.Surface;
            ramp.transform.rotation = Quaternion.Euler(25, 0, 0);
            motor.Teleport(origin + Vector3.up * .56f, Quaternion.identity);
            for (int i = 0; i < 12; i++) motor.Simulate(Vector2.zero, false, .02f);
            Check(motor.Grounded && motor.StandingSurface == ramp.GetComponent<Collider>() &&
                Mathf.Abs(motor.GroundAngle - 25f) < .1f,
                "An inclined floor preserves its actual support normal and angle");
            before = motor.transform.position;
            motor.Simulate(Vector2.up, false, .1f);
            var moved = motor.transform.position - before;
            Check(moved.magnitude > .2f && Mathf.Abs(Vector3.Dot(moved, motor.GroundNormal)) < .03f,
                "Inclined-floor movement still follows the support plane");
        }

        static void CheckHumanControls(CastleSurvivor motor,GameObject fixture)
        {
            motor.SetVRPlayStyle(SurvivorVRPlayStyle.Seated,false);
            var eye=motor.viewCamera.transform;eye.localPosition=new Vector3(.2f,1.1f,.15f);eye.localRotation=Quaternion.Euler(12,17,4);
            motor.Teleport(new Vector3(1000,1000,1000),Quaternion.identity);
            var local=eye.localRotation;var position=eye.position;
            for(int i=0;i<60;i++)motor.ApplyVRTurn(1,1f/60);
            Check(Mathf.Abs(Mathf.DeltaAngle(0,motor.transform.eulerAngles.y)-60)<.02f,"Seated turn is continuous at 60 degrees per second");
            Check(Vector3.Distance(position,eye.position)<.003f&&Quaternion.Angle(local,eye.localRotation)<.01f,"Turning pivots about eyes and preserves tracked pitch, yaw and roll");
            var rotation=motor.transform.rotation;motor.ApplyVRTurn(.1f,1);Check(Quaternion.Angle(rotation,motor.transform.rotation)<.01f,"Turn deadzone prevents idle drift");
            motor.SetVRPlayStyle(SurvivorVRPlayStyle.Standing,false);motor.ApplyVRTurn(1,1);
            Check(Quaternion.Angle(rotation,motor.transform.rotation)<.01f,"Standing ignores right-stick turning");
            Check(motor.FilterVRMove(new Vector2(.1f,0))==Vector2.zero&&motor.FilterVRMove(Vector2.up).y>.99f,"Move stick has a continuous deadzone and full travel");
            var open=new CandyHandPose{tracked=true,skeletonTracked=true,skeleton=CandyHandSkeleton.Rest(false)};
            var pinch=open;pinch.skeleton.SetJoint(3,pinch.skeleton.Joint(7)+Vector3.right*.015f);
            motor.ReadVRJump(pinch,false,out var press,out var held);Check(!press&&!held,"Held gesture at entry cannot auto-jump");
            motor.ReadVRJump(open,false,out _,out _);motor.ReadVRJump(pinch,false,out press,out held);
            Check(press&&held,"Fresh right pinch registers a jump");
            pinch.skeleton.SetJoint(3,pinch.skeleton.Joint(7)+Vector3.right*.027f);
            motor.ReadVRJump(pinch,false,out press,out held);Check(!press&&held,"Pinch hysteresis prevents chatter and repeated jumps");
            motor.InputSuspended=true;motor.ReadVRJump(pinch,false,out press,out held);motor.InputSuspended=false;
            motor.ReadVRJump(pinch,false,out press,out held);Check(!press&&!held,"Menu closing requires a released gesture before another jump");
            pinch.skeleton.SetJoint(3,pinch.skeleton.Joint(7)+Vector3.right*.015f);
            motor.ReadVRJump(default,false,out _,out _);motor.ReadVRJump(pinch,false,out press,out held);Check(!press&&!held,"Tracking reacquisition does not auto-jump");
            motor.jumpGesture=SurvivorJumpGesture.Fist;motor.ResetVRJump();motor.ReadVRJump(open,false,out _,out _);
            var fist=open;
            for(int f=1;f<5;f++){var root=fist.skeleton.Joint(f*4);fist.skeleton.SetJoint(f*4+1,root+Vector3.forward*.025f);fist.skeleton.SetJoint(f*4+2,root+new Vector3(0,-.025f,.025f));fist.skeleton.SetJoint(f*4+3,root+Vector3.down*.02f);}
            motor.ReadVRJump(fist,false,out press,out held);Check(press&&held,"Fist is a selectable alternative to pinch");
            motor.SetVRPlayStyle(SurvivorVRPlayStyle.Seated,false);motor.ReadVRJump(default,false,out _,out _);motor.ReadVRJump(default,true,out press,out held);
            Check(press&&held,"Seated button jumps without requiring hand tracking");
            motor.ReadVRJump(default,true,out press,out held);Check(!press&&held,"Holding jump does not repeat the press");
            motor.CalibrateSeatedHeight();Check(Mathf.Abs(motor.transform.InverseTransformPoint(eye.position).y-motor.eyeHeight*motor.playerScale)<.002f,"Seated calibration restores avatar eye height");
            motor.SetVRPlayStyle(SurvivorVRPlayStyle.Standing,false);motor.SetVRPlayStyle(SurvivorVRPlayStyle.Seated,false);
            eye.localPosition=Vector3.zero;eye.localRotation=Quaternion.identity;motor.Teleport(new Vector3(1000,1001.05f,1000.45f),Quaternion.identity);
            var ledge=Box(fixture,new Vector3(1000,1001,1002),new Vector3(6,2,2));Physics.SyncTransforms();
            motor.Simulate(Vector2.zero,true,.02f,true);
            Check(!motor.Vaulting && !motor.Climbing,"VR jump input cannot vault at a reachable ledge");
            motor.Teleport(new Vector3(1000,1001.05f,1000.45f),Quaternion.identity);
            motor.enabled=true;
            Check(motor.TryStartVault(),"VR vault starts only at a real clear ledge");
            position=motor.transform.position;rotation=motor.transform.rotation;motor.ApplyVRTurn(1,1);
            Check(Quaternion.Angle(rotation,motor.transform.rotation)<.01f,"Artificial turning cannot displace an active vault");
            float worstStep=0;
            for(int i=0;i<60;i++){var before=motor.transform.position;motor.Simulate(Vector2.zero,false,.02f);worstStep=Mathf.Max(worstStep,Vector3.Distance(before,motor.transform.position));}
            Check(!motor.Vaulting&&motor.transform.position.y>1002&&motor.Grounded,"Vault settles on the ledge with grounded state restored");
            Check(worstStep<.15f&&Quaternion.Angle(eye.localRotation,Quaternion.identity)<.01f,"Vault movement stays bounded and never animates head rotation");
            ledge.SetActive(false);
        }
        static void Wait()
        {
            if(EditorApplication.timeSinceStartup-started<5)return;
            EditorApplication.update-=Wait;
            var fixture=new GameObject("Temporary survivor control checks");bool passed=false;
            bool npcOnly=SessionState.GetBool(Key+"NpcOnly",false);
            report.AppendLine(npcOnly ? "NPC grip, movement and compound overlap recovery" : "Full survivor control and traversal suite");
            try
            {
                Check(!errors,"Game.unity runs five seconds without errors");
                var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(ProjectPath.Find("CastleSurvivor.prefab"));
                var actor=Object.Instantiate(prefab,fixture.transform);
                var motor=actor.GetComponent<CastleSurvivor>();motor.enabled=false;motor.controlMode=ControlMode.VR;motor.RefreshMode();
                if(!npcOnly)CheckHumanControls(motor,fixture);
                motor.enabled=true;
                var wall=Box(fixture,new Vector3(1000,1005,1002),new Vector3(6,10,2));wall.layer=Layers.Surface;wall.AddComponent<SurvivorControlTestSurface>();Physics.SyncTransforms();
                if(!npcOnly)
                {
                    motor.Teleport(new Vector3(1000,1002,1000.82f),Quaternion.identity);
                    for(int i=0;i<12;i++)motor.Simulate(Vector2.zero,false,.02f,true);
                    Check(!motor.Climbing,"Holding jump against a climbable face cannot latch in VR");
                }
                motor.externallyDriven=true;motor.RefreshMode();
                const string toggle="SurvivorVR.ClimbToggle";
                bool hadToggle=PlayerPrefs.HasKey(toggle);
                int oldToggle=PlayerPrefs.GetInt(toggle);
                try
                {
                    PlayerPrefs.SetInt(toggle,1);
                    motor.Teleport(new Vector3(1000,1002,1000.65f),Quaternion.identity);
                    motor.Simulate(Vector2.zero,true,.02f,false);
                    Check(!motor.Climbing,"A bot's jump command stays a jump with human toggle climbing enabled");
                    for(int i=0;i<12&&!motor.Climbing;i++)motor.Simulate(Vector2.zero,false,.02f,true);
                    Check(motor.Climbing,"A held bot grip latches the climbable face");
                    motor.Simulate(Vector2.zero,false,.02f,false);
                    Check(!motor.Climbing,"Releasing the bot grip detaches with human toggle climbing enabled");
                }
                finally
                {
                    if(hadToggle)PlayerPrefs.SetInt(toggle,oldToggle);else PlayerPrefs.DeleteKey(toggle);
                }
                motor.Teleport(new Vector3(1010,1010,1010),Quaternion.identity);
                var position=motor.transform.position;motor.Simulate(Vector2.up,false,.1f);
                Check(Mathf.Abs((motor.transform.position-position).z-motor.walkSpeed*.1f)<.003f,"Externally driven survivor keeps its original movement speed");
                CheckGroundSupport(motor, fixture);
                var compound=new GameObject("Scaled compound recovery check");
                compound.transform.SetParent(fixture.transform);
                compound.transform.SetPositionAndRotation(new Vector3(1100,1000,1100),Quaternion.Euler(0,57,0));
                compound.transform.localScale=new Vector3(2,1,3);
                var body=compound.AddComponent<Rigidbody>();body.isKinematic=true;
                var child=new GameObject("Offset contact");
                child.transform.SetParent(compound.transform,false);
                child.transform.localPosition=new Vector3(2,1,-3);
                child.transform.localRotation=Quaternion.Euler(0,18,0);
                var collider=child.AddComponent<BoxCollider>();
                Physics.SyncTransforms();
                var contact=typeof(CastleSurvivor).GetMethod("RecoveryContactPose",
                    System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic);
                var pose=(Pose)contact.Invoke(null,new object[]{collider});
                Check(Vector3.Distance(pose.position,child.transform.position)<.001f &&
                    Quaternion.Angle(pose.rotation,child.transform.rotation)<.1f,
                    "Scaled compound block preserves its offset child collider during motor overlap recovery");
                Check(!errors,"No runtime errors during control and traversal checks");passed=true;
            }
            catch(Exception e){report.AppendLine("FAIL "+e);}
            finally
            {
                Object.DestroyImmediate(fixture);Application.logMessageReceived-=Log;SessionState.SetBool(Key,false);SessionState.EraseBool(Key+"NpcOnly");
                report.AppendLine(passed?"COMPLETE: Quest tracking and comfort still require device testing.":"FAILED");
                File.WriteAllText(ProjectPath.Report("SurvivorControls.txt"),report.ToString());
                if(Guid.TryParseExact(SessionState.GetString("DJWarm.id",""),"N",out var id))
                {
                    string directory=Path.Combine("Logs","Validation","SurvivorControls",id.ToString("N"));
                    Directory.CreateDirectory(directory);
                    File.WriteAllText(Path.Combine(directory,"SurvivorControls.txt"),report.ToString());
                    Debug.Log("NPC EVIDENCE end "+directory);
                    SessionState.SetBool(Key+"Returning",true);
                    SessionState.SetInt(Key+"Exit",passed ? 0 : 1);
                    EditorApplication.ExitPlaymode();
                }
                else if(Application.isBatchMode)EditorApplication.Exit(passed?0:1);else EditorApplication.ExitPlaymode();
            }
        }
    }
    public sealed class SurvivorControlTestSurface:MonoBehaviour,IClimbable
    {
        public bool CanClimb=>true;
        public float Grip=>1;
        public Transform Anchor=>transform;
        public Rigidbody Body=>null;
        public Transform Visual=>null;
    }
}
