using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeadlyJenga.Core
{
    public enum LobbyCandyKind
    {
        RibbonPop, GummyBear, SourWorm, SeaSaltToffee, ChocolateTruffle, SugarCherry
    }

    public readonly struct LobbyCandySlot
    {
        public int Id { get; }
        public LobbyCandyKind Kind { get; }
        public Vector3 WorldPosition { get; }

        public LobbyCandySlot(int id, LobbyCandyKind kind, Vector3 worldPosition)
        {
            Id = id;
            Kind = kind;
            WorldPosition = worldPosition;
        }
    }

    public readonly struct LobbyCandyTake
    {
        public LobbyCandySlot Slot { get; }
        public GameObject Actor { get; }
        public bool LeftHand { get; }

        public LobbyCandyTake(LobbyCandySlot slot, GameObject actor, bool leftHand)
        {
            Slot = slot;
            Actor = actor;
            LeftHand = leftHand;
        }
    }

    public interface ILobbyCandyFocus
    {
        int FocusedCandy { get; }
    }

    public interface ILobbyCandyRuntime
    {
        IReadOnlyList<LobbyCandySlot> CandySlots { get; }
        bool CanTakeCandy { get; }
        bool CandyAvailable(int slot);
        bool RequestTakeCandy(int slot, bool leftHand);
        event Action<LobbyCandyTake> CandyTaken;
    }
}
