using Fusion;
using UnityEngine;

namespace DeadlyJenga.CandyPlayers
{
    // Twenty finger joints, 1mm precision in wrist-relative, unscaled metres. Unmanaged input fits Fusion's input payload.
    public struct CandyHandSkeleton : INetworkStruct
    {
        public ulong J0,J1,J2,J3,J4,J5,J6,J7,J8,J9,J10,J11,J12,J13,J14,J15,J16,J17,J18,J19;
        ulong Get(int i)=>i switch{0=>J0,1=>J1,2=>J2,3=>J3,4=>J4,5=>J5,6=>J6,7=>J7,8=>J8,9=>J9,10=>J10,11=>J11,12=>J12,13=>J13,14=>J14,15=>J15,16=>J16,17=>J17,18=>J18,_=>J19};
        public Vector3 Joint(int i){ulong p=Get(i);return new Vector3((short)p,(short)(p>>16),(short)(p>>32))*.001f;}
        public void SetJoint(int i,Vector3 v)
        {
            ushort Q(float value)=>(ushort)(short)Mathf.Clamp(Mathf.RoundToInt(value*1000),short.MinValue,short.MaxValue);
            ulong p=(ulong)Q(v.x)|((ulong)Q(v.y)<<16)|((ulong)Q(v.z)<<32);
            switch(i){case 0:J0=p;break;case 1:J1=p;break;case 2:J2=p;break;case 3:J3=p;break;case 4:J4=p;break;case 5:J5=p;break;case 6:J6=p;break;case 7:J7=p;break;case 8:J8=p;break;case 9:J9=p;break;case 10:J10=p;break;case 11:J11=p;break;case 12:J12=p;break;case 13:J13=p;break;case 14:J14=p;break;case 15:J15=p;break;case 16:J16=p;break;case 17:J17=p;break;case 18:J18=p;break;default:J19=p;break;}
        }
        public static CandyHandSkeleton ControllerGrip(bool left,float grip,float trigger)
        {
            var pose=Rest(left,Mathf.Lerp(.45f,.86f,Mathf.Clamp01(grip)));
            var index=Rest(left,Mathf.Lerp(.24f,.74f,Mathf.Clamp01(trigger)));
            for(int i=4;i<8;i++)pose.SetJoint(i,index.Joint(i));
            return pose;
        }
        internal static CandyHandSkeleton MeleeGrip(bool left,DeadlyJenga.Core.EquipmentKind kind)
        {
            var hand=Rest(left,.94f);
            float radius=kind switch
            {
                DeadlyJenga.Core.EquipmentKind.FlamingMarshmallow=>.026f,
                DeadlyJenga.Core.EquipmentKind.MurderSword=>.033f,
                DeadlyJenga.Core.EquipmentKind.Chainsaw=>.040f,
                _=>.036f
            };
            for(int finger=1;finger<5;finger++)
            {
                int root=finger*4;
                float x=hand.Joint(root).x;
                for(int joint=1;joint<4;joint++)
                {
                    float angle=joint*Mathf.PI*.42f;
                    hand.SetJoint(root+joint,new Vector3(x,-.031f+Mathf.Cos(angle)*radius,
                        .075f+Mathf.Sin(angle)*radius));
                }
            }
            return hand;
        }
        static class RestPoses
        {
            internal static readonly CandyHandSkeleton Left = BuildRest(true, 0), Right = BuildRest(false, 0);
            internal static readonly CandyHandSkeleton RelaxedLeft = BuildRest(true, .12f), RelaxedRight = BuildRest(false, .12f);
        }
        internal readonly bool SamePose(in CandyHandSkeleton other) =>
            J0 == other.J0 && J1 == other.J1 && J2 == other.J2 && J3 == other.J3 &&
            J4 == other.J4 && J5 == other.J5 && J6 == other.J6 && J7 == other.J7 &&
            J8 == other.J8 && J9 == other.J9 && J10 == other.J10 && J11 == other.J11 &&
            J12 == other.J12 && J13 == other.J13 && J14 == other.J14 && J15 == other.J15 &&
            J16 == other.J16 && J17 == other.J17 && J18 == other.J18 && J19 == other.J19;
        public static CandyHandSkeleton Rest(bool left,float curl=0)
        {
            curl = Mathf.Clamp01(curl);
            if (curl == 0) return left ? RestPoses.Left : RestPoses.Right;
            if (curl == .12f) return left ? RestPoses.RelaxedLeft : RestPoses.RelaxedRight;
            return BuildRest(left, curl);
        }
        static CandyHandSkeleton BuildRest(bool left, float curl)
        {
            var data=new CandyHandSkeleton();float sign=left?1:-1;curl=Mathf.Clamp01(curl);
            for(int finger=0;finger<5;finger++)
            {
                Vector3 p=finger==0?new Vector3(sign*.033f,-.008f,.012f):new Vector3(sign*(.028f-(finger-1)*.019f),-.004f,.05f);
                data.SetJoint(finger*4,p);float length=finger==4?.051f:finger==2?.076f:.067f;
                for(int joint=0;joint<3;joint++)
                {
                    var segment=finger==0?new Vector3(sign*.009f,-.003f,.018f):Vector3.forward*(length/3);
                    var rotation=finger==0?Quaternion.Euler(curl*20,-sign*curl*(joint+1)*20,0):Quaternion.Euler(curl*(joint+1)*30,0,0);
                    p+=rotation*segment;data.SetJoint(finger*4+joint+1,p);
                }
            }
            return data;
        }
    }
    public struct CandyHandPose
    {
        public bool tracked,skeletonTracked;
        internal byte gripTemplate;
        internal float gripAmount, triggerAmount;
        public Vector3 position;
        public Quaternion rotation;
        public CandyHandSkeleton skeleton;
    }
    public struct CandyAvatarFrame
    {
        public Vector3 feet,head;
        public Quaternion headRotation;
        internal ushort teleportSerial;
        public float scale;
        public bool seated;
        internal bool sprinting, airborne, hasGaitPhase;
        internal float gaitPhase;
        public float danceWeight;
        public Vector3 danceLeftFoot, danceRightFoot, danceTorsoEuler;
        public CandyHandPose left,right;
    }
}
