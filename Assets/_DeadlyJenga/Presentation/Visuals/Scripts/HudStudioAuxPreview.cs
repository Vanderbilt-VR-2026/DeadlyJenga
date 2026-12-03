using System;
using DeadlyJenga.Core;
using DeadlyJenga.Presentation;
using UnityEngine;

namespace DeadlyJenga.CastlePrototype
{
    public static class HudStudioAuxPreview
    {
        public static Action<float> Create(RectTransform parent, string scenario)
        {
            const string sampleActor = "hud-preview";
            var action = new EquipmentActionFrame
            {
                actor = sampleActor,
                kind = EquipmentKind.StockPistol,
                action = scenario switch
                {
                    "swap" => EquipmentAction.Swap,
                    "drop" => EquipmentAction.Drop,
                    _ => EquipmentAction.Pickup
                }
            };
            var receipt = CandyEquipmentView.BuildEquipmentReceipt(parent);
            CandyEquipmentView.PaintEquipmentReceipt(receipt, CandyEquipmentView.EquipmentReceipt(action, sampleActor));
            return elapsed => CandyHudCards.Visible(receipt, elapsed < CandyEquipmentView.EquipmentReceiptDuration);
        }
    }
}
