using System;
using DeadlyJenga.Presentation;
using UnityEngine;

namespace DeadlyJenga.CastlePrototype
{
    public static class HudStudioWeaponPreview
    {
        // The returned delegate takes elapsed seconds since the preview scenario started.
        public static Action<float> Create(RectTransform parent, string scenario, bool vr) =>
            CandyEquipmentView.CreateWeaponPreview(parent, scenario, vr);
    }
}
