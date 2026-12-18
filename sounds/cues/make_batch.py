"""Writes batch.json for genny-reloaded: the Rift Access cue set.

Lane cues have no pitch (drums, scrapes, noise) so they never clash with the song's key.
Families (each one its own timbre, so the kind of cue is clear even in mono):
  tap_*      short hit, press now+lead. Each lane its own drum: left a low tom + djembe bass thump (all
             below 1.5 kHz), middle a cajon slap with snare wires, right a high vinyl-style scratch
             (forward and back sweep of noise, all above 1.5 kHz): three separate bands.
  heart_*    the lane's tap + a tambourine shake: food and hearts.
  hold_*     the lane tap with a rush of air to identify the hold warning.
  hold_loop and release_* are fallbacks. See sounds/hold-preview/render.py for the
             advance scratch, quiet held layer and release tick.
  dodge_*    a noise whoosh with the lane's drum under it: boss attack, dodge.
  *_up / *_down  boss and minigame directions without a lane: the middle sound with a rising or falling zipper.
  click, vibe_ready, warning, vibe_on, locked / unlocked (the game's input lockout).
Run: python sounds/cues/make_batch.py && genny-reloaded render sounds/cues/batch.json --quiet
"""
import json, os

LANES = ("left", "mid", "right")
FADE = lambda out: {"type": "fade", "out": out}
MONO = {"type": "mono"}


def scratch(at=0.0, gain=1.0):
    """A record scratch: bandpassed noise swept up (forward) then down (back)."""
    def half(t, dur, a, b, g):
        return {"type": "sfx", "kind": "noise", "at": t, "gain": g,
                "params": {"dur": dur, "color": "white", "attack": 0.002},
                "fx": [{"type": "sweep", "kind": "bandpass", "start": a, "end": b, "q": 2.5},
                       {"type": "highpass", "cutoff": 1500, "order": 2}, FADE(0.015)]}
    return [half(at, 0.06, 1700, 3800, gain), half(at + 0.065, 0.07, 3400, 1600, gain * 0.85)]


def tap_layers(side):
    if side == "left":
        low = [{"type": "lowpass", "cutoff": 1500}]
        return [{"type": "drum", "kind": "kit_tom_low", "fx": low},
                {"type": "drum", "kind": "djembe", "params": {"stroke": "bass"}, "gain": 0.25, "fx": low}]
    if side == "mid":
        return [{"type": "drum", "kind": "cajon", "params": {"stroke": "snare"}}]
    return scratch()


def zipper(direction, gain=0.6, at=0.02):
    return {"type": "sfx", "kind": "zipper", "at": at, "gain": gain,
            "params": {"direction": direction, "dur": 0.16}, "fx": [FADE(0.04)]}


def air_in(at=0.04, gain=0.7):
    """The start of the hold's air: a quick rising rush that the hold_loop carries on."""
    return {"type": "sfx", "kind": "whoosh", "at": at, "gain": gain,
            "params": {"dur": 0.3, "low": 500, "high": 2200, "direction": "up"},
            "fx": [{"type": "bandpass", "center": 1300, "q": 0.8}]}


def let_go(side):
    """Let go: a cork pop and a bright double tick (the air stops at the same moment)."""
    pop = {"left": 380, "mid": 560, "right": 800}[side]
    tick = {"left": 1800, "mid": 2400, "right": 3000}[side]
    return [{"type": "sfx", "kind": "pop", "params": {"freq": pop}, "gain": 1.0},
            {"type": "sfx", "kind": "blip", "at": 0.03, "params": {"freq": tick, "dur": 0.035}, "gain": 0.45},
            {"type": "sfx", "kind": "blip", "at": 0.09, "params": {"freq": round(tick * 1.5), "dur": 0.035}, "gain": 0.4}]

sounds = []
for side in LANES:
    sounds.append({"out": f"tap_{side}.wav", "duration": 0.32, "layers": tap_layers(side), "fx": [FADE(0.15), MONO]})
    sounds.append({"out": f"heart_{side}.wav", "duration": 0.6,
                   "layers": tap_layers(side) + [
                       {"type": "drum", "kind": "tambourine", "at": 0.05, "gain": 0.55, "params": {"decay": 0.35},
                        "fx": [{"type": "lowpass", "cutoff": 5000}]}],
                   "fx": [{"type": "lowpass", "cutoff": 4500}, {"type": "reverb", "mix": 0.1, "size": 0.3}, FADE(0.2), MONO]})
    sounds.append({"out": f"hold_{side}.wav", "duration": 0.4, "layers": tap_layers(side) + [air_in()],
                   "fx": [FADE(0.1), MONO]})
    sounds.append({"out": f"release_{side}.wav", "duration": 0.25, "layers": let_go(side),
                   "fx": [{"type": "lowpass", "cutoff": 5000}, FADE(0.08), MONO]})
    sounds.append({"out": f"dodge_{side}.wav", "duration": 0.4,
                   "layers": [{"type": "sfx", "kind": "whoosh", "params": {"dur": 0.25, "low": 250, "high": 2400}, "gain": 0.8}]
                             + [dict(l, gain=round(l.get("gain", 1.0) * 0.5, 3)) for l in tap_layers(side)],
                   "fx": [FADE(0.15), MONO]})

# Directions without a lane (boss battles, minigames): the middle sound plus a rising or falling zipper.
for d in ("up", "down"):
    sounds.append({"out": f"tap_{d}.wav", "duration": 0.35,
                   "layers": tap_layers("mid") + [zipper(d)], "fx": [FADE(0.15), MONO]})
    sounds.append({"out": f"hold_{d}.wav", "duration": 0.45,
                   "layers": tap_layers("mid") + [zipper(d, gain=0.5), air_in(at=0.1)],
                   "fx": [FADE(0.15), MONO]})
    sounds.append({"out": f"dodge_{d}.wav", "duration": 0.4,
                   "layers": [{"type": "sfx", "kind": "whoosh", "params": {"dur": 0.25, "low": 250, "high": 2400, "direction": d}, "gain": 0.8},
                              zipper(d, gain=0.45, at=0.0)],
                   "fx": [FADE(0.15), MONO]})

sounds += [
    # Air blowing through a tube, from the hold cue until it is time to let go (looped); pulsing four times a
    # second so it stays audible over the music. Pitched per lane at runtime (moves the air band).
    {"out": "hold_loop.wav", "duration": 2.0,
     "layers": [{"type": "sfx", "kind": "noise", "params": {"dur": 2.3, "color": "pink", "attack": 0.01},
                 "fx": [{"type": "bandpass", "center": 1300, "q": 2.0}]},
                {"type": "sfx", "kind": "wind_howl", "params": {"dur": 2.3, "gust": 0.15, "seed": 3}, "gain": 0.5,
                 "fx": [{"type": "highpass", "cutoff": 500}]}],
     "fx": [{"type": "tremolo", "rate": 4, "depth": 0.45}, {"type": "lowpass", "cutoff": 4000},
            {"type": "loop", "crossfade": 0.25}, MONO], "trim": False, "max_loudness": -12},
    {"out": "click.wav", "duration": 0.12,
     "layers": [{"type": "drum", "kind": "woodblock", "params": {"tune": 1800}, "gain": 0.8},
                {"type": "sfx", "kind": "click", "gain": 0.4}],
     "fx": [FADE(0.06), MONO]},
    {"out": "vibe_ready.wav",
     "layers": [{"type": "seq", "inst": "vibraphone", "steps": "C5:0.07 G5:0.07 C6:0.07 G6:0.35", "vel": 0.6},
                {"type": "sfx", "kind": "riser", "params": {"dur": 0.35}, "gain": 0.25}],
     "fx": [{"type": "reverb", "mix": 0.25, "size": 0.5}, MONO]},
    {"out": "warning.wav",
     "layers": [{"type": "sfx", "kind": "heartbeat", "params": {"dur": 0.7, "rate": 1.4}, "gain": 0.9},
                {"type": "seq", "inst": "square_lead", "steps": "D4:0.12 -:0.04 A3:0.2", "vel": 0.6, "gain": 0.9,
                 "fx": [{"type": "lowpass", "cutoff": 1800}]}],
     "max_loudness": -10, "fx": [MONO]},
    # The game locked the lane keys (too many presses with nothing to hit): a heavy latch and a low buzz.
    {"out": "locked.wav", "duration": 0.45,
     "layers": [{"type": "sfx", "kind": "click", "params": {"tone": 900}, "gain": 0.9},
                {"type": "sfx", "kind": "error", "at": 0.03, "params": {"freq": 150, "dur": 0.3}, "gain": 0.6,
                 "fx": [{"type": "lowpass", "cutoff": 1400}]}],
     "max_loudness": -11, "fx": [FADE(0.12), MONO]},
    # The keys work again: a light key click and a soft rising two-note.
    {"out": "unlocked.wav", "duration": 0.4,
     "layers": [{"type": "sfx", "kind": "click", "params": {"tone": 2600}, "gain": 0.6},
                {"type": "sfx", "kind": "success", "at": 0.04, "params": {"freq": "A5", "up": 5, "wave": "sine"}, "gain": 0.5}],
     "max_loudness": -13, "fx": [FADE(0.12), MONO]},
    {"out": "vibe_on.wav",
     "layers": [{"type": "sfx", "kind": "powerup", "gain": 0.6},
                {"type": "synth", "inst": "warm_pad", "notes": "C4:maj", "dur": 0.4, "gain": 0.4}],
     "fx": [MONO]},
]

for snd in sounds:
    if snd["out"].split("_")[0] in ("tap", "heart", "hold", "dodge") and snd["out"] != "hold_loop.wav":
        snd["max_loudness"] = -12
batch = {"out_dir": "sounds/cues", "normalize": -1, "sounds": sounds}
with open(os.path.join(os.path.dirname(__file__), "batch.json"), "w") as f:
    json.dump(batch, f, indent=1)
print(len(sounds), "sounds")
