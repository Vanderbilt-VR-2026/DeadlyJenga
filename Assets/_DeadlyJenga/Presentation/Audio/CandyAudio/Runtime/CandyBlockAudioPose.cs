using UnityEngine;
using DeadlyJenga.Core;
using DeadlyJenga.CastlePrototype;
namespace DeadlyJenga.CandyAudio
{
    // Tracks block movement and owns the sound rules shared by both diagnostic arms.
    [DisallowMultipleComponent]
    public class CandyBlockAudioPose : MonoBehaviour
    {
        Rigidbody body;BoxCollider shape;float nextSample,nextScrape,previousBottom,born,nextImpact;bool submerged;Vector3 bornUp;
        int driftingGravityCycle;
        bool risingInLowGravity;
        float nextGravityPass,supportedUntil;

        Collider glacierHull;
        protected void Awake()
        {
            body=GetComponent<Rigidbody>();shape=GetComponent<BoxCollider>();
            if(name.EndsWith(" • Slab",System.StringComparison.Ordinal))
                glacierHull=GetComponentInChildren<MeshCollider>();
            born=Time.time;bornUp=transform.up;previousBottom=Bottom();
        }
        float Bottom()=>glacierHull?glacierHull.bounds.min.y:shape?shape.bounds.min.y:transform.position.y;
        protected void Update()
        {
            if(Time.time<nextSample)return;nextSample=Time.time+.15f;
            var world=CandyAudioWorld.Instance;if(!world||!body)return;
            float bottom=Bottom();
            bool polarSlab=glacierHull && world.PolarActive;
            float water=polarSlab?world.PolarSeaHeight:world.WaterHeight;
            if((!polarSlab || !submerged) && previousBottom>water+(polarSlab?0:.08f)&&bottom<=water&&body.linearVelocity.y<-.8f&&Time.time-born>1)
            {world.Splash(transform.position,Mathf.Clamp01(.35f-body.linearVelocity.y*.07f),GetInstanceID(),
                polarSlab:polarSlab);submerged=true;}
            if(bottom>water+.3f)submerged=false;previousBottom=bottom;
            if(submerged){driftingGravityCycle=0;risingInLowGravity=false;}
            else if(Time.time-born>=1.5f)ObserveLowGravityMotion();
            if(submerged||Time.time-born<2||!CandyAudioWorld.Near(transform.position))return;
            float tilt=Vector3.Angle(bornUp,transform.up);
            if(tilt>12&&tilt<78&&body.angularVelocity.magnitude>.22f)world.Lean(transform.position,Mathf.Clamp01(tilt/65));
        }
        void ObserveLowGravityMotion()
        {
            int cycle=CandyFeedback.ActiveLowGravityCycle;
            if(cycle==0||body.isKinematic||!body.useGravity||body.IsSleeping())
            {
                risingInLowGravity=false;
                if(!CandyFeedback.IsLowGravityLanding(driftingGravityCycle)||body.isKinematic||body.IsSleeping())
                    driftingGravityCycle=0;
                return;
            }

            Vector3 velocity=body.linearVelocity;
            bool airborne=Time.time>=supportedUntil||velocity.y>.8f;
            if(!airborne||velocity.sqrMagnitude<.25f)
            {
                driftingGravityCycle=0;
                risingInLowGravity=false;
                return;
            }

            driftingGravityCycle=cycle;
            var engine=CandyAudioEngine.Instance;
            if(!engine||!engine.Listener)return;
            bool rising=velocity.y>.8f;
            if(rising&&!risingInLowGravity)
                engine.Play(CandySound.LowGravityBlockLift,body.position,.75f);
            risingInLowGravity=rising;

            Vector3 offset=engine.Listener.position-body.position;
            float distance=offset.sqrMagnitude;
            if(Time.time<nextGravityPass||distance>100||distance<2.25f||velocity.sqrMagnitude<6.25f)return;
            float approach=Vector3.Dot(offset,velocity);
            float closest=approach/velocity.sqrMagnitude;
            if(closest<=0||closest>.28f||(offset-velocity*closest).sqrMagnitude>25)return;
            if(engine.Play(CandySound.LowGravityBlockPass,body.position,.8f))
                nextGravityPass=Time.time+1.6f;
        }

        bool ObserveGravitySupport(Collision collision)
        {
            for(int i=0;i<collision.contactCount;i++)
            {
                if(collision.GetContact(i).normal.y<.55f)continue;
                supportedUntil=Time.time+.22f;
                return true;
            }
            return false;
        }

        bool TryOtherAudio(Rigidbody otherBody, out CandyBlockAudioPose other)
        {
            other = null;
            if (!otherBody) return false;
#if UNITY_EDITOR
            if (this is not CandyBlockAudio) return otherBody.TryGetComponent(out other);
#endif
            if (!otherBody.TryGetComponent<CandyBlockAudio>(out var ordinary)) return false;
            other = ordinary;
            return true;
        }

        internal void ObserveCollisionEnter(Collision collision)
        {
            int cycle=CandyFeedback.ActiveLowGravityCycle;
            bool returning=CandyFeedback.IsLowGravityLanding(driftingGravityCycle);
            bool landed=(cycle!=0||returning)&&ObserveGravitySupport(collision);
            bool wasDrifting=cycle!=0&&driftingGravityCycle==cycle;
            if(landed){driftingGravityCycle=0;risingInLowGravity=false;}
            var engine=CandyAudioEngine.Instance;if(!engine||!body||Time.time-born<1.5f||Time.time<nextImpact||!CandyAudioWorld.Near(transform.position)||submerged||collision.contactCount==0)return;
            // Both blocks receive the callback; only one produces a sound.
            bool hitBlock=TryOtherAudio(collision.rigidbody,out var other);
            bool duplicate=hitBlock&&other.GetInstanceID()<GetInstanceID();
            if(duplicate&&!returning)return;
            var contact=collision.GetContact(0);float normal=Mathf.Abs(Vector3.Dot(collision.relativeVelocity,contact.normal));
            float impulseSpeed=collision.impulse.magnitude/Mathf.Max(1,body.mass);
            float strength=Mathf.Clamp01(Mathf.Max(normal/9,impulseSpeed/15));if(strength<.045f)return;
            if(returning&&landed&&normal>=3.5f&&engine.Play(CandySound.LowGravityLanding,contact.point,Mathf.Clamp(normal/8,.55f,1),GetInstanceID()))
            {nextImpact=Time.time+.07f;return;}
            if(duplicate)return;
            if(cycle!=0&&hitBlock&&(wasDrifting||other.driftingGravityCycle==cycle)&&
                engine.Play(CandySound.LowGravityBlockBump,contact.point,Mathf.Lerp(.5f,1,strength)))
            {nextImpact=Time.time+.07f;return;}
            var cue=strength>.72f?CandySound.BlockSmash:strength>.24f?CandySound.BlockHit:CandySound.BlockTap;
            if(strength>.24f&&DisasterStates.Slipperiness>0)
            {
                var frost=strength>.72f?CandySound.FrostBlockImpact:CandySound.FrostFracture;
                engine.Play(frost,contact.point,Mathf.Lerp(.55f,1,strength),GetInstanceID());
            }
            float patch=Mathf.Clamp01((collision.contactCount-1)/3f);float resonance=1;
            if(collision.collider.TryGetComponent<CandyAudioSurface>(out var surface))resonance=surface.resonance;
            float size=shape?Mathf.Pow(Mathf.Max(1,shape.bounds.size.magnitude)/6,-.18f):1;
            engine.Play(cue,contact.point,Mathf.Lerp(.15f,1,strength)*resonance,GetInstanceID(),size*Mathf.Lerp(1.08f,.9f,patch));nextImpact=Time.time+.07f;
        }
        internal void ObserveCollisionStay(Collision collision)
        {
            if(CandyFeedback.ActiveLowGravityCycle!=0)ObserveGravitySupport(collision);
            if(Time.time<nextScrape||!body||body.IsSleeping()||submerged||Time.time-born<1.5f||!CandyAudioWorld.Near(transform.position)||collision.contactCount==0)return;
            nextScrape=Time.time+.15f;
            if(TryOtherAudio(collision.rigidbody,out var other)&&other.GetInstanceID()<GetInstanceID())return;
            var contact=collision.GetContact(0);float speed=Vector3.ProjectOnPlane(collision.relativeVelocity,contact.normal).magnitude;
            if(speed>.25f&&collision.impulse.magnitude>1)CandyAudioEngine.Instance.Loop(CandySound.BlockScrape,transform,Mathf.Clamp01(speed/4),false,Mathf.Lerp(.8f,1.25f,Mathf.Clamp01(speed/6)));
        }
    }
}
