# Sample libraries (`--sound sampled`)

`mondocanto render --sound sampled` plays real recorded instrument samples for the four house
timbres. The samples live in `samples/` at the repo root, which is **gitignored** — they are not
part of the Apache-2.0 repository and keep their own licences below. Run
[`scripts/fetch-samples.sh`](../scripts/fetch-samples.sh) once to fetch them; after that, normal use
needs only `--sound sampled`. The default `--sound house` and the opt-in `--sound rich` never read
these files and are unchanged.

The engine decodes WAV itself (PCM 16/24/32-bit integer and 32/64-bit float, mono or stereo averaged
to mono) and reads the sample maps itself (a minimal SFZ reader for the piano, filename scanning for
the orchestral samples). No audio library is linked.

## Piano — Ivy Audio "Piano in 162"

- **Instrument:** Steinway Model B grand piano, chromatically sampled A0–G7.
- **Used:** the close-mic, pedal-on (undamped) takes sustain the note — **5 dynamic levels**
  (pianissimo, piano, mezzo-piano, mezzo-forte, forte) and **2 round-robins** per note, crossfaded
  across velocity so dynamics glide between layers. The close-mic **pedal-off** takes supply the
  recorded **damper fall**: at a note's release (or a pedal lift) the engine splices in the damper
  fall detected in the matching pedal-off take, so a damped note stops with the piano's own recorded
  damper sound rather than a synthetic fade. Pedaled notes ring their full length, then damp.
- **Format:** 44.1 kHz, 24-bit, stereo in the source; converted to mono 24-bit WAV by the fetch
  script (the engine mixes to mono anyway). Both pedal-on and pedal-off folders are converted.
- **Licence:** free of charge for personal and commercial use (Ivy Audio). Credit: *"Piano in 162"
  by Ivy Audio* — <https://ivyaudio.com>.
- **Source:** the official distribution is BitTorrent-only; the fetch script uses the magnet
  `btih:4c1609b3098a309a32b6ce848dc3711b5182d9c9` ("Ivy Audio - Piano in 162 sfz.zip").

## Strings and Horn — VSCO-2-CE

- **Library:** Versilian Studios Chamber Orchestra 2 Community Edition, by Versilian Studios LLC.
- **Used:** `Strings/Cello Section/susvib`, `Strings/Viola Section/susvib`,
  `Strings/Violin Section/susVib`, `Strings/Solo Violin/Arco Vib` (sustained, vibrato — looped with an
  equal-power crossfade for long notes); `Brass/F Horn/sus` (sustained, looped) and `Brass/F Horn/stac`
  (staccato, used for staccato horn notes). The susvib recordings carry one player's deep ~5 Hz
  amplitude vibrato; the engine levels the sustain to a steady section tone (a real section's vibrato
  desynchronizes across desks), keeping the bow catch and the pitch vibrato. Each take's recorded
  release is detected: the sustain loop ends before it (so a long bow never dips into the fade), and a
  note's release follows the recorded bow lift's own amplitude contour — the vibrato smoothed out and
  made monotonic, since a lift only falls — instead of a linear ramp.
- **Format:** 44.1 kHz, 16/24-bit stereo WAV.
- **Licence:** **CC0 1.0 Universal** (public domain dedication). No credit required, but appreciated:
  <https://github.com/sgossner/VSCO-2-CE>.

## Bell — VCSL Tubular Bells

- **Library:** Versilian Community Sample Library, by Versilian Studios LLC.
- **Used:** `Idiophones/Struck Idiophones/Tubular Bells 1` (pp–fff layers, round-robins) and
  `Tubular Bells 2`.
- **Format:** 44.1 kHz, 16/24-bit stereo WAV.
- **Licence:** **CC0 1.0 Universal**. <https://github.com/sgossner/VCSL>.

## Alternate pianos the loader also understands

Not fetched by default; the loader falls back to these if `piano162/` is absent:

- **VCSL Upright Piano, Yamaha** (CC0) — 3 velocity layers × 2 round-robins.
- **VSCO-2-CE Upright Nr1** (CC0) — pp/mf/f × 2 round-robins.
- **Salamander Grand Piano V3** by Alexander Holm (**CC BY 3.0**) — 16 velocity layers, no
  round-robins; if used, credit Alexander Holm and link
  <https://creativecommons.org/licenses/by/3.0/>. The fetch script does not download it.

## Rights summary

The composition recordings above are either CC0 (public domain) or free for personal and commercial
use (Piano in 162). They are fetched from their official sources and are **not redistributed** in
this repository. Each sample set keeps its own licence; the Mondocanto engine code remains
Apache-2.0.