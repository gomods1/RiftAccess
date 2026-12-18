using System;
using System.Collections;
using System.Reflection;
using HarmonyLib;
using Minigames;
using RiftAccess.Audio;
using RiftAccess.Core;
using Shared;
using Shared.RhythmEngine;
using UnityEngine.InputSystem;

namespace RiftAccess.Gameplay
{
    /// <summary>
    /// Directional CheckInput holds store the key-down interval directly. Their target is the
    /// start of the input window plus its early allowance. Do not subtract a Wyrm head here.
    /// </summary>
    internal sealed class MinigameHold
    {
        private readonly int _duration;
        private readonly string _name, _botKey;
        private readonly ActionDirection _dir;
        private HoldPreview _preview;
        private readonly HoldClock _clock = new HoldClock();
        private CuePlayer.Scheduled _head, _click, _release;
        private FMOD.Channel? _air;
        private bool _finished, _sawWindow;

        public MinigameHold(int duration, string name, ActionDirection dir, string botKey)
        {
            _duration = duration;
            _name = name;
            _dir = dir;
            _botKey = botKey;
        }

        public void Pause()
        {
            _clock.Reset();
            _preview?.Cancel();
            if (CuePlayer.Cancel(_head)) { _head = null; CueBot.OnCancel(_botKey); }
            if (CuePlayer.Cancel(_click)) _click = null;
            if (CuePlayer.Cancel(_release)) _release = null;
            CuePlayer.Stop(_air);
            _air = null;
        }

        public void Stop()
        {
            Pause();
            CueBot.OnCancel(_botKey);
            _finished = true;
        }

        // CheckInputEvent is a protected nested struct in this game. Observe the input window only
        // while a hold is active. If the private fields change, retain the chart-based cues.
        private static readonly FieldInfo Windows = AccessTools.Field(typeof(BeatmapPlayer), "_activeHoldInputEvents");
        private static FieldInfo _targetBeat, _key;
        private static bool _noWindowInfo;
        private bool WindowEnded(MinigameBeatmapPlayer player, float target)
        {
            if (_noWindowInfo || Windows == null) return false;
            try
            {
                if (!(Windows.GetValue(player) is IDictionary events)) return false;
                foreach (DictionaryEntry item in events)
                {
                    if (_targetBeat == null)
                    {
                        _targetBeat = AccessTools.Field(item.Key.GetType(), "targetBeat");
                        _key = AccessTools.Field(item.Key.GetType(), "key");
                        if (_targetBeat == null || _key == null) { _noWindowInfo = true; return false; }
                    }
                    if (Math.Abs((float)_targetBeat.GetValue(item.Key) - target) < 0.045f &&
                        string.Equals((string)_key.GetValue(item.Key), _name, StringComparison.OrdinalIgnoreCase))
                    {
                        _sawWindow = true;
                        return false;
                    }
                }
                return _sawWindow;
            }
            catch (Exception ex) { _noWindowInfo = true; Plugin.LogDebug("Hold window unavailable: " + ex.Message); return false; }
        }

        public void Update(MinigameBeatmapPlayer player, float target, float now, float beat, float lead)
        {
            if (_finished) return;
            float remaining = target - now;
            if (remaining > lead + _duration + 1f + .3f / beat) return;
            float press = remaining * beat;
            float end = press + _duration * beat;
            float offset = LaneCues.TimingCorrection;
            if (end + offset < -0.05f) { _finished = true; return; }
            if (press < 0.6f && end > 0.045f && WindowEnded(player, player.CurrentBeatmapStartBeatNum + target))
            {
                Stop();
                return;
            }

            bool up = _dir == ActionDirection.Up, down = _dir == ActionDirection.Down;
            bool left = _dir == ActionDirection.Left, right = _dir == ActionDirection.Right;
            float pan = (left ? -1f : right ? 1f : 0f) * ModConfig.PanWidth.Value / 100f;
            string side = !ModConfig.LanePitch.Value ? "mid" : left ? "left" : right ? "right" : "mid";
            float pitch = up ? 1.26f : down ? 0.79f : 1f;
            float delay = press - lead * beat + offset;
            if (!HoldCues.CanCount(side)) { _preview?.Cancel(); _preview = null; }
            else if (_head == null && delay >= -0.05f)
            {
                if (_preview == null || !_preview.Matches(target, lead, (int)_dir))
                {
                    _preview?.Cancel();
                    _preview = new HoldPreview(target, lead, (int)_dir, _duration, false, _clock);
                }
                int count = _preview.Pattern.PreviewBeats;
                string direction = left ? "lane.left" : right ? "lane.right" :
                    up ? "hold.up" : down ? "hold.down" : "lane.mid";
                _preview.Update(delay - count * beat, delay, press + offset, beat, side, pan,
                    count - delay / beat, 3, direction);
            }

            if (delay > 0.2f) return;
            float vol = ModConfig.CueVolume.Value / 100f;
            if (_head == null)
            {
                if (press < 0.05f && delay < -0.05f) { Stop(); return; }
                string special = up ? "hold_up" : down ? "hold_down" : null;
                bool glide = special != null && CuePlayer.Has(special);
                _head = CuePlayer.Play(glide ? special : "hold_" + side, Math.Max(0f, delay), pan, vol, glide ? 1f : pitch, _clock, press + offset - delay);
                if (_head == null) return;
                _preview?.EndAt(_head);
                var key = left ? Key.LeftArrow : right ? Key.RightArrow : down ? Key.DownArrow : Key.UpArrow;
                CueBot.OnDirection(_botKey, key, UnityEngine.Time.unscaledTime + press, _duration * beat);
                Plugin.LogDebug($"minigame hold {_dir} at {target:0.000} for {_duration} beats");
            }
            float start = press + offset;
            if (start > 0.2f) return;
            if (ModConfig.HitClick.Value && _click == null && start >= -0.04f)
                _click = CuePlayer.Play("click", Math.Max(0f, start), pan, vol * 0.6f, 1f, _clock);
            if (!ModConfig.HoldTone.Value) { CuePlayer.Stop(_air); _air = null; }
            else if (_air == null && end + offset > 0.04f)
                _air = HoldCues.Air(up ? "right" : down ? "left" : side, pan, Math.Max(0f, start),
                                    end + offset, beat, Math.Max(0f, -start / beat), _clock);
            if (ModConfig.HoldReleaseCue.Value && _release == null && end + offset <= 0.2f && end + offset >= -0.04f)
            {
                _release = CuePlayer.Play(HoldCues.Release(side), Math.Max(0f, end + offset), pan, vol * .8f, pitch, _clock, -_duration * beat);
                if (_air.HasValue && _release != null && _release.StartClock != 0)
                    CuePlayer.AlignLoopEnd(_air.Value, _release.StartClock);
            }
        }
    }
}
