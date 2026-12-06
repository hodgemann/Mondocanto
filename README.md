# Mondocanto 0.3.0

One performer for a written score.

A score is integer musical time: ticks per quarter, notes with a MIDI pitch, velocity and
articulation, voices, phrase marks, tempo marks and pedal marks. Phrase dynamics are parts
per thousand of the written velocity. 1000 leaves the note as written. 2000 is twice as loud.

Tempo marks (`TempoMark`) ramp the written tempo in parts per thousand: 500 is half speed,
2000 twice as fast. They are the page, so they apply at every expression, including 0.
Pedal marks (`PedalMark`) sustain piano voices: a note whose written release falls inside
the window rings until the pedal lifts, and a restrike of the same pitch damps the previous
note at the new attack. A voice's `Priority` ranks it at a shared onset: with the Lead gesture
the highest rank speaks first and lower ranks wait behind it; at expression 0, or with Lead
isolated out, every rank stays on the written attack.

## Hearing it

Lantern Prelude and Lantern Cadence ship with Mondocanto.

```bash
dotnet run --project src/Mondocanto.Cli -- render --out lantern.wav
dotnet run --project src/Mondocanto.Cli -- render --out lantern-calm.wav --level 0 --expression 0
dotnet run --project src/Mondocanto.Cli -- render --out lantern-long.wav --seconds 60 --seed 7
dotnet run --project src/Mondocanto.Cli -- render --out lantern-lead.wav --isolate lead --expression 200
```

The default file is one pass of Lantern Prelude at level 3, every voice, and expression 40.
`--seconds` continues into Lantern Cadence and then loops the two pieces.

Level 0 is piano. Level 1 adds strings, level 2 adds horn, and level 3 adds bells.

Expression 0 plays the page: written tempo and pedal marks still apply, but the interpretive
gestures are identity. Expression 100 is the full house reading — each phrase eases forward
and ritards into the cadence, chords roll upward from low to high (40 ms before the phrase's
own share), the melody speaks ahead of the accompaniment, piano chords are voiced top-bright
and inner-soft, tenuto notes lean, and accents and legato hold a little past the written
release. A higher expression scales the same reading further; there is no upper cap.

Intensity chooses which voices play. Each voice names the level at which it enters. Higher
intensity also plays closer to the page.

The same seed, score, expression, intensity, sample rate and gesture set produce the same
samples. A different seed changes how deeply each phrase breathes and how widely each phrase
rolls its chords.

## Gestures

The interpretive gestures are flags on `PerformancePlan.Gestures` (`HouseGestures`): Rubato,
Roll, Lead, Voicing, Tenuto and Agogic. The default is All. Written marks — tempo, pedal,
phrase dynamics, articulation — are the page and always apply.

`--isolate` renders a subset for listening comparisons, comma-separated:

```bash
--isolate lead              # melody lead only, scaled by --expression
--isolate roll              # chord roll only
--isolate voicing,tenuto,agogic
--isolate none              # the page with no interpretive gesture
```

At expression 100 and intensity response 1000 (level 0) the melody lead is 20 ms per priority
rank. Higher intensity plays closer to the page and scales the lead down, so for a clean
timing series use level 0: `--isolate lead --level 0 --expression 50/200/600` gives
10/40/120 ms per rank — a series for judging which timing scale is perceptually relevant.

Skip and remove follow `Conductor.Skip` and `Conductor.Remove`. The conductor copies the
list it is given.

An existing WAV file is left where it is.

## Install

### Prerequisites

- **Git**
- **.NET 10 SDK** (`10.0.100` or later, as pinned in `global.json` with `rollForward: latestFeature`)

While the core library (`src/Mondocanto`) targets `netstandard2.1`, both `src/Mondocanto.Cli` and `tests/Mondocanto.Tests` target `net10.0`.

On Windows, install the .NET 10 SDK with `winget` or from the [official .NET downloads page](https://dotnet.microsoft.com/download/dotnet/10.0):

```powershell
winget install Microsoft.DotNet.SDK.10
```

Verify the SDK is available:

```bash
dotnet --list-sdks
```

### Clone and verify

No separate initialization script is required; NuGet packages are restored automatically on build or test:

```bash
git clone https://github.com/hodgemann/Mondocanto.git
cd Mondocanto
dotnet test
```

## Build

The library targets `netstandard2.1`. The command-line tool and the tests target `net10.0` and use the .NET SDK in `global.json`.

```bash
dotnet build
dotnet test
```

## Layout

| Path | Contents |
| --- | --- |
| `src/Mondocanto` | score, performer, conductor, synthesizer, WAV writer, repertoire |
| `src/Mondocanto.Cli` | `mondocanto render` |
| `tests/Mondocanto.Tests` | performer, conductor, synthesizer, and WAV tests |

## Licence

Mondocanto is licensed under the [Apache License, Version 2.0](LICENSE).

Copyright 2026 🪿 MAXIMUM GOOSE LABORATORY.
