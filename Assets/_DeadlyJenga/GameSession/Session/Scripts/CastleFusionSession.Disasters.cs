using System;
using System.Collections.Generic;
using Fusion;
using UnityEngine;
using DeadlyJenga.Core;

namespace DeadlyJenga.CastlePrototype
{
    public sealed partial class CastleFusionSession : IDisasterState
    {
        const int DisasterImpact = 10;
        const int DisasterVisuals = 11;
        const int MaxLiveFramePages = 4;
        [Serializable] sealed class DisasterPacket { public DisasterFrame[] frames; }
        sealed class RemoteDisaster : IDisasterState
        {
            public DisasterFrame frame;
            public float received, warning;
            public DisasterFrame Capture()
            {
                float elapsed = Time.unscaledTime - received;
                if (elapsed >= 3) return null;
                frame.warning = Mathf.Max(0, warning - elapsed);
                return frame.kind == "IncomingWarning" && frame.warning <= 0 ? null : frame;
            }
        }
        readonly List<RemoteDisaster> remoteDisasters=new List<RemoteDisaster>();
        readonly List<CastleLatestPosePage> disasterPages = new();
        readonly LiveFramePages receivedDisasterPages = new();
        int disasterSequence;
        bool disasterHadActive;
        NetworkUpdateCounter disasterTraffic;
        public NetworkUpdateCounter DisasterUpdates => disasterTraffic;
        float nextDisasterVisuals;
        float nextDisasterDetails;
        byte[] disasterVisualPacket;
        void CaptureDisasters()
        {
            if (!HasAdmittedPeer()) return;
            if(Time.unscaledTime<nextDisasterVisuals)return;
            nextDisasterVisuals=Time.unscaledTime+(latestProvider ? .1f : .2f);
            var frames=new List<DisasterFrame>();foreach(var source in DisasterStates.Active){var frame=source.Capture();if(frame!=null)frames.Add(frame);}
            if(Services.Rewind?.Rewinding==true)
            {
                int rewindIndex=frames.FindIndex(frame=>frame.kind=="TimeSlip"&&frame.warning<=0&&!frame.residualOnly);
                var rewindFrame=rewindIndex>=0?frames[rewindIndex]:new DisasterFrame
                    {kind="TimeSlip",label="Time Slip",center=Services.World?.Center??Vector3.zero,remaining=-1};
                if(rewindIndex>=0)frames.RemoveAt(rewindIndex);
                frames.Insert(0,rewindFrame);
            }
            var match = modeRuntime ? modeRuntime.Frame : null;
            if (match != null && match.disasterWarningRemaining > 0 && !string.IsNullOrEmpty(match.disasterWarning) &&
                !frames.Exists(frame => frame.warning > 0 && frame.label == match.disasterWarning))
                frames.Insert(0, new DisasterFrame {kind="IncomingWarning", label=match.disasterWarning,
                    warning=match.disasterWarningRemaining});
            if(frames.Count>32)frames.RemoveRange(32,frames.Count-32);
            disasterVisualPacket = null;
            if (frames.Count == 0 && !disasterHadActive && latestProvider) return;
            byte[] full = EncodeDisasters(frames.ToArray());
            if (!latestProvider)
            {
                if (full.Length < 256 * 1024) disasterVisualPacket = full;
                return;
            }
            int capacity = MaxLiveFramePages * CastleLatestPosePage.ByteCapacity;
            byte[] live = full;
            if (full.Length > capacity)
            {
                if (full.Length < 256 * 1024 && Time.unscaledTime >= nextDisasterDetails)
                {
                    disasterVisualPacket = full;
                    nextDisasterDetails = Time.unscaledTime + 2;
                }
                var light = frames.ConvertAll(frame => new DisasterFrame {kind=frame.kind, label=frame.label,
                    center=frame.center, size=frame.size, age=frame.age, warning=frame.warning, remaining=frame.remaining,
                    values=frame.values, points=frame.points, residualOnly=frame.residualOnly});
                live = EncodeDisasters(light.ToArray());
                if (live.Length > capacity)
                {
                    foreach (var frame in light)
                        if (frame.points?.Length > 12) Array.Resize(ref frame.points, 12);
                    live = EncodeDisasters(light.ToArray());
                }
            }
            if (live.Length <= capacity && PublishDisasterPages(live)) disasterHadActive = frames.Count != 0;
        }

        static byte[] EncodeDisasters(DisasterFrame[] frames) =>
            CastleFusionWire.Compress(System.Text.Encoding.UTF8.GetBytes(JsonUtility.ToJson(new DisasterPacket { frames=frames })));

        bool PublishDisasterPages(byte[] data)
        {
            if (!PublishLiveFrame(disasterPages, ref disasterSequence, data, ordnance: false)) return false;
            disasterTraffic.Record(data.Length);
            return true;
        }

        bool PublishLiveFrame(List<CastleLatestPosePage> pages, ref int sequence, byte[] data, bool ordnance)
        {
            int limit = CastleLatestPosePage.ByteCapacity;
            int count = (data.Length + limit - 1) / limit;
            if (count < 1 || count > MaxLiveFramePages) return false;
            while (pages.Count < count)
            {
                var instance = runner.Spawn(NetworkPrefabId.FromRaw(CastleLatestPosePage.PrefabNumber));
                if (!instance) return false;
                pages.Add(instance.GetComponent<CastleLatestPosePage>());
            }
            int serial = LivePoseWindow.NextSequence(ref sequence);
            for (int index = 0; index < count; index++)
            {
                int offset = index * limit;
                var fragment = data.AsSpan(offset, Math.Min(limit, data.Length - offset)).ToArray();
                pages[index].Publish(sceneTag, serial, (count << 8) | index, fragment, disaster: !ordnance, ordnance: ordnance);
            }
            return true;
        }

        void ClearNativePages(IEnumerable<CastleLatestPosePage> pages)
        {
            if (!runner || !runner.IsRunning || !runner.IsServer) return;
            foreach (var page in pages)
                if (page && page.Object && page.Object.IsValid) runner.Despawn(page.Object);
        }

        sealed class LiveFramePages
        {
            readonly byte[][] fragments = new byte[MaxLiveFramePages][];
            int pending, expected, mask;

            internal byte[] Receive(byte[] fragment, int serial, int header)
            {
                int count = header >> 8, index = header & 255;
                if (count < 1 || count > MaxLiveFramePages || index >= count) return null;
                if (LivePoseWindow.Newer(serial, pending, pending != 0))
                {
                    pending = serial;
                    expected = count;
                    mask = 0;
                }
                if (serial != pending || count != expected || (mask & (1 << index)) != 0) return null;
                fragments[index] = fragment;
                mask |= 1 << index;
                if (mask != (1 << count) - 1) return null;
                int length = 0;
                for (int i = 0; i < count; i++) length += fragments[i].Length;
                var packet = new byte[length];
                int offset = 0;
                for (int i = 0; i < count; i++)
                {
                    var page = fragments[i];
                    Buffer.BlockCopy(page, 0, packet, offset, page.Length);
                    offset += page.Length;
                }
                return packet;
            }

            internal void Reset()
            {
                Array.Clear(fragments, 0, fragments.Length);
                pending = expected = mask = 0;
            }
        }

        internal void ReadDisasterPage(byte[] fragment, int serial, int header)
        {
            var packet = receivedDisasterPages.Receive(fragment, serial, header);
            if (packet == null) return;
            try { ReceiveDisasters(packet); disasterTraffic.Record(packet.Length); }
            catch (System.IO.InvalidDataException error) { Debug.LogWarning("Invalid live disaster update: " + error.Message, this); }
            catch (System.IO.IOException error) { Debug.LogWarning("Incomplete live disaster update: " + error.Message, this); }
            catch (ArgumentException error) { Debug.LogWarning("Invalid live disaster update: " + error.Message, this); }
        }

        void ReceiveDisasters(byte[] data) => ApplyDisasterPacket(data, detailsOnly:false);

        void ApplyDisasterPacket(byte[] data, bool detailsOnly)
        {
            var packet=JsonUtility.FromJson<DisasterPacket>(System.Text.Encoding.UTF8.GetString(CastleFusionWire.Decompress(data)));
            if(packet?.frames==null||packet.frames.Length>32)throw new System.IO.InvalidDataException("Invalid disaster frame list");
            foreach (var frame in packet.frames)
            {
                if(frame==null||frame.points?.Length>128||frame.blocks?.Length>20000||frame.burns?.Length>20000)throw new System.IO.InvalidDataException("Invalid disaster detail");
                if(frame.burns!=null)foreach(var burn in frame.burns)
                    if(burn.block<0||burn.block>=20000||!float.IsFinite(burn.flameRemaining)||!float.IsFinite(burn.smokeRemaining)||burn.flameRemaining<0||burn.flameRemaining>120||burn.smokeRemaining<0||burn.smokeRemaining>90)throw new System.IO.InvalidDataException("Invalid block burn state");
            }
            var previous = new List<RemoteDisaster>(remoteDisasters);
            if (!detailsOnly) remoteDisasters.Clear();
            foreach (var frame in packet.frames)
            {
                var source = previous.Find(candidate => candidate.frame.kind == frame.kind && candidate.frame.label == frame.label &&
                    candidate.frame.residualOnly == frame.residualOnly);
                if (source != null) previous.Remove(source);
                if (detailsOnly)
                {
                    if (source != null) { source.frame.blocks = frame.blocks; source.frame.burns = frame.burns; }
                    continue;
                }
                if (source == null) { source = new RemoteDisaster(); DisasterStates.Active.Add(source); }
                else
                {
                    frame.blocks ??= source.frame.blocks;
                    frame.burns ??= source.frame.burns;
                }
                frame.sampledAt=Time.time;
                source.frame=frame;
                source.received=Time.unscaledTime;
                source.warning=frame.warning;
                remoteDisasters.Add(source);
            }
            if (!detailsOnly) foreach (var source in previous) DisasterStates.Active.Remove(source);
        }
        [Serializable] sealed class Impact { public Vector3 push; public float damage; }
        readonly Dictionary<string, Impact> disasterImpacts = new Dictionary<string, Impact>();
        readonly RemoteWave remoteWave = new RemoteWave();

        sealed class RemoteWave : IWaveState
        {
            public WaveFrame frame;
            public float received;
            public WaveFrame Wave
            {
                get
                {
                    var result = frame;
                    float lag = Time.time - received;
                    if (lag > 3) result.active = false;
                    float dt = Mathf.Min(.25f, lag);
                    result.center += result.direction * result.speed * dt;
                    result.height = Mathf.Max(0, result.height + result.heightRate * dt);
                    result.warningRemaining = Mathf.Max(0, result.warningRemaining - dt);
                    result.remaining = Mathf.Max(0, result.remaining - dt);
                    return result;
                }
            }
        }

        WaveFrame CaptureWave()
        {
            foreach (var wave in Tracked.Waves) if (wave.Wave.active) return wave.Wave;
            return default;
        }
        void ReceiveWave(WaveFrame frame)
        {
            remoteWave.frame = frame; remoteWave.received = Time.time;
            if (frame.active && !Tracked.Waves.Contains(remoteWave)) Tracked.Waves.Add(remoteWave);
            if (!frame.active) Tracked.Waves.Remove(remoteWave);
        }
        public void QueueDisasterImpact(string actorId, Vector3 push, float damage) => QueueDisasterImpact(actorId,push,damage,true);
        void QueueDisasterImpact(string actorId, Vector3 push, float damage,bool recordHealth)
        {
            if (!IsHost || closing || session&&session.Modes&&session.Modes.Frame.phase!=RoundPhase.Playing) return;
            if(recordHealth&&damage>0){ConnectModes();modeRuntime?.RecordRemoteDamage(actorId,damage);}
            if (!disasterImpacts.TryGetValue(actorId, out var impact)) disasterImpacts[actorId] = impact = new Impact();
            impact.push = Vector3.ClampMagnitude(impact.push + push, 20);
            impact.damage = Mathf.Clamp(impact.damage + damage, 0, 10000);
        }
        void FlushDisasterImpacts()
        {
            if(session&&session.Modes&&session.Modes.Frame.phase!=RoundPhase.Playing){disasterImpacts.Clear();return;}
            foreach (var pair in peers)
                if (pair.Value.ready && disasterImpacts.TryGetValue(pair.Key.ToString(), out var impact))
                    Send(pair.Key, DisasterImpact, System.Text.Encoding.UTF8.GetBytes(JsonUtility.ToJson(impact)), ++sequence);
            disasterImpacts.Clear();
        }
        void ReceiveDisasterImpact(byte[] bytes)
        {
            var impact = JsonUtility.FromJson<Impact>(System.Text.Encoding.UTF8.GetString(bytes));
            if (impact == null || !session || session.Modes&&session.Modes.Frame.phase!=RoundPhase.Playing || !NetworkActors.Alive(session.Player) || session.PlayingHand) return;
            if (float.IsNaN(impact.push.sqrMagnitude) || float.IsInfinity(impact.push.sqrMagnitude) ||
                float.IsNaN(impact.damage) || float.IsInfinity(impact.damage)) return;
            var push = Vector3.ClampMagnitude(impact.push,30);
            if (push.sqrMagnitude > .000001f) session.Player.gameObject.GetComponent<IPushable>()?.Push(Vector3.ClampMagnitude(push, 20), gameObject);
            if (impact.damage > 0) session.Player.gameObject.GetComponent<IDamageable>()?.Damage(Mathf.Min(impact.damage, 10000), gameObject);
        }
        // Supplies the disaster source used by the survivor's continuous wind response.
        DisasterFrame IDisasterState.Capture() => predictedTornado;
        DisasterFrame predictedTornado;

        void FixedUpdate()
        {
            predictedTornado = null;
            if (!runner || !runner.IsRunning || runner.IsServer || !welcomed || closing ||
                !IsCurrentScene || !castle || castle.WaitingForWorld || !session) return;

            foreach (var source in remoteDisasters)
            {
                var frame = source.frame;
                if (frame.kind != "Tornado" || source.warning > 0 || frame.values == null || frame.values.Length < 4 || frame.points?.Length != 1) continue;
                float sinceReceipt = Time.unscaledTime - source.received;
                if (sinceReceipt > .5f || frame.remaining >= 0 && sinceReceipt >= frame.remaining) continue;
                var point = frame.points[0];
                float height = frame.values[0], reach = frame.values[3];
                if (!float.IsFinite(point.life) || point.life <= 0 ||
                    !float.IsFinite(height) || height <= 0 || !float.IsFinite(reach) || reach <= 0 ||
                    !float.IsFinite(point.position.sqrMagnitude) || !float.IsFinite(point.velocity.sqrMagnitude)) continue;

                float rtt = (float)runner.GetPlayerRtt(runner.LocalPlayer);
                float transit = float.IsFinite(rtt) ? Mathf.Clamp(rtt * .5f, 0, .2f) : 0;
                var center = point.position + point.velocity * Mathf.Min(.35f, sinceReceipt + transit);
                float step = Time.fixedDeltaTime * point.life * (1 - Mathf.InverseLerp(.25f, .5f, sinceReceipt));
                predictedTornado = frame;
                if (!session.VisitingLobby && !session.PlayingHand && NetworkActors.Alive(session.Player) &&
                    session.Player.gameObject.TryGetComponent<IPushable>(out var player))
                {
                    var position = session.Player.transform.position + Vector3.up * .8f;
                    var impulse = TornadoWind(center, position, reach, height) * step;
                    if (impulse.sqrMagnitude > 0) player.Push(Vector3.ClampMagnitude(impulse, 30), gameObject);
                }
                var blocks = castle.MatchWorld?.Blocks;
                if (blocks == null) continue;
                for (int i = 0; i < Mathf.Min(nativeColumn.Length, blocks.Count); i++)
                {
                    if (!IsNativeBlock(i)) continue;
                    var body = blocks[i];
                    if (!body || !body.gameObject.activeInHierarchy || body.isKinematic) continue;
                    var impulse = TornadoWind(center, body.worldCenterOfMass, reach, height) * step;
                    if (impulse.sqrMagnitude > 0) body.AddForce(Vector3.ClampMagnitude(impulse, 30), ForceMode.VelocityChange);
                }
            }
        }

        // Matches the falloff and swirl of the authoritative World tornado.
        static Vector3 TornadoWind(Vector3 center, Vector3 position, float radius, float height)
        {
            if (position.y < center.y - 2 || position.y > center.y + height) return Vector3.zero;
            var delta = center - position;
            delta.y = 0;
            float distance = delta.magnitude;
            if (distance >= radius) return Vector3.zero;
            float falloff = 1 - distance / radius;
            var inward = distance > .01f ? delta / distance : Vector3.right;
            return (inward * .6f + Vector3.Cross(Vector3.up, inward) + Vector3.up * (.45f + falloff)) * falloff;
        }

        void ResetDisasters()
        {
            predictedTornado = null;
            Tracked.Waves.Remove(remoteWave); remoteWave.frame = default; disasterImpacts.Clear();
            foreach(var source in remoteDisasters)DisasterStates.Active.Remove(source);remoteDisasters.Clear();disasterVisualPacket=null;nextDisasterVisuals=0;
            ClearNativePages(disasterPages);
            disasterPages.Clear();
            receivedDisasterPages.Reset();
            disasterSequence = 0;
            nextDisasterDetails = 0;
            disasterHadActive = false;
            if (session) DemoDisasters.StopAll(session);
        }
    }
}
