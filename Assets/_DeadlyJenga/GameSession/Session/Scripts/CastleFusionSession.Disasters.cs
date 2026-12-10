using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Fusion;
using UnityEngine;
using DeadlyJenga.Core;

namespace DeadlyJenga.CastlePrototype
{
    public sealed partial class CastleFusionSession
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
        int disasterSequence, disasterBackupSequence, lastLiveDisasterSequence;
        float lastLiveDisasterAt = float.NegativeInfinity;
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
            if (live.Length <= capacity && PublishDisasterPages(live))
            {
                disasterHadActive = frames.Count != 0;
                // A second transport can recover long gaps in the latest-state pages.
                if (full.Length < 256 * 1024 && Time.unscaledTime >= nextDisasterDetails &&
                    (full.Length > capacity || frames.Exists(frame => frame.kind == "MeteorShower" && frame.points?.Length > 0)))
                {
                    disasterVisualPacket = full;
                    disasterBackupSequence = disasterSequence;
                    nextDisasterDetails = Time.unscaledTime + 1;
                }
            }
            else if (full.Length < 256 * 1024 && Time.unscaledTime >= nextDisasterDetails)
            {
                disasterVisualPacket = full;
                disasterBackupSequence = LivePoseWindow.NextSequence(ref disasterSequence);
                disasterHadActive = frames.Count != 0;
                nextDisasterDetails = Time.unscaledTime + 1;
            }
        }

        static byte[] EncodeDisasters(DisasterFrame[] frames)
        {
            var metadata = Array.ConvertAll(frames, frame => new DisasterFrame
            {
                kind=frame.kind, label=frame.label, center=frame.center, size=frame.size, age=frame.age,
                warning=frame.warning, remaining=frame.remaining, values=frame.values, blocks=frame.blocks,
                burns=frame.burns, residualOnly=frame.residualOnly
            });
            using var buffer = new MemoryStream();
            using var writer = new BinaryWriter(buffer, Encoding.UTF8, true);
            writer.Write(JsonUtility.ToJson(new DisasterPacket { frames=metadata }));
            foreach (var frame in frames)
            {
                int count = Math.Min(frame.points?.Length ?? 0, 128);
                writer.Write((byte)count);
                for (int i = 0; i < count; i++)
                {
                    var point = frame.points[i];
                    writer.Write(point.id);
                    CastleLanProtocol.Write(writer, point.position);
                    CastleLanProtocol.Write(writer, point.velocity);
                    writer.Write(point.size);
                    writer.Write(point.life);
                }
            }
            writer.Flush();
            return CastleFusionWire.Compress(buffer.ToArray());
        }

        static DisasterPacket DecodeDisasters(byte[] data)
        {
            using var buffer = new MemoryStream(CastleFusionWire.Decompress(data));
            using var reader = new BinaryReader(buffer, Encoding.UTF8);
            var packet = JsonUtility.FromJson<DisasterPacket>(reader.ReadString());
            if (packet?.frames == null || packet.frames.Length > 32)
                throw new InvalidDataException("Invalid disaster frame list");
            foreach (var frame in packet.frames)
            {
                int count = reader.ReadByte();
                if (count > 128 || frame == null) throw new InvalidDataException("Invalid disaster points");
                if (count == 0) continue;
                frame.points = new DisasterPoint[count];
                for (int i = 0; i < count; i++)
                    frame.points[i] = new DisasterPoint
                    {
                        id = reader.ReadInt32(), position = CastleLanProtocol.Vector(reader),
                        velocity = CastleLanProtocol.Vector(reader), size = reader.ReadSingle(), life = reader.ReadSingle()
                    };
            }
            if (buffer.Position != buffer.Length) throw new InvalidDataException("Trailing disaster data");
            return packet;
        }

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
            try
            {
                if (!LivePoseWindow.Newer(serial, lastLiveDisasterSequence, lastLiveDisasterSequence != 0)) return;
                ReceiveDisasters(packet);
                lastLiveDisasterSequence = serial;
                lastLiveDisasterAt = Time.unscaledTime;
                disasterTraffic.Record(packet.Length);
            }
            catch (System.IO.InvalidDataException error) { Debug.LogWarning("Invalid live disaster update: " + error.Message, this); }
            catch (System.IO.IOException error) { Debug.LogWarning("Incomplete live disaster update: " + error.Message, this); }
            catch (ArgumentException error) { Debug.LogWarning("Invalid live disaster update: " + error.Message, this); }
        }

        void ReceiveDisasters(byte[] data) => ApplyDisasterPacket(data, detailsOnly:false);

        void ReceiveDisasterBackup(byte[] data, int serial)
        {
            if (!latestProvider) { ReceiveDisasters(data); return; }
            // Delayed reliable packets must never resurrect an ended hazard.
            if (!LivePoseWindow.Newer(serial, lastLiveDisasterSequence, lastLiveDisasterSequence != 0)) return;
            bool stale = Time.unscaledTime - lastLiveDisasterAt > .45f;
            ApplyDisasterPacket(data, detailsOnly: !stale);
            if (stale)
            {
                lastLiveDisasterSequence = serial;
                disasterTraffic.Record(data.Length);
            }
        }

        void ApplyDisasterPacket(byte[] data, bool detailsOnly)
        {
            var packet=DecodeDisasters(data);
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
        void ResetDisasters()
        {
            Tracked.Waves.Remove(remoteWave); remoteWave.frame = default; disasterImpacts.Clear();
            foreach(var source in remoteDisasters)DisasterStates.Active.Remove(source);remoteDisasters.Clear();disasterVisualPacket=null;nextDisasterVisuals=0;
            ClearNativePages(disasterPages);
            disasterPages.Clear();
            receivedDisasterPages.Reset();
            disasterSequence = disasterBackupSequence = lastLiveDisasterSequence = 0;
            lastLiveDisasterAt = float.NegativeInfinity;
            nextDisasterDetails = 0;
            disasterHadActive = false;
            if (session) DemoDisasters.StopAll(session);
        }
    }
}
