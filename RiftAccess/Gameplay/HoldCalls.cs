using System;
using System.Collections.Generic;
using RiftAccess.Core;

namespace RiftAccess.Gameplay
{
    /// <summary>One main-thread update is the lifetime of a speech request. The
    /// drum, click and lift never wait on a voice or on a previous call finishing.</summary>
    internal static class HoldCalls
    {
        private struct Call
        {
            public HoldPreview Preview;
            public int Columns;
            public string Direction;
            public float Head => Preview.Pattern.Head;
            public int Beats => Preview.Pattern.Beats;
            public int Lane => Preview.Lane;
            public string Name => Direction == null ? LaneName(Lane, Columns) : Loc.T(Direction);
        }

        private static readonly List<Call> Due = new List<Call>(3);
        private static float _reservedUntil;
        public static bool Enabled => ModConfig.SpeakDuringSongs.Value && Speech.Available;
        public static bool Reserved => UnityEngine.Time.unscaledTime < _reservedUntil;
        public static void Reset() { Due.Clear(); _reservedUntil = 0f; }

        public static string LaneName(int lane, int columns)
        {
            if (columns != 3) return Loc.F("hold.lane", lane + 1);
            return Loc.T(lane == 0 ? "lane.left" : lane == 1 ? "lane.mid" : "lane.right");
        }

        public static string Describe(string target, int beats) => Loc.F("hold.call", target, beats);
        public static void Begin() => Due.Clear();

        public static void Queue(HoldPreview preview, float start, int columns, string direction)
        {
            if (start > 0f) return;
            foreach (var existing in Due) if (existing.Preview == preview) return;
            Due.Add(new Call { Preview = preview, Columns = columns, Direction = direction });
        }

        private static void Mark(Call call)
        {
            call.Preview.Called = true;
            Plugin.LogDebug($"hold call lane={call.Lane} head={call.Head:0.000} beats={call.Beats}");
        }

        // Join only equal durations at the same instant. Different lengths each
        // get their own number, in order of play even when the right lane is first.
        private static string Next(out int beats)
        {
            var call = Due[0];
            Due.RemoveAt(0);
            beats = call.Beats;
            string name = call.Name;
            Mark(call);
            for (int i = 0; i < Due.Count; )
            {
                if (Math.Abs(call.Head - Due[i].Head) >= .025f || beats != Due[i].Beats)
                { ++i; continue; }
                if (call.Name != Due[i].Name) name = Loc.F("hold.join", name, Due[i].Name);
                Mark(Due[i]);
                Due.RemoveAt(i);
            }
            return name;
        }

        public static void Flush()
        {
            if (Due.Count == 0) return;
            Due.Sort((a, b) => a.Head != b.Head ? a.Head.CompareTo(b.Head) : a.Lane.CompareTo(b.Lane));
            string first = Next(out int length);
            bool more = Due.Count != 0;
            string line;
            if (more)
            {
                string second = Next(out int other);
                line = Loc.F("hold.split", first, length, second, other);
            }
            else line = Describe(first, length);
            while (Due.Count != 0)
            {
                string next = Next(out int n);
                line += " " + Describe(next, n);
            }
            _reservedUntil = UnityEngine.Time.unscaledTime + (more ? 2.4f : 1.6f);
            Speech.SayEvent(line);
        }
    }
}
