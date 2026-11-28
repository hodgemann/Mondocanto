# Mondocanto

One performer for a written score. Version 0.1.0.

This repository is private. It is not published.

## Licence

Mondocanto is licensed under the [Apache License, Version 2.0](https://www.apache.org/licenses/LICENSE-2.0),
reproduced in [LICENSE](LICENSE). That license is permissive: you may use Mondocanto in a
commercial product, including a game offered for sale, provided you keep the license and
the copyright notice with the copy you ship.

Copyright 2026 🪿 MAXIMUM GOOSE LABORATORY. See [NOTICE](NOTICE).

## What a performance is

A score is integer musical time: ticks per quarter, notes with a MIDI pitch and velocity,
voices, and phrase marks. Phrase dynamics are parts per thousand of the written velocity.
1000 leaves the note as written. There is no ceiling.

`Performer.Realize` reads that score with a `PerformancePlan`:

- **Expression 0** plays the page in time. Chords start together.
- **Expression 100** is the house reading: each phrase eases forward and ritards into its
  cadence, and a chord rolls upward from low to high. The roll at expression 100 is 40 ms.
  That number is the gesture, not a limit. Expression 200 rolls twice as far.
- **Intensity** decides which voices play. A voice names the level at which it enters.
  Higher intensity also plays more in time: rubato and the roll are scaled by
  `1000 / (1000 + 180 × level)`.
- The same seed, score, expression, intensity and sample rate always produce the same samples.
  A different seed changes how deeply each phrase breathes. It does not change the pitches.

Content problems (a missing voice, a pitch outside MIDI 0..127, a non-positive duration)
come back as diagnostics. The performer does not throw them and does not drop extra notes
to fit a quota.

The WAV writer refuses to replace an existing file. A performance that does not fit in the
WAV format's 32-bit size field is refused rather than cut short.

## Hearing it

The house repertoire is two original pieces, **Lantern Prelude** and **Lantern Cadence**.
They are not arrangements of an existing work.

```bash
dotnet run --project src/Mondocanto.Cli -- render --out lantern.wav
dotnet run --project src/Mondocanto.Cli -- render --out lantern-calm.wav --level 0 --expression 0
dotnet run --project src/Mondocanto.Cli -- render --out lantern-long.wav --seconds 60 --seed 7
```

The default file is one pass of Lantern Prelude at level 3 (every voice) and expression 40.
`--seconds` continues into Lantern Cadence and then loops the two pieces.

Level 0 is piano, 1 adds strings, 2 adds horn, 3 adds bells.

`Rotation` can skip the current piece or remove a piece from the rest of the rotation.
Playback follows `Conductor.Skip` and `Conductor.Remove`. The conductor copies the list it is
given, so later edits to that list are not what is sounding.

## Build

The library targets `netstandard2.1` (C# 9). The command-line tool and the tests target
the .NET 10 SDK named in `global.json`.

```bash
dotnet test
```

## Layout

| Path | Contents |
| --- | --- |
| `src/Mondocanto` | score, performer, conductor, synthesizer, WAV writer, house repertoire |
| `src/Mondocanto.Cli` | `mondocanto render` |
| `tests/Mondocanto.Tests` | performer, conductor, synthesizer, and WAV tests |

## What this version does not do

It does not play a public-domain classical catalogue, a sampled orchestra, or a
listener-supplied playlist. The four timbres are additive voices (piano, strings, horn, bell)
so the timing can be heard and tested. A later version can replace the synthesizer without
changing the score or the performer.
