using UnityEngine;

namespace DeadlyJenga.CastlePrototype
{
    // Loose crates without impact reactions need native contacts but no managed collision callbacks.
    internal sealed class CastleBlockCollision : MonoBehaviour
    {
        internal CastleBlock Block { get; set; }

        void OnCollisionEnter(Collision collision)
        {
            if (Block) Block.HandleCollision(collision);
        }
    }
}
