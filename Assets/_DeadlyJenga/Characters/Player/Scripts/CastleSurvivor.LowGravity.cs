using DeadlyJenga.Core;
using UnityEngine;
namespace DeadlyJenga.CastlePrototype
{
    public sealed partial class CastleSurvivor
    {
        float DisasterGravity(out float fallLimit)
        {
            float scale=1;fallLimit=float.PositiveInfinity;
            var position = transform.position;
            foreach(var source in DisasterStates.Active)
            {
                var frame=source.Capture();
                if(frame==null||frame.kind!="AntiGravity"||frame.warning>0||frame.values==null||frame.values.Length<2)continue;
                var bounds=new Bounds(frame.center,frame.size+Vector3.one*10);
                // Jumping over the tower shouldn't leave the low-gravity area through its ceiling.
                var sample = position;
                sample.y = Mathf.Min(sample.y, bounds.max.y);
                if(!bounds.Contains(sample))continue;
                scale=Mathf.Min(scale,Mathf.Clamp(frame.values[0],.05f,1));
                fallLimit=Mathf.Min(fallLimit,Mathf.Clamp(frame.values[1],1,20));
            }
            return scale;
        }
    }
}
