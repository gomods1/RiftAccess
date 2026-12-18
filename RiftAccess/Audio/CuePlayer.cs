using System;
using System.Collections.Generic;
using System.IO;
using FMODUnity;
using RiftAccess.Core;

namespace RiftAccess.Audio
{
    /// <summary>
    /// Plays the mod's cue sounds through FMOD's core API (the game uses FMOD; Unity audio is not part of its mix).
    /// Sounds are WAV files in the plugin's Sounds folder. A cue can start at an exact time in the future: it is
    /// scheduled on FMOD's DSP clock, so it lands sample-accurately however late in the frame it was requested.
    /// </summary>
    internal static class CuePlayer
    {
        private static readonly Dictionary<string, FMOD.Sound> Sounds = new Dictionary<string, FMOD.Sound>();
        private static readonly List<Scheduled> Pending = new List<Scheduled>();
        private static FMOD.ChannelGroup _group;
        private static int _sampleRate = 48000;
        private static bool _ready;
        private static float _nextAttempt;

        public sealed class Scheduled
        {
            public FMOD.Channel Channel;
            public ulong StartClock;
            public float StartDelay;
            public bool Started;
        }

        public static bool TryInitialize()
        {
            if (_ready) return true;
            if (UnityEngine.Time.unscaledTime < _nextAttempt) return false;
            _nextAttempt = UnityEngine.Time.unscaledTime + 1f;
            try
            {
                if (!RuntimeManager.IsInitialized) return false;
                var core = RuntimeManager.CoreSystem;
                core.getSoftwareFormat(out _sampleRate, out _, out _);
                Check(core.createChannelGroup("RiftAccessCues", out _group), "createChannelGroup");
                Check(core.getMasterChannelGroup(out var master), "getMasterChannelGroup");
                Check(master.addGroup(_group), "addGroup");

                string dir = Path.Combine(Plugin.PluginDir, "Sounds");
                if (Directory.Exists(dir))
                {
                    foreach (string file in Directory.GetFiles(dir, "*.wav"))
                    {
                        string name = Path.GetFileNameWithoutExtension(file).ToLowerInvariant();
                        var r = core.createSound(file, FMOD.MODE.DEFAULT | FMOD.MODE.CREATESAMPLE | FMOD.MODE.LOOP_OFF | FMOD.MODE._2D, out var sound);
                        if (r == FMOD.RESULT.OK) Sounds[name] = sound;
                        else Plugin.LogWarning("Could not load cue " + file + ": " + r);
                    }
                }
                else Plugin.LogWarning("Sounds folder missing: " + dir);
                _ready = true;
                Plugin.LogInfo("Cue player ready: " + Sounds.Count + " sounds, " + _sampleRate + " Hz.");
            }
            catch (Exception ex)
            {
                Plugin.LogError("Cue player init failed: " + ex.Message);
            }
            return _ready;
        }

        private static void Check(FMOD.RESULT r, string what)
        {
            if (r != FMOD.RESULT.OK) throw new Exception(what + " returned " + r);
        }

        public static bool Has(string name) => Sounds.ContainsKey(name);

        /// <summary>
        /// Plays a cue after delaySeconds (0 = now). pan -1..1, volume 0..2, pitch as a playback-rate multiplier.
        /// Returns a handle that can be cancelled until the cue starts, or null if nothing was played.
        /// </summary>
        public static Scheduled Play(string name, float delaySeconds = 0f, float pan = 0f, float volume = 1f, float pitch = 1f,
                                     HoldClock clock = null, float secondsToPress = 0f)
        {
            if (!_ready || !Sounds.TryGetValue(name, out var sound)) return null;
            try
            {
                var core = RuntimeManager.CoreSystem;
                if (core.playSound(sound, _group, true, out var ch) != FMOD.RESULT.OK) return null;
                ch.setPan(Math.Max(-1f, Math.Min(1f, pan)));
                ch.setVolume(volume);
                if (Math.Abs(pitch - 1f) > 0.001f) ch.setPitch(pitch);
                var s = new Scheduled { Channel = ch };
                if (delaySeconds > 0.001f)
                {
                    _group.getDSPClock(out _, out ulong parentClock);
                    s.StartClock = parentClock + (ulong)(delaySeconds * _sampleRate);
                    if (clock != null) s.StartClock = clock.Resolve(s.StartClock, secondsToPress, _sampleRate, parentClock);
                    s.StartDelay = (float)((s.StartClock - parentClock) / (double)_sampleRate);
                    ch.setDelay(s.StartClock, 0, false);
                    Pending.Add(s);
                }
                else s.Started = true;
                ch.setPaused(false);
                return s;
            }
            catch (Exception ex)
            {
                Plugin.LogDebug("Play " + name + " failed: " + ex.Message);
                return null;
            }
        }

        /// <summary>
        /// Plays a cue on repeat (the hold tone) from delaySeconds until Stop, or until stopAfterSeconds from now
        /// when that is above zero (the end is then sample-accurate on the DSP clock too).
        /// </summary>
        public static FMOD.Channel? PlayLoop(string name, float delaySeconds, float stopAfterSeconds, float pan, float volume, float pitch = 1f,
                                             HoldClock anchor = null, float secondsToPress = 0f, uint phaseMs = 0)
        {
            if (!_ready || !Sounds.TryGetValue(name, out var sound)) return null;
            try
            {
                var core = RuntimeManager.CoreSystem;
                if (core.playSound(sound, _group, true, out var ch) != FMOD.RESULT.OK) return null;
                ch.setMode(FMOD.MODE.LOOP_NORMAL);
                ch.setLoopCount(-1);
                ch.setPan(Math.Max(-1f, Math.Min(1f, pan)));
                ch.setVolume(volume);
                if (Math.Abs(pitch - 1f) > 0.001f) ch.setPitch(pitch);
                _group.getDSPClock(out _, out ulong clock);
                ulong start = clock + (ulong)(Math.Max(0f, delaySeconds) * _sampleRate);
                ulong end = stopAfterSeconds > 0f ? clock + (ulong)(stopAfterSeconds * _sampleRate) : 0;
                if (anchor != null && delaySeconds > 0.001f && stopAfterSeconds > delaySeconds)
                {
                    start = anchor.Resolve(start, secondsToPress, _sampleRate, clock);
                    end = start + (ulong)Math.Round((stopAfterSeconds - delaySeconds) * _sampleRate);
                }
                if (phaseMs != 0) ch.setPosition(phaseMs, FMOD.TIMEUNIT.MS);
                ch.setDelay(start, end, true);
                if (end > start) FadeLoop(ch, start, end);
                ch.setPaused(false);
                return ch;
            }
            catch (Exception ex)
            {
                Plugin.LogDebug("Loop " + name + " failed: " + ex.Message);
                return null;
            }
        }

        // The source is seamless, including at the wrap. Fade only at the two
        // physical boundaries of the gesture, never between beats.
        private static void FadeLoop(FMOD.Channel ch, ulong start, ulong end)
        {
            ulong edge = Math.Min((ulong)(_sampleRate / 100), (end - start) / 3);
            ch.addFadePoint(start, 0f);
            ch.addFadePoint(start + edge, 1f);
            ch.addFadePoint(end - edge, 1f);
            ch.addFadePoint(end, 0f);
        }

        // If a long prediction has drifted or tempo changed, the warning wins.
        public static bool AlignLoopEnd(FMOD.Channel ch, ulong end)
        {
            if (!_ready) return false;
            try
            {
                if (ch.getDelay(out ulong start, out ulong prior, out _) != FMOD.RESULT.OK || end <= start) return false;
                if (prior == end) return true;
                if (ch.setDelay(start, end, true) != FMOD.RESULT.OK) return false;
                ch.removeFadePoints(start, Math.Max(end, prior));
                FadeLoop(ch, start, end);
                return true;
            }
            catch { return false; }
        }

        /// <summary>Moves the end of a PlayLoop channel to stopAfterSeconds from now, keeping its start.</summary>
        public static bool SetLoopEnd(FMOD.Channel? ch, float stopAfterSeconds)
        {
            if (!_ready || ch == null || stopAfterSeconds <= 0f) return false;
            try
            {
                var c = ch.Value;
                if (c.getDelay(out ulong start, out _, out _) != FMOD.RESULT.OK) return false;
                _group.getDSPClock(out _, out ulong clock);
                ulong end = clock + (ulong)(stopAfterSeconds * _sampleRate);
                return AlignLoopEnd(c, Math.Max(end, start + 1));
            }
            catch { return false; }
        }

        /// <summary>Stops a channel from PlayLoop (harmless if it already ended).</summary>
        public static void Stop(FMOD.Channel? ch)
        {
            if (ch == null) return;
            try { ch.Value.stop(); } catch { }
        }

        /// <summary>Stops a scheduled cue if it has not started yet. Returns true if it was cancelled.</summary>
        public static bool Cancel(Scheduled s)
        {
            if (s == null || s.Started) return false;
            UpdateStarted(s);
            if (s.Started) return false;
            try { s.Channel.stop(); } catch { }
            Pending.Remove(s);
            return true;
        }

        /// <summary>Stops every cue that has not started yet (pause, stage end).</summary>
        public static void CancelAllPending()
        {
            foreach (var s in Pending)
            {
                UpdateStarted(s);
                if (!s.Started) { try { s.Channel.stop(); } catch { } }
            }
            Pending.Clear();
        }

        public static void StopAll()
        {
            Pending.Clear();
            if (_ready) { try { _group.stop(); } catch { } }
        }

        private static void UpdateStarted(Scheduled s)
        {
            if (s.Started) return;
            try
            {
                _group.getDSPClock(out _, out ulong parentClock);
                if (parentClock >= s.StartClock) s.Started = true;
            }
            catch { s.Started = true; }
        }

        public static void Update()
        {
            if (!_ready || Pending.Count == 0) return;
            for (int i = Pending.Count - 1; i >= 0; i--)
            {
                UpdateStarted(Pending[i]);
                if (Pending[i].Started) Pending.RemoveAt(i);
            }
        }

        public static void Shutdown()
        {
            try
            {
                foreach (var s in Sounds.Values) s.release();
                Sounds.Clear();
                if (_ready) _group.release();
            }
            catch { }
            _ready = false;
        }
    }
}
