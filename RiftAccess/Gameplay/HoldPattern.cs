using System;

namespace RiftAccess.Gameplay
{
    /// <summary>A scratch is a time interval. No discrete clicks, counting tones or packed groups.
    /// The warning drum takes its usual place one lead before the real key press.</summary>
    internal readonly struct HoldPattern
    {
        public const int SpeechThreshold = 4;
        public readonly int Beats;
        public readonly bool Announce;
        public int PreviewBeats => Announce ? SpeechThreshold : Beats;
        public readonly float Head, Lead;
        public float Warning => Head - Lead;
        public float Start => Warning - PreviewBeats;
        public float Release => Head + Beats;
        public HoldPattern(float head, float lead, int beats, bool allowSpeech = true)
        {
            Head = head;
            Lead = Math.Max(0f, lead);
            Beats = Math.Max(0, beats);
            Announce = allowSpeech && Beats > SpeechThreshold;
        }

        // A Wyrm includes its head. Minigame CheckInput durations already measure key-down time.
        public static int WyrmBeats(int enemyLength) => Math.Max(enemyLength, 2) - 1;
        public static float WyrmArrival(float mapStart, float spawn, int rows) => mapStart + spawn + rows - 1;
        public bool SameHead(float head, float lead) =>
            Math.Abs(Head - head) < 0.025f && Math.Abs(Lead - lead) < 0.001f;

        public bool OverlapsEarlierWarning(float previousHead) =>
            Head - previousHead > 0.025f && Head - previousHead < PreviewBeats - 0.025f;

        // Don't play just the tail of a count when seeking onto a note. A pause can
        // continue a scratch the player has already heard. Tolerate one late frame.
        public bool CanStart(float startSeconds, float warningSeconds, bool resume) =>
            Beats > 0 && startSeconds <= .2f && warningSeconds > .035f &&
            (startSeconds >= -.05f || resume) && warningSeconds - startSeconds > .035f;

        // At normal speed the original texture contains one broad brush stroke every 0.5 seconds.
        public static float Rate(float secondsPerBeat) =>
            Math.Min(4f, Math.Max(.17f, .5f / Math.Max(.05f, secondsPerBeat)));

        public bool OverlapsReadyChime(float secondsToFirst, float secondsToDrum) =>
            Beats > 0 && secondsToFirst <= .85f && secondsToDrum >= -.18f;
    }
}
