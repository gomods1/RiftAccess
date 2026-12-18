using System;
using RiftAccess.Audio;
using RiftAccess.Core;

namespace RiftAccess.Gameplay
{
    /// <summary>The loud scratch precedes the drum. A much softer layer marks key-down time.
    /// These have distinct textures so a new preview remains clear during an earlier hold.</summary>
    internal static class HoldCues
    {
        public static float PreviewVolume => ModConfig.CueVolume.Value / 100f *
            Math.Max(0, Math.Min(150, ModConfig.HoldPreviewVolume.Value)) / 100f;

        public static bool CanCount(string side) =>
            ModConfig.HoldPreviewVolume.Value > 0 && CuePlayer.Has("scratch_" + side);

        public static float Rate(float beat) => HoldPattern.Rate(beat);

        public static FMOD.Channel? Scratch(string side, float pan, float start, float stop, float beat,
                                             bool coarse, HoldClock clock = null, float press = 0f, float phase = 0f)
        {
            if (!CanCount(side) || stop - start < .035f) return null;
            string name = (coarse && CuePlayer.Has("rake_" + side) ? "rake_" : "scratch_") + side;
            return CuePlayer.PlayLoop(name, start, stop, pan, PreviewVolume, Rate(beat), clock,
                press - start, PhaseMs(phase));
        }

        // Four continuous strokes share one seamless file. Resume inside it on pause or late input.
        private static uint PhaseMs(float beats) => (uint)((Math.Max(0f, beats) % 4f) * 500f);

        public static FMOD.Channel? Air(string side, float pan, float start, float stop, float secondsPerBeat,
                                        float phase = 0f, HoldClock clock = null)
        {
            if (!ModConfig.HoldTone.Value || stop - start < .035f) return null;
            bool textured = CuePlayer.Has("touch_" + side);
            return CuePlayer.PlayLoop(textured ? "touch_" + side : "hold_loop", start, stop, pan,
                ModConfig.CueVolume.Value / 100f * .37f, textured ? Rate(secondsPerBeat) : 1f, clock,
                0f, textured ? PhaseMs(phase) : 0);
        }

        public static string Release(string side) => (CuePlayer.Has("lift_" + side) ? "lift_" : "release_") + side;
    }

    /// <summary>One continuous preview per note. The same channel and clock survive its appearance
    /// on the board. Pausing discards the channel and preserves position on the musical timeline.</summary>
    internal sealed class HoldPreview
    {
        public readonly HoldPattern Pattern;
        public readonly int Lane;
        public readonly HoldClock Clock;
        private readonly bool _coarse;
        private FMOD.Channel? _stroke;
        private bool _skipped, _resume;
        public bool Called { get; set; }
        private float _rate;
        // Only expose a duration to the debug player if it was conveyed to the player.
        public int QueuedBeats => Playing && (!Pattern.Announce || Called) ? Pattern.Beats : 0;

        public HoldPreview(float head, float lead, int lane, int duration, bool coarse = false, HoldClock clock = null)
        {
            Lane = lane;
            Pattern = new HoldPattern(head, lead, duration, HoldCalls.Enabled);
            Clock = clock ?? new HoldClock();
            _coarse = coarse;
        }

        public bool Matches(float head, float lead, int lane) =>
            Pattern.SameHead(head, lead) && lane == Lane &&
            (Playing || Called || Pattern.Beats <= HoldPattern.SpeechThreshold || Pattern.Announce == HoldCalls.Enabled);
        public bool Playing => _stroke.HasValue;
        public bool OverlapsChime(float start, float warning) => !_skipped && Pattern.OverlapsReadyChime(start, warning);

        public void Update(float start, float warning, float press, float beat, string side, float pan, float elapsedBeats,
                           int columns = 3, string direction = null)
        {
            if (warning <= 0f) return;
            // Do not wait for the voice to finish. A resume keeps the original
            // call, and a late seek never speaks a duration after the warning.
            if (!Called && Pattern.Announce && HoldCalls.Enabled)
                HoldCalls.Queue(this, start, columns, direction);
            if (_skipped) return;
            float rate = HoldCues.Rate(beat);
            if (_stroke.HasValue)
            {
                if (Math.Abs(_rate - rate) > .003f)
                {
                    _stroke.Value.setPitch(rate);
                    _rate = rate;
                }
                return;
            }
            if (start > .2f) return;
            if (!Pattern.CanStart(start, warning, _resume))
            {
                _skipped = true;
                Plugin.LogDebug($"scratch skipped after late entry lane={Lane} head={Pattern.Head:0.000} late={-start:0.000}s");
                return;
            }
            _rate = rate;
            float phase = _resume && start < 0f ? elapsedBeats : 0f;
            _stroke = HoldCues.Scratch(side, pan, Math.Max(0f, start), warning, beat, _coarse, Clock, press, phase);
            if (!_stroke.HasValue) { _skipped = true; return; }
            Plugin.LogDebug($"scratch lane={Lane} head={Pattern.Head:0.000} duration={Pattern.Beats} count={Pattern.PreviewBeats} start={Pattern.Start:0.000} end={Pattern.Warning:0.000} resumed={_resume} coarse={_coarse}");
        }

        public void EndAt(CuePlayer.Scheduled drum)
        {
            if (_stroke.HasValue && drum != null && drum.StartClock != 0)
                CuePlayer.AlignLoopEnd(_stroke.Value, drum.StartClock);
        }

        public void Cancel()
        {
            if (_stroke.HasValue)
            {
                _resume = true;
                CuePlayer.Stop(_stroke);
                _stroke = null;
            }
        }
    }
}
