using System;
using System.Linq;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEngine;
using UnityEngine.UI;

namespace DeadlyJenga.DevTools.Editor
{
    public static partial class DisasterWarningHudChecks
    {
        static readonly string[] manualOrder = { "AcidRain", "Earthquake", "Fire", "Fire" };
        static int manualStep, firstFireInstance;
        static HazardType manualType;
        static float sawOneSecondAt;

        const int WaitManualOneSecond = 20, WaitManualActive = 21, WaitManualClear = 22;

        static void BeginManualSequence(MatchFrame frame)
        {
            Check(session.HasWorldAuthority && !frame.rules.automaticDisasters && ActiveHazards().Length == 0,
                "Real Cargo Demo starts on authority with the automatic clock off and all slots clear");
            manualStep = 0;
            firstFireInstance = 0;
            queuedType = DemoDisasters.Prefabs.Single(prefab => prefab.name == QueuedHazard).GetComponent<IHazard>().Type;
            RequestManualHazard();
        }

        static void RequestManualHazard()
        {
            var prefab = DemoDisasters.Prefabs.Single(candidate => candidate.name == manualOrder[manualStep]);
            manualType = prefab.GetComponent<IHazard>().Type;
            var demo = session.Demo;
            string label = DemoDisasters.Label(prefab);
            int index = Enumerable.Range(0, demo.DisasterCount)
                .Single(i => string.Equals(demo.DisasterLabel(i), label, StringComparison.OrdinalIgnoreCase));
            var parameters = demo.DisasterParameters(index);
            for (int i = 0; i < parameters.Count; i++)
            {
                var parameter = parameters[i];
                if (parameter.id == "warning")
                    demo.SetDisasterValue(index, i, 3);
                else if (manualStep < 2 && parameter.id == "duration")
                    demo.SetDisasterValue(index, i, 30);
                else if (manualStep < 2 && (parameter.id.Contains("force", StringComparison.OrdinalIgnoreCase) ||
                         parameter.id.Contains("damage", StringComparison.OrdinalIgnoreCase)))
                    demo.SetDisasterValue(index, i, parameter.min);
            }
            activeLabel = label;
            Log($"REQUEST step={manualStep + 1} fixed={Time.fixedTime:F2} " + demo.LaunchDisaster(index));
            Advance(WaitManualOneSecond, 25);
        }

        static void TickManualSequence(MatchFrame frame, Transform warningCard, RectTransform sidebar)
        {
            if (frame.phase != RoundPhase.Playing || !string.IsNullOrEmpty(frame.disasterWarning))
                throw new InvalidOperationException("Manual Demo left the live round or used the automatic warning frame.");

            var hazards = ActiveHazards();
            bool cardVisible = canvas.isActiveAndEnabled && warningCard.gameObject.activeInHierarchy;
            bool sidebarVisible = sidebar.gameObject.activeInHierarchy;
            string status = DemoDisasters.Status;
            if (phase == WaitManualClear)
            {
                if (hazards.Length != 0 || cardVisible || sidebarVisible || !string.IsNullOrEmpty(status)) return;
                Check(queuedStarts == manualStep - 2, "Stop All clears manual hazards and cards without a duplicate Fire start");
                if (manualStep == 3)
                    RequestManualHazard();
                else
                    Finish();
                return;
            }

            var state = DisasterStates.Active.Select(source => source?.Capture())
                .FirstOrDefault(candidate => candidate != null && candidate.label == manualType.name && !candidate.residualOnly);
            if (state == null) return;
            if (phase == WaitManualOneSecond)
            {
                var countdown = cardVisible ? warningCard.Find("Background/Countdown")?.GetComponent<Text>() : null;
                if (state.warning <= 0 || state.warning > 1 || !countdown || countdown.text != "1 s") return;
                Check(status.Contains(" IN 1 s", StringComparison.Ordinal) && hazards.Length == (manualStep < 3 ? manualStep + 1 : 1),
                    $"Manual {activeLabel} reports one second on both live countdown surfaces with {hazards.Length} existing instances");
                sawOneSecondAt = Time.fixedTime;
                if (manualStep == 2) Capture("disaster-manual-third-one-second");
                Advance(WaitManualActive, 18);
                return;
            }
            if (state.warning > 0 || cardVisible || !sidebarVisible || status.Contains(" IN ", StringComparison.Ordinal)) return;
            if (manualStep >= 2 && !(state.burns is { Length: > 0 })) return;

            var started = hazards.Single(hazard => hazard.Type == manualType);
            Check(sidebar.GetComponentsInChildren<Text>().Any(text =>
                string.Equals(text.text, activeLabel, StringComparison.OrdinalIgnoreCase)),
                $"Manual {activeLabel} clears the warning and becomes active on the right sidebar");
            Check(Time.fixedTime - sawOneSecondAt <= 1.5f,
                $"Manual {activeLabel} clears one second in {Time.fixedTime - sawOneSecondAt:F2} fixed seconds");

            if (manualStep == 2)
            {
                Check(hazards.Length == 3 && queuedStarts == 1, "The third direct request runs with both prior hazards still active");
                firstFireInstance = ((Component)started).GetInstanceID();
                Capture("disaster-manual-third-active");
            }
            if (manualStep == 3)
            {
                Check(hazards.Length == 1 && queuedStarts == 2 && ((Component)started).GetInstanceID() != firstFireInstance,
                    "The same production Fire starts once again as a distinct burning instance after Stop All");
                Capture("disaster-manual-repeat-active");
            }

            manualStep++;
            if (manualStep < 3)
                RequestManualHazard();
            else
            {
                session.Demo.Run(DemoCommand.StopDisasters);
                Advance(WaitManualClear, 15);
            }
        }
    }
}
