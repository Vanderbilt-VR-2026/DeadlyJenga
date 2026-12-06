using System;
using UnityEngine;

namespace DeadlyJenga.Core
{
    public interface ITutorialTraversal
    {
        IDisposable LimitTraversal(bool vault, bool climb);
    }

    public interface ILobbyCombatPracticeActions
    {
        event Action<EquipmentActionFrame> EquipmentAction;
    }

    public interface ILobbyCombatPractice
    {
        bool Begin(Collider target);
        void End();
        bool BatHit { get; }
        bool PistolEquipped { get; }
        int Hits { get; }
        int ScopedHits { get; }
        int ManualReloads { get; }
        int Rounds { get; }
    }
}
