# Cue sounds

Each sound has one meaning, and each kind has its own timbre so it is recognisable in mono or with one ear. Source:
`sounds/cues/make_batch.py` writes `sounds/cues/batch.json` for genny-reloaded; re-render with
`python sounds/cues/make_batch.py && genny-reloaded render sounds/cues/batch.json --quiet`, then build to copy them into
the plugin. All are mono; pan and timing are applied at runtime by FMOD. Lane-coded families are level-matched
(`max_loudness`).

| File | Meaning | Where |
|---|---|---|
| tap_left / tap_mid / tap_right | a hit is due in this lane, one cue lead later. Low drum on the left, snare in the middle, record scratch on the right | lane cues, boss counterattacks, minigame presses |
| tap_up / tap_down | up or down: the snare with a rising or falling zip | boss battles, minigames |
| scratch_* and rake_* | continuous advance scratch, with a second texture for overlapping previews | holds |
| hold_* | lane warning with a short rush of air | song and direction holds |
| touch_* | quiet rustle from press through release | holds |
| lift_* | short dry release tick | completed holds |
| hold_loop and release_* | fallback sounds for older packs | holds |
| heart_* | food or a heart: the lane tap with a high sparkle | health items |
| dodge_* (left, mid, right, up, down) | a boss attack: press this direction to dodge (noise whoosh + low buzz; up and down glide) | boss battles |
| click | exactly the moment to press (optional "Click on the hit beat") | everywhere, and the cue test |
| vibe_ready | vibe power can be activated (vibraphone arpeggio + riser) | Rhythm Rift |
| warning | health at or below the threshold (heartbeat + two falling notes) | Rhythm Rift |
| locked | the game locked the lane keys for 1.5 beats after stray presses (latch click + low buzz) | Rhythm Rift |
| unlocked | the lane keys work again (light click + rising two-note) | Rhythm Rift |
| vibe_on | spare (not used yet) | |

Older sound sets without tap_up / tap_down fall back to the middle sound pitched up (x1.26) or down (x0.79).
F1 ends with a sound guide whose lines play these sounds (HelpMenu).

## Hold preview in 0.3.1

For press H, lead L and hold duration N, the scratch ends at H minus L. It starts N beats earlier for short or speech-free holds. With speech and N greater than four it starts four beats earlier. The release remains H plus N. A Wyrm includes the head in its length. A CheckInput duration already counts held beats.

Render the new textures with `genny-reloaded render sounds/hold-preview/batch.json` then `python sounds/hold-preview/render.py` with NumPy and SciPy installed.
