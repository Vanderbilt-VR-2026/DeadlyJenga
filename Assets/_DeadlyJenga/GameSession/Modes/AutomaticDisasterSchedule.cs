using System;
using UnityEngine;

namespace DeadlyJenga.Modes
{
    public sealed class AutomaticDisasterSchedule
    {
        const int Version = 2;
        public const int MaximumEntries = 64;
        public const int MaximumPayloadLength = 26 * 1024;
        public const float SlotSeconds = 60;

        public static float NormalizeCadence(float seconds) =>
            seconds == 30 ? 30 : Finite(seconds) && seconds > 0 ? Mathf.Clamp(seconds, 35, 180) : SlotSeconds;

        [Serializable]
        public sealed class Entry
        {
            public string id;
            public int seed;
            public float earliest;
            public float[] parameters;
            public string payload;
            public int payloadRevision;
            public bool finiteWindow;
            public bool authored;
        }

        [Serializable]
        sealed class State
        {
            public int version = Version;
            public int seed;
            public int head;
            public int slot;
            public float next;
            public float cadence;
            public float due;
            public Entry[] entries;
            public Entry announced;
            public bool announcedHeavy;
            public bool hasSubstitute;
        }

        State state;
        string snapshot;
        public Entry Head => state != null && state.head < state.entries.Length ? state.entries[state.head] : null;
        public Entry Warning => state?.announcedHeavy == true ? Head : state?.announced;
        public bool Started => state != null;
        public float WarningIn(float now) => Warning != null ? Mathf.Max(0, state.due - now) : 0;
        public float NextIn(float now) => state != null && Warning == null && Head != null ? Mathf.Max(0, state.next - now) : 0;

        public void Reset(int seed, Entry[] entries, float firstWarning, float cadence = SlotSeconds)
        {
            snapshot = null;
            state = new State
            {
                seed = seed, entries = entries ?? Array.Empty<Entry>(), next = firstWarning,
                cadence = NormalizeCadence(cadence)
            };
        }

        public void Clear()
        {
            state = null;
            snapshot = null;
        }

        internal void PreparedHeadChanged() => snapshot = null;

        public bool Tick(float now, float warningLead, Func<Entry, bool> ready,
            Func<int, Entry> substitute, Func<Entry, bool, bool> launch)
        {
            if (state == null) return false;
            if (Warning != null)
            {
                if (now < state.due) return false;
                var entry = Warning;
                bool heavy = state.announcedHeavy;
                snapshot = null;
                state.announced = null;
                state.announcedHeavy = false;
                if (launch(entry, heavy) && heavy) state.head++;
                return false;
            }

            var head = Head;
            if (head == null || now < state.next) return false;
            snapshot = null;
            int slot = state.slot++;
            state.next = now + state.cadence;
            bool canStart = head.earliest <= now + warningLead && ready(head);
            var chosen = canStart ? head : substitute(unchecked(state.seed ^ ((slot + 1) * 486187739)));
            if (chosen == null) return false;
            state.announced = canStart ? null : chosen;
            state.announcedHeavy = canStart;
            state.due = now + warningLead;
            return true;
        }

        public string Capture()
        {
            if (state == null) return "";
            if (snapshot != null) return snapshot;
            var pending = new Entry[state.entries.Length - state.head];
            Array.Copy(state.entries, state.head, pending, 0, pending.Length);
            snapshot = JsonUtility.ToJson(new State
            {
                seed = state.seed,
                slot = state.slot,
                next = state.next,
                cadence = state.cadence,
                due = state.due,
                entries = pending,
                announced = state.announced,
                announcedHeavy = state.announcedHeavy,
                hasSubstitute = state.announced != null
            });
            return snapshot;
        }

        public bool Restore(string json, float elapsed)
        {
            Clear();
            if (string.IsNullOrEmpty(json) || json.Length > 65536) return false;
            State saved;
            try { saved = JsonUtility.FromJson<State>(json); }
            catch (ArgumentException) { return false; }
            if (saved == null || saved.version != Version || saved.entries == null ||
                saved.entries.Length > MaximumEntries || saved.head < 0 || saved.head > saved.entries.Length ||
                saved.slot < 0 || !Finite(saved.next) || !Finite(saved.due))
                return false;
            foreach (var entry in saved.entries)
            {
                if (!Valid(entry)) return false;
                // JsonUtility can turn absent reference fields into empty values.
                if (entry.parameters?.Length == 0) entry.parameters = null;
                if (string.IsNullOrEmpty(entry.payload)) entry.payload = null;
            }
            if (saved.hasSubstitute && (saved.announcedHeavy || !Valid(saved.announced)))
                return false;
            if (saved.announcedHeavy && saved.head >= saved.entries.Length) return false;

            // The old host may have launched a warning after its last acknowledged snapshot.
            // A substitute leaves the queued heavy intact. A possibly launched heavy is never replayed.
            if (saved.announcedHeavy && saved.head < saved.entries.Length)
                saved.head++;
            saved.announced = null;
            saved.announcedHeavy = false;
            saved.hasSubstitute = false;
            saved.cadence = NormalizeCadence(saved.cadence);
            saved.next = Mathf.Max(saved.next, elapsed + saved.cadence);
            state = saved;
            return true;
        }

        static bool Valid(Entry entry)
        {
            if (entry == null || string.IsNullOrEmpty(entry.id) || entry.id.Length > 128 || !Finite(entry.earliest))
                return false;
            if (entry.payload?.Length > MaximumPayloadLength) return false;
            if (entry.parameters == null) return true;
            if (entry.parameters.Length > 48) return false;
            foreach (float value in entry.parameters)
                if (!Finite(value)) return false;
            return true;
        }

        static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
