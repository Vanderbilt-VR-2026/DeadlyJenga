using System;
using System.Collections;
using System.Linq;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using DeadlyJenga.Presentation;
using UnityEditor;
using UnityEngine;
using SimRig = DeadlyJenga.DevTools.Editor.TrailerStudio.StudioAcceptance.XrDevices;

namespace DeadlyJenga.DevTools.Editor
{
    public static partial class GingerbreadMatchFlowChecks
    {
        static bool RoofXr => SessionState.GetBool(Key + "RoofXr", false);
        static string RoofReport => ProjectPath.Report("GingerbreadRoofXrChecks.txt");

        // Uses the production lobby and map, with an explicitly staged roof position and synthetic HMD input.
        public static void RunRoofXrDiagnostic() => RunLayout(true, useProductionDefault: true, roofXr: true);

        static void SetRoofXrPreference()
        {
            string preference = XRSimulationManager.ControlModePrefKey;
            SessionState.SetBool(Key + "HadControlMode", PlayerPrefs.HasKey(preference));
            SessionState.SetInt(Key + "OldControlMode", PlayerPrefs.GetInt(preference));
            PlayerPrefs.SetInt(preference, XRSimulationManager.XRSimulation);
        }

        static void RestoreRoofXrPreference()
        {
            string preference = XRSimulationManager.ControlModePrefKey;
            if (SessionState.GetBool(Key + "HadControlMode", false))
                PlayerPrefs.SetInt(preference, SessionState.GetInt(Key + "OldControlMode", 0));
            else
                PlayerPrefs.DeleteKey(preference);
            SessionState.SetBool(Key + "RoofXr", false);
        }

        static IEnumerator DiagnoseRoofXr(CastlePlaySession session, GingerbreadKingdom map)
        {
            Line("SIMULATED XR only. Measures motion and proximity on a staged roof. No Quest per-eye or comfort result.");
            var survivor = session.Player as CastleSurvivor;
            Check(survivor && survivor.IsVR && survivor.ViewCamera && survivor.Alive,
                "Gingerbread round has an alive local survivor using the VR view");

            Check(TraversalCollision.Unified, "The production round uses unified traversal collisions");
            var roof = map.Blocks.Single(b => b && b.name == WorkshopRoof);
            var visual = roof.GetComponentInChildren<MeshRenderer>();
            Check(visual, "The authored Nutmeg Workshop sloped roof has visible geometry");
            var shape = roof.GetComponentsInChildren<Collider>().FirstOrDefault(collider => collider.enabled && !collider.isTrigger &&
                collider.attachedRigidbody == roof && RoofHit(collider, out var ground) && ground.normal.y > .25f && ground.normal.y < .95f);
            Check(shape, "The named roof exposes a walkable sloped collider");
            Check(RoofHit(shape, out var contact), "Centered downward ray hits the sloped roof collider");
            var localContact = roof.transform.InverseTransformPoint(contact.point);
            var uphill = -Vector3.ProjectOnPlane(contact.normal, Vector3.up).normalized;
            var facing = Quaternion.LookRotation(uphill, Vector3.up);

            // Use the shared game-side pose driver instead of two competing synthetic rigs.
            var keyboardSimulator = PcSimulatedVR.Instance;
            bool wasEnabled = keyboardSimulator && keyboardSimulator.enabled;
            bool originalRecovery = CastleSurvivor.UnifiedRecoveryEnabled;
            Pose originalHead = SimRig.head;
            bool originalTracking = SimRig.headTracked;
            try
            {
                if (wasEnabled) keyboardSimulator.enabled = false;
                SimRig.headTracked = true;
                SimRig.head = new Pose(Vector3.zero, Quaternion.identity);
                SimRig.Start();
                if (!survivor.HasInputFocus)
                    survivor.SendMessage("OnApplicationFocus", true, SendMessageOptions.RequireReceiver);
                Check(survivor.HasInputFocus, "Synthetic focus gained in the pooled editor");
                foreach (bool recovery in new[] { originalRecovery, !originalRecovery })
                {
                    SimRig.head.position = Vector3.zero;
                    CastleSurvivor.UnifiedRecoveryEnabled = recovery;
                    survivor.Teleport(roof.transform.TransformPoint(localContact) + Vector3.up * .06f, facing);
                    float deadline = Time.realtimeSinceStartup + 6;
                    while ((!survivor.Grounded || survivor.StandingBody != roof) && Time.realtimeSinceStartup < deadline)
                        yield return null;
                    Check(survivor.Grounded && survivor.StandingBody == roof,
                        $"Synthetic survivor settles on the named roof (overlap recovery {recovery})");

                    Vector3 startRoot = survivor.transform.position;
                    Vector3 startRoof = roof.position;
                    Vector3 neutralEye = survivor.ViewCamera.transform.localPosition;
                    Vector3 previousEye = survivor.ViewCamera.transform.position;
                    bool trackedLean = false;
                    int inputUpdate = SimRig.seenUpdates;
                    for (int frame = 0; frame < 24; frame++)
                    {
                        float lean = frame < 8 ? 0 : frame < 16 ? .22f : 0;
                        SimRig.head.position = Vector3.forward * lean;
                        yield return null;
                        var eye = survivor.ViewCamera;
                        Vector3 position = eye.transform.position;
                        if (lean > 0 && SimRig.seenUpdates > inputUpdate && SimRig.seenHead.position.z > .12f &&
                            eye.transform.localPosition.z - neutralEye.z > .05f)
                            trackedLean = true;
                        bool clipsCollider = shape.Raycast(new Ray(position, eye.transform.forward), out _, eye.nearClipPlane);
                        Line($"SAMPLE recovery={recovery} frame={frame} dt={Time.deltaTime:F4} lean={lean:F2} " +
                            $"rootDelta={(survivor.transform.position - startRoot).ToString("F3")} " +
                            $"roofDelta={(roof.position - startRoof).ToString("F3")} " +
                            $"eyeStep={Vector3.Distance(position, previousEye):F4} eyeLocal={eye.transform.localPosition.ToString("F3")} " +
                            $"grounded={survivor.Grounded} onRoof={survivor.StandingBody == roof} sliding={survivor.Sliding} " +
                            $"normal={survivor.GroundNormal.ToString("F3")} eyeInVisualBounds={visual.bounds.Contains(position)} nearClipHitsRoof={clipsCollider}");
                        previousEye = position;
                    }
                    Check(trackedLean, $"The actual VR view follows the synthetic lean (recovery {recovery})");
                }
            }
            finally
            {
                CastleSurvivor.UnifiedRecoveryEnabled = originalRecovery;
                SimRig.Stop();
                SimRig.head = originalHead;
                SimRig.headTracked = originalTracking;
                if (wasEnabled && keyboardSimulator) keyboardSimulator.enabled = true;
            }
        }

        static bool RoofHit(Collider collider, out RaycastHit hit)
        {
            Bounds bounds = collider.bounds;
            var ray = new Ray(bounds.center + Vector3.up * (bounds.extents.y + 1), Vector3.down);
            return collider.Raycast(ray, out hit, bounds.size.y + 2);
        }
    }
}
