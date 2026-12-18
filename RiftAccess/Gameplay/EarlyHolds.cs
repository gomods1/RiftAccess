using System;
using System.Collections.Generic;
using RhythmRift;
using Shared.RhythmEngine;
using RiftAccess.Audio;
using RiftAccess.Core;

namespace RiftAccess.Gameplay
{
    internal static partial class LaneCues
    {
        // Without speech, a 29-beat scratch starts before the note appears on a nine-row
        // board. Index only fixed Wyrm spawns in the game's current in-memory chart.
        // No guessed lanes for random events. No files loaded or chart data saved.
        private sealed class FutureHold
        {
            public float Spawn, Head;
            public int Lane, Beats;
            public bool Coarse;
            public HoldPreview Preview;
        }

        private const int WyrmHeadId = 7794;
        private static readonly List<FutureHold> Future = new List<FutureHold>();
        private static Beatmap _holdMap;
        private static RRBeatmapPlayer _holdPlayer;
        private static float _mapStart, _searchAfter;
        private static bool _forecastFailed;

        private static void ClearForecast()
        {
            foreach (var item in Future) item.Preview?.Cancel();
            Future.Clear();
            _holdMap = null;
        }

        private static void PauseForecast()
        {
            foreach (var item in Future)
                if (item.Preview != null)
                {
                    item.Preview.Cancel();
                    item.Preview.Clock.Reset();
                }
        }

        private static void IndexHolds(Beatmap map, float start, int rows, int columns)
        {
            ClearForecast();
            _holdMap = map;
            _mapStart = start;
            if (map.BeatmapEvents == null) return;
            var earlier = new float[columns];
            for (int i = 0; i < columns; i++) earlier[i] = float.NegativeInfinity;
            foreach (var ev in map.BeatmapEvents)
            {
                if (ev.type != "SpawnEnemy" || ev.GetFirstEventDataAsInt("EnemyId") != WyrmHeadId) continue;
                int lane = RRGridView.GetLaneGridXValue((BeatTrackLaneDesignation)ev.track);
                if (lane < 0 || lane >= columns) continue;
                float spawn = (float)ev.startBeatNumber;
                int length = UnityEngine.Mathf.RoundToInt((float)ev.endBeatNumber - spawn);
                if (!IsFinite(spawn) || length < 2) continue;
                var item = new FutureHold
                {
                    Spawn = start + spawn, Lane = lane, Beats = HoldPattern.WyrmBeats(length),
                    Head = HoldPattern.WyrmArrival(start, spawn, rows)
                };
                Future.Add(item);
            }
            Future.Sort((a, b) => a.Spawn.CompareTo(b.Spawn));
            foreach (var item in Future)
            {
                // A later warning can start counting first. Give it a distinct
                // coarser bed so the short stroke can finish over the long one.
                item.Coarse = new HoldPattern(item.Head, 0, item.Beats, HoldCalls.Enabled).OverlapsEarlierWarning(earlier[item.Lane]);
                earlier[item.Lane] = item.Head;
            }
            if (Future.Count != 0) Plugin.LogDebug($"indexed {Future.Count} holds at {start:0.000}, rows={rows}");
        }

        private static void ForeseeHolds(RREnemyController c, FmodTimeCapsule ftc, int columns)
        {
            if (_forecastFailed) return;
            if (c.Beatmap == null || !ModConfig.CuesEnabled.Value || ModConfig.HoldPreviewVolume.Value <= 0)
            {
                if (_holdMap != null) ClearForecast();
                return;
            }
            try
            {
                if (_holdPlayer == null)
                {
                    if (LastUpdateTime < _searchAfter) return;
                    _searchAfter = LastUpdateTime + .5f;
                    _holdPlayer = UnityEngine.Object.FindObjectOfType<RRBeatmapPlayer>();
                }
                if (_holdPlayer == null || !_holdPlayer.HasActiveBeatmap) return;
                float start = _holdPlayer.CurrentBeatmapStartBeatNum;
                if (_holdMap != c.Beatmap || Math.Abs(_mapStart - start) > .025f)
                {
                    var grid = _grid(c);
                    if (grid == null || grid.NumRows < 2) return;
                    IndexHolds(c.Beatmap, start, grid.NumRows, columns);
                }
                float lead = Math.Max(0f, ModConfig.LeadBeats.Value);
                float now = ftc.TrueBeatNumber;
                for (int i = Future.Count - 1; i >= 0; --i)
                {
                    var f = Future[i];
                    if (now > f.Spawn + .15f)
                    {
                        if (f.Preview?.Playing == true) Plugin.LogDebug($"unconfirmed hold prediction at {f.Head:0.000}");
                        f.Preview?.Cancel();
                        Future.RemoveAt(i);
                        continue;
                    }
                    if (f.Preview != null && !f.Preview.Matches(f.Head, lead, f.Lane))
                    {
                        f.Preview.Cancel();
                        f.Preview = null;
                    }
                    float first = new HoldPattern(f.Head, lead, f.Beats, HoldCalls.Enabled).Start;
                    // Defer all ordinary notes to the actual live enemy. A scratch is
                    // ever started here only if its slot arrives before the spawn.
                    if (f.Preview == null)
                    {
                        if (first - now > 8f || ToneSeconds(c, ftc, first) > ScheduleHorizon) continue;
                        f.Preview = new HoldPreview(f.Head, lead, f.Lane, f.Beats, f.Coarse);
                    }
                    Place(f.Lane, columns, out float pan, out string side, out _);
                    UpdatePreview(c, ftc, f.Preview, side, pan, columns);
                }
            }
            catch (Exception ex)
            {
                ClearForecast();
                _forecastFailed = true;
                Plugin.LogDebug("Earlier hold data unavailable, using live notes: " + ex.Message);
            }
        }

        private static HoldPreview ClaimPreview(float head, float lead, int lane, int duration, HoldClock clock)
        {
            for (int i = 0; i < Future.Count; i++)
            {
                var item = Future[i];
                if (item.Lane != lane || Math.Abs(item.Head - head) >= .025f) continue;
                Future.RemoveAt(i);
                if (item.Beats == duration && item.Preview != null && item.Preview.Matches(head, lead, lane))
                {
                    if (item.Preview.Playing) Plugin.LogDebug($"confirmed early scratch lane={lane} head={head:0.000}");
                    return item.Preview;
                }
                item.Preview?.Cancel();
                return new HoldPreview(head, lead, lane, duration, item.Coarse, clock);
            }
            return new HoldPreview(head, lead, lane, duration, false, clock);
        }
    }
}
