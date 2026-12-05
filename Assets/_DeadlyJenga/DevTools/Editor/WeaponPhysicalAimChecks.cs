using System;
using System.Linq;
using System.Reflection;
using DeadlyJenga.CandyPlayers;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using DeadlyJenga.Presentation;
using UnityEngine;


namespace DeadlyJenga.DevTools.Editor
{
    // QA calls these after its normal input pump; this never moves a camera or injects a pose.
    public static class WeaponPhysicalAimChecks
    {
        public static void CheckEyeBox(Action<bool,string> check)
        {
            foreach(float scale in new[]{.5f,1f,1.5f})
            {
                var forward=Vector3.forward;
                float naturalRelief=.35f*scale+.10f;
                check(CandyGunSights.EyeBoxContains(Vector3.zero,forward,forward*naturalRelief,forward,scale),"Natural forward wrist can raise the physical scope, scale "+scale);
                foreach(float side in new[]{-1f,1f})
                    check(CandyGunSights.EyeBoxContains(Vector3.zero,forward,new Vector3(side*.035f,0,naturalRelief),forward,scale),"Human eye spacing remains usable, side "+side+" scale "+scale);
                check(!CandyGunSights.EyeBoxContains(Vector3.zero,forward,new Vector3(0,-.25f,naturalRelief),forward,scale),"Hip height never activates magnification, scale "+scale);
                check(!CandyGunSights.EyeBoxContains(Vector3.zero,forward,forward*-.1f,forward,scale),"Rearward scope never activates, scale "+scale);
                check(!CandyGunSights.EyeBoxContains(Vector3.zero,forward,forward*.01f,forward,scale),"Scope inside the face never activates, scale "+scale);
                check(!CandyGunSights.EyeBoxContains(Vector3.zero,forward,forward*2,forward,scale),"Distant scope never activates, scale "+scale);
                check(!CandyGunSights.EyeBoxContains(Vector3.zero,forward,forward*naturalRelief,Quaternion.Euler(0,25,0)*forward,scale),"Mispointed weapon never activates, scale "+scale);
                check(!CandyGunSights.EyeBoxContains(Vector3.zero,forward,new Vector3(.2f,0,naturalRelief),forward,scale),"Sideways weapon never activates, scale "+scale);
            }
        }

        public static void Observe(CandyEquipment equipment, bool expectedSight, bool expectedSupport,
            Action<bool, string> check, Action<string> note)
        {
            var motor = equipment.GetComponent<CastleSurvivor>();
            var avatar = equipment.GetComponent<CandyPlayerAvatar>();
            var state = equipment.Equipment;
            bool left = state.leftHanded;
            bool ready = Application.isPlaying && motor && motor.IsVR && motor.Alive && avatar && avatar.tracking &&
                state.drawn && state.kind == EquipmentKind.DualRifle && !state.shotgun;
            check(ready, "Live VR survivor holds the drawn Duplex in rifle mode");
            if (!ready) return;

            var primary = avatar.tracking.WorldHand(left);
            var secondary = avatar.tracking.WorldHand(!left);
            check(primary.tracked && secondary.tracked && HybridXRInput.ControllerTracked(left) &&
                HybridXRInput.ControllerTracked(!left), "Both actual controllers are tracked by the game");
            check(HybridXRInput.GripHeld(!left) == expectedSupport, "Off-hand controller grip reaches the game");
            var grip = equipment.GripPose;
            var wrist = avatar.Rig ? (left ? avatar.Rig.LeftPalm : avatar.Rig.RightPalm) : null;
            var offWrist = avatar.Rig ? (left ? avatar.Rig.RightPalm : avatar.Rig.LeftPalm) : null;
            var optic = RifleOptic(equipment);
            var root = equipment.transform.Find("Visual - DualRifle");
            var eye = motor.ViewCamera;
            var sights = UnityEngine.Object.FindFirstObjectByType<CandyGunSights>();
            check(optic && root && eye && sights && wrist && offWrist, "Production weapon, optic, eye camera, sights and rig palms are present");
            if (!optic || !root || !eye || !sights || !wrist || !offWrist) return;

            var method = typeof(CandyWeaponVisual).GetMethod("TryPrimaryContact", BindingFlags.Static | BindingFlags.NonPublic);
            object[] args = { primary, new Pose(root.position, root.rotation), state.kind, left, false, motor.playerScale };
            bool contactFound = method != null && (bool)method.Invoke(null, args);
            var contact = (CandyHandPose)args[0];
            float wristError = Vector3.Distance(wrist.position, contact.position);
            float wristAngle = Quaternion.Angle(wrist.rotation, contact.rotation);
            float modelError = Vector3.Distance(root.position, grip.position);
            float modelAngle = Quaternion.Angle(root.rotation, grip.rotation);
            var aperture = optic.Find("Optic lens");
            var lens = aperture ? aperture.Find("Local magnifying lens") : null;
            var lensRenderer = lens ? lens.GetComponent<MeshRenderer>() : null;
            var scopeCamera = sights.transform.Find("Local scope camera")?.GetComponent<Camera>();
            var texture = scopeCamera ? scopeCamera.targetTexture : null;
            bool aligned = CandyGunSights.EyeBoxContains(eye.transform.position, eye.transform.forward,
                optic.position, optic.forward, Mathf.Abs(optic.lossyScale.z));
            var eyeOffset = eye.transform.position - optic.position;
            note($"scope inputSuspended={motor.InputSuspended} menu={Services.Session.MenuOpen} " +
                $"activeHead={Services.Session.ActiveCamera == eye} aperture={(bool)aperture} " +
                $"apertureScale={(aperture ? aperture.lossyScale : Vector3.zero):F3}");
            note($"frame={Time.frameCount} eye={eye.transform.position:F3} optic={optic.position:F3} " +
                $"relief={-Vector3.Dot(eyeOffset, optic.forward):F3} " +
                $"offAxis={Vector3.ProjectOnPlane(eyeOffset, optic.forward).magnitude:F3} " +
                $"primary={primary.position:F3} wrist={wrist.position:F3} contactError={wristError:F4} contactAngle={wristAngle:F2} " +
                $"modelError={modelError:F4} modelAngle={modelAngle:F2} offhand={secondary.position:F3} " +
                $"offWrist={offWrist.position:F3}");
            check(contactFound && wristError <= .025f && wristAngle <= 5f, "The final rig palm meets the Duplex primary contact");
            check(modelError <= .025f && modelAngle <= 3f, "Rendered Duplex root agrees with the gameplay grip pose");
            check(aligned == expectedSight, "Actual eye and rendered optic agree with the alignment case");
            check(sights.Aiming == expectedSight, "Live physical scope agrees with the eye-box case");
            check((lensRenderer && lensRenderer.enabled && lens.gameObject.activeInHierarchy) == expectedSight,
                "Magnifying lens draws only in the aligned case");
            if (expectedSight)
                check(Mathf.Approximately(sights.Magnification, 4f) && texture && texture.IsCreated() &&
                    lensRenderer && lensRenderer.sharedMaterial.GetTexture("_BaseMap") == texture,
                    "Duplex lens uses the live 4× scope render target");
            else if (!expectedSupport)
                check(secondary.tracked && Vector3.Distance(offWrist.position, secondary.position) <= .035f,
                    "Released off-hand wrist follows its tracked controller");
        }

        internal static Transform RifleOptic(CandyEquipment equipment) =>
            equipment.GetComponentsInChildren<Transform>().FirstOrDefault(child => child.name == "Rifle optic");
    }
}