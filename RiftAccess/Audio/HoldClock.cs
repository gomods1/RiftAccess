using System;

namespace RiftAccess.Audio
{
    /// <summary>
    /// Keep one note on a common sample timeline. Game time and FMOD's master clock update
    /// in different blocks. Project each cue back to the same press beat, removing rounding
    /// jitter between the count, lane prompt, press and pop. A seek or real timing change wins.
    /// </summary>
    internal sealed class HoldClock
    {
        private double _pressSample = double.NaN;

        public void Reset() => _pressSample = double.NaN;

        public ulong Resolve(ulong planned, float secondsToPress, int rate, ulong now)
        {
            double delta = (double)secondsToPress * rate;
            double estimate = planned + delta;
            if (double.IsNaN(estimate) || double.IsInfinity(estimate)) return planned;
            if (double.IsNaN(_pressSample) || Math.Abs(estimate - _pressSample) > rate * 0.028)
                _pressSample = estimate;
            double target = Math.Round(_pressSample - delta);
            // Never pull an imminent request back into a buffer that has already started.
            return target > now + rate * 0.004 ? (ulong)target : planned;
        }
    }
}
