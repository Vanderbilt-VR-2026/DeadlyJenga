using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using DeadlyJenga.Core;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.CandyArt;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    // Fire + meteor diagnosis (RunDiagnoseBatch). Fire: the peak from the overview and player-eye cameras with every
    // fire layer, then each layer alone. Meteors: pre-impact, contact, shards, blast and aftermath, near and overview,
    // plus a burst of frames for a short clip. Every shot logs what the disaster art is drawing.
    // Each shot gets its own frame: Unity keeps instanced draws queued for the whole frame, so two shots in one
    // frame would share (and add up) what the art drew for each.
    public static partial class DisasterGalleryCapture
    {
        static CandyDisasterVisuals Art => Object.FindFirstObjectByType<CandyDisasterVisuals>();

        static IEnumerator DiagnoseShots(CastlePlaySession session)
        {
            auditFailures = 0;
            yield return FireIsolation(session);
            foreach (var kind in new[] { "MeteorShower", "PlanetKillerMeteor" }) yield return MeteorBaseline(session, kind);
            string summary = $"Fire + meteor diagnosis done, {auditFailures} frames failed the pixel audit";
            File.AppendAllText(Report, summary + "\n"); Debug.Log(summary);
            if (auditFailures > 0) failed = true;
        }

        // Correction evidence: Fire and Tornado phases (buildup, peak, aftermath, replay), fire layer isolation and
        // both meteor sequences, every shot in its own frame.
        static IEnumerator CorrectionShots(CastlePlaySession session)
        {
            yield return PhaseShots(session, "Fire", "Tornado");
            bool phasesFailed = failed;
            yield return DiagnoseShots(session);
            failed |= phasesFailed;
        }

        static IEnumerator FireIsolation(CastlePlaySession session)
        {
            var prefab = DemoDisasters.Prefabs.FirstOrDefault(p => p.name == "Fire");
            if (!prefab) { File.AppendAllText(Report, "  FAIL missing prefab Fire\n"); auditFailures++; yield break; }
            DemoDisasters.StopAll(session); session.ResetMap();
            yield return new WaitForSecondsRealtime(1.5f);
            File.AppendAllText(Report, "Fire isolation: started=" + Launch(session, prefab, 0) + "\n");
            yield return new WaitForSecondsRealtime(14f);   // let it spread across the castle
            float r = Mathf.Max(Services.World.Radius, 8);
            var layers = new (int mask, string label)[] { (15, "all"), (1, "masses"), (2, "shells"), (4, "tongues"), (8, "smoke") };
            try
            {
                foreach (var (mask, label) in layers)
                {
                    CandyDisasterVisuals.FireLayers = mask;
                    yield return null;
                    Shot(session, "Fire-iso-" + label + "-overview", false);
                    if (mask == 15) LogArt("Fire overview", true);
                    yield return null;
                    View(session, "Fire-iso-" + label + "-player-eye", PlayerEye(r, out var target), target, 75);
                    if (mask == 15) LogArt("Fire player-eye", true);
                    yield return null;
                    // A close player view too: within the 12 m tongue detail range.
                    var close = Services.World.Center + new Vector3(.6f, 0, -1).normalized * (r + 6) + Vector3.up * 3;
                    View(session, "Fire-iso-" + label + "-close", close, Services.World.Center + Vector3.up * Services.World.TopHeight * .25f, 75);
                    if (mask == 15) LogArt("Fire close", true);
                }
            }
            finally { CandyDisasterVisuals.FireLayers = 15; }
            DemoDisasters.StopAll(session);
        }

        static IEnumerator PlanetTailGainShots(CastlePlaySession session)
        {
            auditFailures = 0;
            if (!DemoDisasters.ExecuteForMode(session, "PlanetKillerMeteor"))
                throw new InvalidOperationException("The production Planet Killer did not start.");

            const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
            var materialField = typeof(CandyDisasterVisuals).GetField("planetTailMaterial", instance);
            var tailCountField = typeof(CandyDisasterVisuals).GetField("lastTailCount", instance);
            if (materialField == null || tailCountField == null)
                throw new InvalidOperationException("The live planet-tail diagnostics are unavailable.");

            float deadline = Time.realtimeSinceStartup + 35;
            var world = Services.World;
            CandyDisasterVisuals art = null;
            Material material = null;
            Vector3 rock = default;
            float stock = 0, originalTimeScale = Time.timeScale;
            try
            {
                while (Time.realtimeSinceStartup < deadline)
                {
                    art = Art;
                    if (art && art.TryMeteor(out rock) && rock.y < world.Center.y + world.TopHeight * 4)
                    {
                        material = materialField.GetValue(art) as Material;
                        if (material) break;
                    }
                    yield return null;
                }
                if (!material || !material.HasProperty("_Glow") || !material.HasProperty("_TailAtlas") ||
                    !(material.GetTexture("_TailAtlas") is Texture2D atlas))
                    throw new InvalidOperationException("No pre-impact Planet Killer using the live tail atlas was found.");

                stock = material.GetFloat("_Glow");
                if (!Mathf.Approximately(stock, 1.5f))
                    throw new InvalidOperationException($"Unexpected source gain {stock}.");
                Vector3 eye = rock + new Vector3(.6f, .35f, -1).normalized * 85;
                Vector3 target = rock + Vector3.up * 12;
                const float fov = 60;
                Time.timeScale = 0;
                float frozenTime = Time.time;
                var camera = CaptureCamera(session);
                var rotation = Quaternion.LookRotation(target - eye);
                camera.transform.SetPositionAndRotation(eye, rotation);
                camera.fieldOfView = fov;
                camera.farClipPlane = 2500;
                var arms = new[] { (label: "stock", gain: stock), (label: "neutral", gain: 1f), (label: "restored", gain: stock) };
                foreach (var arm in arms)
                {
                    int lastFrame = Time.frameCount;
                    material.SetFloat("_Glow", arm.gain);
                    while (Time.frameCount == lastFrame) yield return null;
                    if (!art.TryMeteor(out var heldRock) || (heldRock - rock).sqrMagnitude > .0001f ||
                        !Mathf.Approximately(Time.time, frozenTime) || material.GetTexture("_TailAtlas") != atlas ||
                        (camera.transform.position - eye).sqrMagnitude > .0001f ||
                        Quaternion.Angle(camera.transform.rotation, rotation) > .01f)
                        throw new InvalidOperationException("The matched meteor sample, camera or atlas changed between arms.");
                    string label = "PlanetTailGain-" + arm.label;
                    var tablet = Object.FindFirstObjectByType<CastleWorldMenu>(FindObjectsInactive.Include);
                    bool restoreTablet = tablet && tablet.gameObject.activeSelf;
                    if (restoreTablet) tablet.gameObject.SetActive(false);
                    try { View(session, label, eye, target, fov); }
                    finally { if (restoreTablet && tablet) tablet.gameObject.SetActive(true); }
                    if ((int)tailCountField.GetValue(art) != 1)
                        throw new InvalidOperationException("The capture did not render exactly one live meteor tail.");
                    File.AppendAllText(Report, $"  {label}: gain={arm.gain}, frame={Time.frameCount}, " +
                        $"sampleTime={frozenTime:R}, rock={heldRock}, fov={fov}, atlas={atlas.name} {atlas.width}x{atlas.height}\n");
                    LogSky(label);
                    LogArt(label, false);
                }
                var stockFrame = File.ReadAllBytes(output.PathFor("PlanetTailGain-stock.png"));
                var neutralFrame = File.ReadAllBytes(output.PathFor("PlanetTailGain-neutral.png"));
                var restoredFrame = File.ReadAllBytes(output.PathFor("PlanetTailGain-restored.png"));
                bool matched = stockFrame.SequenceEqual(restoredFrame) && !stockFrame.SequenceEqual(neutralFrame);
                File.AppendAllText(Report, $"  {(matched ? "PASS" : "FAIL")} camera repeat: stock and restored match, neutral differs\n");
                if (!matched || auditFailures > 0) failed = true;
            }
            finally
            {
                if (material && stock > 0) material.SetFloat("_Glow", stock);
                Time.timeScale = originalTimeScale;
                DemoDisasters.StopAll(session);
            }
        }

        static IEnumerator MeteorBaseline(CastlePlaySession session, string kind)
        {
            var prefab = DemoDisasters.Prefabs.FirstOrDefault(p => p.name == kind);
            if (!prefab) { File.AppendAllText(Report, "  FAIL missing prefab " + kind + "\n"); auditFailures++; yield break; }
            bool planet = kind == "PlanetKillerMeteor";
            var world = Services.World;
            for (int pass = 0; pass < 2; pass++)
            {
                DemoDisasters.StopAll(session); session.ResetMap();
                yield return new WaitForSecondsRealtime(1.5f);
                File.AppendAllText(Report, kind + (pass == 0 ? " stills" : " clip") + ": started=" + Launch(session, prefab, 0) + "\n");
                float started = Time.realtimeSinceStartup, timeout = planet ? 16 : 10;
                int before = Art ? Art.ImpactTotal : 0;
                hazardEnded = false; GameEvents.HazardEnded += OnHazardEnded;
                if (pass == 0)
                {
                    // Pre-impact: wait until a meteor is low enough to frame, then shoot it near and wide.
                    yield return new WaitForSecondsRealtime(planet ? 1.5f : .8f);
                    Vector3 rock = default; bool seen = false;
                    while (Time.realtimeSinceStartup - started < timeout && !(seen = Art && Art.TryMeteor(out rock) && rock.y < world.Center.y + world.TopHeight * (planet ? 4 : 2.5f)) && !Contact(before, planet)) yield return null;
                    if (seen) { yield return MeteorPair(session, kind, "1-pre-impact", rock, planet); LogArt(kind + " pre-impact", false); }
                    while (Time.realtimeSinceStartup - started < timeout && !Contact(before, planet)) yield return null;
                    bool hit = Contact(before, planet);
                    File.AppendAllText(Report, "  " + kind + " contact seen=" + hit + " after " + (Time.realtimeSinceStartup - started).ToString("0.0") + "s\n");
                    if (!hit) { auditFailures++; GameEvents.HazardEnded -= OnHazardEnded; continue; }
                    var contact = Art.LastImpact;
                    if (planet && Art && Art.ImpactTotal == before && Art.TryMeteor(out var last)) contact = last;
                    yield return MeteorPair(session, kind, "2-contact", contact, planet); LogArt(kind + " contact", false);
                    yield return new WaitForSecondsRealtime(planet ? .4f : .25f);
                    yield return MeteorPair(session, kind, "3-shards", contact, planet); LogArt(kind + " shards", false);
                    yield return new WaitForSecondsRealtime(planet ? 1f : .6f);
                    yield return MeteorPair(session, kind, "4-blast", contact, planet); LogArt(kind + " blast", false);
                    yield return new WaitForSecondsRealtime(planet ? 3f : 2f);
                    yield return MeteorPair(session, kind, "5-aftermath", contact, planet); LogArt(kind + " aftermath", false);
                }
                else
                {
                    // Clip: one fixed near camera, a frame every 0.1 s from launch until 3 s after the first contact.
                    var eye = world.Center + new Vector3(.65f, .3f, -1).normalized * (planet ? Mathf.Max(world.Radius, 8) * 6 : Mathf.Max(world.Radius, 8) * 2.2f);
                    var look = world.Center + Vector3.up * world.TopHeight * (planet ? .8f : .5f);
                    float hitAt = -1; int frame = 0;
                    while (frame < 160)
                    {
                        float now = Time.realtimeSinceStartup;
                        if (hitAt < 0 && Contact(before, planet)) hitAt = now;
                        if (hitAt >= 0 ? now - hitAt > 3 : now - started > timeout) break;
                        View(session, "Clip-" + kind + "-" + frame.ToString("000"), eye, look, planet ? 62 : 70);
                        frame++;
                        yield return new WaitForSecondsRealtime(.1f);
                    }
                    File.AppendAllText(Report, "  " + kind + " clip frames=" + frame + " contact=" + (hitAt >= 0) + "\n");
                }
                GameEvents.HazardEnded -= OnHazardEnded;
            }
            GameEvents.HazardEnded -= OnHazardEnded;
            DemoDisasters.StopAll(session);
        }

        // A new impact burst, or (Planet Killer) the hazard ending on impact.
        static bool Contact(int before, bool planet) => (Art && Art.ImpactTotal > before) || (planet && hazardEnded);

        // Near enough to read the breakup, and the overview for scale.
        static IEnumerator MeteorPair(CastlePlaySession session, string kind, string moment, Vector3 point, bool planet)
        {
            float distance = planet ? 70 : 24;
            var eye = point + new Vector3(.6f, planet ? .35f : .75f, -1).normalized * distance;
            var world = Services.World;
            if (Physics.Raycast(eye + Vector3.up * 60, Vector3.down, out var ground, 160, 1 << Layers.Surface)) eye.y = Mathf.Max(eye.y, ground.point.y + 2);
            float water = world.WaterHeight(eye);
            if (float.IsFinite(water)) eye.y = Mathf.Max(eye.y, water + 1.5f);
            View(session, "Meteor-" + kind + "-" + moment + "-near", eye, point, 60);
            LogSky("Meteor-" + kind + "-" + moment + "-near");
            yield return null;
            Shot(session, "Meteor-" + kind + "-" + moment + "-overview", false);
        }

        // Mean sky brightness (0-1) in the latest near frame's top third, behind the plume.
        static void LogSky(string file)
        {
            var path = output.PathFor(file + ".png"); if (!File.Exists(path)) return;
            var texture = new Texture2D(2, 2);
            try
            {
                texture.LoadImage(File.ReadAllBytes(path)); float sum = 0; int n = 0;
                for (int y = texture.height * 2 / 3; y < texture.height; y += 8) for (int x = 0; x < texture.width; x += 8) { sum += texture.GetPixel(x, y).grayscale; n++; }
                File.AppendAllText(Report, "  sky " + file + ": top-third luminance=" + (sum / Mathf.Max(1, n)).ToString("0.00") + "\n");
            }
            finally { Object.Destroy(texture); }
        }

        static void LogArt(string label, bool fire)
        {
            var art = Art;
            File.AppendAllText(Report, "  art " + label + ": " + (art ? (fire ? art.FireDebug : art.MeteorDebug) : "no CandyDisasterVisuals") + "\n");
        }
    }
}
