using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.Presentation
{
    public sealed partial class CandyEquipmentView
    {
        static readonly Color EatPink = new(.99f, .45f, .72f);
        static readonly Color EatEdge = new(1f, .81f, .90f);
        bool styledCandy;

        bool PresentGiftShopCandy(ISessionInfo session)
        {
            if (session is not ILobbyCandyRuntime { CanTakeCandy: true } shelf ||
                session.ActiveCamera is not { isActiveAndEnabled: true } camera ||
                session.Player?.gameObject.GetComponent<ILobbyCandyFocus>() is not { FocusedCandy: >= 0 } focus ||
                !shelf.CandyAvailable(focus.FocusedCandy))
                return false;
            var slot = shelf.CandySlots[focus.FocusedCandy];
            var depth = camera.WorldToViewportPoint(slot.WorldPosition);
            if (depth.z < .12f || !session.IsVR && (depth.x < 0 || depth.x > 1 || depth.y < 0 || depth.y > 1)) return false;
            if (!pickupTag && !BuildPickupTag()) return false;
            eye = camera;
            vr = session.IsVR;
            pickupTag.enabled = true;
            pickupTag.worldCamera = camera;
            float scale = vr ? Mathf.Clamp(depth.z * .00082f, .00085f, .0015f) :
                Mathf.Clamp(depth.z / camera.projectionMatrix.m11 * .0024f, .00075f, .0028f);
            var rise = Mathf.Max(.17f, TagHeight * .54f * scale);
            pickupTag.transform.SetPositionAndRotation(slot.WorldPosition + Vector3.up * rise, camera.transform.rotation);
            pickupTag.transform.localScale = Vector3.one * scale;
            styledCandy = true;
            pickupGlass.SetColor("_Glass", new Color(.36f, .055f, .21f, defaultTagGlass.a));
            pickupGlass.SetColor("_Mint", EatPink);
            pickupGlass.SetColor("_Lime", EatEdge);
            pickupPointer.SetColor("_Mint", EatPink);
            pickupPointer.SetColor("_Lime", EatEdge);
            pickupKey.SetColor("_Lime", EatEdge);
            pickupGlass.SetFloat("_Aspect", TagWidth / TagHeight);
            pickupTagName.text = slot.Kind switch
            {
                LobbyCandyKind.RibbonPop => "RIBBON LOLLIPOP",
                LobbyCandyKind.GummyBear => "GUMMY BEAR",
                LobbyCandyKind.SourWorm => "SOUR WORM",
                LobbyCandyKind.SeaSaltToffee => "SEA SALT TOFFEE",
                LobbyCandyKind.ChocolateTruffle => "CHOCOLATE TRUFFLE",
                _ => "SUGAR CHERRY"
            };
            SetPickupTagAction(vr ? "Grip or pinch" : SwapInputHint(session), "Eat", false, EatPink);
            pickupTagSwap.enabled = false;
            pickupTagPanel.rectTransform.sizeDelta = new Vector2(TagWidth, TagHeight);
            pickupTagPointer.rectTransform.anchoredPosition = new Vector2(0, -TagHeight * .5f - 7);
            ShowHoldProgress(false, 0, 0);
            return true;
        }
    }
}
