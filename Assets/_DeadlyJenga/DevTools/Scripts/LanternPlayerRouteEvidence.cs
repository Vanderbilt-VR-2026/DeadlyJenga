#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.IO;
using DeadlyJenga.CandyPlayers;
using DeadlyJenga.Core;
using DeadlyJenga.Modes;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DeadlyJenga.CastlePrototype
{
    [DefaultExecutionOrder(10000)]
    public sealed class LanternPlayerRouteEvidence : MonoBehaviour
    {
        const string ReportArgument = "--dj-lantern-route-report=";
        const double LobbyDeadlineSeconds = 180;
        const double RouteDeadlineSeconds = 150;

        StreamWriter log;
        CastlePlaySession session;
        CastleSurvivor motor;
        Vector3 opening, spawn;
        double started, readyAt = -1, nextSample;
        float closest = float.PositiveInfinity, highest;
        int acceptedInputFrames, jumpInputs;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void StartRecorder()
        {
            foreach (string arg in Environment.GetCommandLineArgs())
            {
                if (!arg.StartsWith(ReportArgument, StringComparison.Ordinal)) continue;
                if (Application.isBatchMode)
                {
                    Debug.LogWarning("Lantern route evidence needs a focused desktop game window.");
                    return;
                }

                var folder = Path.GetFullPath(arg.Substring(ReportArgument.Length));
                Directory.CreateDirectory(folder);
                var reportPath = Path.Combine(folder, "LanternPlayerRoute.csv");
                if (File.Exists(reportPath))
                {
                    Debug.LogWarning("Choose a new Lantern route evidence folder.");
                    return;
                }
                var root = new GameObject("Lantern player route evidence");
                DontDestroyOnLoad(root);
                var probe = root.AddComponent<LanternPlayerRouteEvidence>();
                probe.log = new StreamWriter(new FileStream(reportPath, FileMode.CreateNew, FileAccess.Write));
                probe.log.AutoFlush = true;
                probe.log.WriteLine("real,sim,x,y,z,yaw,focused,cursorLocked,menu,paused,inputFocused,padEnabled,moveX,moveY,jumpHeld,jumpPresses,inputFrames,grounded,climbing,vaulting,sinking,support,distanceToOpening,openingX,openingY,openingZ");
                probe.started = Time.realtimeSinceStartupAsDouble;
                return;
            }
        }

        void LateUpdate()
        {
            double now = Time.realtimeSinceStartupAsDouble;
            if (readyAt < 0)
            {
                if (!BindRound(now) && now - started >= LobbyDeadlineSeconds)
                    Complete("Timed out waiting for the original roof in an ordinary authoritative round.");
                return;
            }
            if (!session || !motor || session.Modes.Frame.phase != RoundPhase.Playing)
            {
                Complete("Round ended before verified arrival.");
                return;
            }

            var keyboard = Keyboard.current;
            var move = DesktopGamepad.Move;
            bool jump = DesktopGamepad.JumpHeld;
            bool jumpPressed = DesktopGamepad.JumpPressed;
            bool cursorLocked = Cursor.lockState == CursorLockMode.Locked;
            if (keyboard != null && cursorLocked)
            {
                move += new Vector2((keyboard.dKey.isPressed ? 1 : 0) - (keyboard.aKey.isPressed ? 1 : 0),
                    (keyboard.wKey.isPressed ? 1 : 0) - (keyboard.sKey.isPressed ? 1 : 0));
                jump |= keyboard.spaceKey.isPressed;
                jumpPressed |= keyboard.spaceKey.wasPressedThisFrame;
            }
            bool canPlay = Application.isFocused && !session.MenuOpen && motor.HasInputFocus &&
                !motor.InputSuspended && motor.Alive;
            if (canPlay && (move.sqrMagnitude > .05f || jump)) acceptedInputFrames++;
            if (canPlay && jumpPressed) jumpInputs++;
            var feet = motor.FootPosition;
            float distance = Vector3.Distance(feet + Vector3.up * .75f, opening);
            closest = Mathf.Min(distance, closest);
            highest = Mathf.Max(feet.y, highest);
            if (now >= nextSample)
            {
                nextSample = now + .1;
                var support = motor.StandingSurface;
                const char quote = (char)34;
                string label = support ? support.name.Replace(quote.ToString(), new string(quote, 2)) : "";
                log.WriteLine(FormattableString.Invariant(
                    $"{now - readyAt:F3},{session.Modes.Frame.elapsed:F3},{feet.x:F3},{feet.y:F3},{feet.z:F3},{motor.transform.eulerAngles.y:F2},{Application.isFocused},{cursorLocked},{session.MenuOpen},{motor.InputSuspended},{motor.HasInputFocus},{DesktopGamepad.Current != null},{move.x:F2},{move.y:F2},{jump},{jumpInputs},{acceptedInputFrames},{motor.Grounded},{motor.Climbing},{motor.Vaulting},{motor.Sinking},{quote}{label}{quote},{distance:F3},{opening.x:F3},{opening.y:F3},{opening.z:F3}"));
            }

            if (canPlay && acceptedInputFrames > 0 && motor.Grounded && distance <= ModeSimulation.LanternReach &&
                Mathf.Abs(feet.y + .75f - opening.y) < .8f)
                Complete("Original elevated perch reached by a grounded player using normal desktop input.");
            else if (now - readyAt >= RouteDeadlineSeconds)
                Complete(acceptedInputFrames == 0 ? "No input reached an active focused player." :
                    "Normal desktop input recorded; original elevated perch was not reached during the window.");
        }

        bool BindRound(double now)
        {
            session = Services.Session as CastlePlaySession;
            if (!session || session.PlayingHand || MatchSetup.MapId != "mode-ninja-temple" ||
                session.Player is not CastleSurvivor player || !player.Grounded ||
                player.IsVR || player.externallyDriven || !session.Modes || !session.Modes.Authority) return false;
            var frame = session.Modes.Frame;
            if (frame.phase != RoundPhase.Playing || frame.rules.mode != GameModeKind.Ninja ||
                frame.lantern is not { active: true } light || frame.elapsed > 10) return false;
            spawn = player.FootPosition;
            opening = light.position;
            if (opening.y - spawn.y < 18) return false;
            motor = player;
            highest = spawn.y;
            readyAt = now;
            log.WriteLine(FormattableString.Invariant($"# Actual authoritative player spawn {spawn:F3}; original perch {opening:F3}."));
            return true;
        }

        void Complete(string verdict)
        {
            log.WriteLine(FormattableString.Invariant(
                $"# {verdict} Input frames: {acceptedInputFrames}; jump inputs: {jumpInputs}; closest: {closest:F3} m; highest feet: {highest:F3} m."));
            log.Dispose();
            log = null;
            Destroy(gameObject);
        }

        void OnDestroy() => log?.Dispose();
    }
}
#endif
