using UnityEngine;

namespace DeadlyJenga.Presentation
{
    sealed partial class CloudView
    {
        // Same floor transforms as the ten independent Blender shop files.
        static readonly (string label,float x,float z,float yaw,float width,float depth)[] shops=
        {
            ("MACARON",-27.8f,22,27,10.2f,8),
            ("SUGAR POST",-38.55f,7.6f,68,10.1f,7.5f),
            ("TRUFFLE",-37.5f,-12.25f,113,10.4f,7.6f),
            ("BONBON",-6.1f,-22,-153,10,8),
            ("GELATO",6.75f,6.65f,-69,10.6f,8.2f),
            ("TAFFY",7.8f,18,-38,7.7f,6.1f),
            ("CARAMEL",16.5f,-16.45f,-171,11.8f,8),
            ("COCOA",-32,-30.8f,158,10,5.5f),
            ("MINT",-43.8f,21,16,8.42f,8),
            ("JELLY",-2,-32.5f,0,10,6.3f)
        };

        MaterialPropertyBlock shopBlock;

        void FinishShop(MeshRenderer renderer)
        {
            string label=renderer.name;
            if(!label.Contains("| 0"))return;
            foreach(var shop in shops)
            {
                if(!label.Contains(shop.label+" | 0"))continue;
                shopBlock??=new MaterialPropertyBlock();
                float a=shop.yaw*Mathf.Deg2Rad;
                shopBlock.SetVector("_Shop",new Vector4(shop.x,shop.z,shop.width*.5f,shop.depth*.5f));
                shopBlock.SetVector("_ShopAxis",new Vector4(Mathf.Cos(a),Mathf.Sin(a),0,0));
                renderer.SetPropertyBlock(shopBlock);
                return;
            }
        }
    }
}
