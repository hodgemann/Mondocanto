# Mondocanto 0.1.0

One performer for a written score.

A score is integer musical time: ticks per quarter, notes with a MIDI pitch and velocity,
voices, and phrase marks. Phrase dynamics are parts per thousand of the written velocity.
1000 leaves the note as written. 2000 is twice as loud.

## Hearing it

Lantern Prelude and Lantern Cadence ship with Mondocanto.

```bash
dotnet run --project src/Mondocanto.Cli -- render --out lantern.wav
dotnet run --project src/Mondocanto.Cli -- render --out lantern-calm.wav --level 0 --expression 0
dotnet run --project src/Mondocanto.Cli -- render --out lantern-long.wav --seconds 60 --seed 7
```

The default file is one pass of Lantern Prelude at level 3, every voice, and expression 40.
`--seconds` continues into Lantern Cadence and then loops the two pieces.

Level 0 is piano. Level 1 adds strings, level 2 adds horn, and level 3 adds bells.

Expression 0 plays the page in time, and chords start together. Expression 100 eases each
phrase forward, ritards into the cadence, and rolls a chord upward from low to high. That
roll is 40 ms. A higher expression scales the same reading.

Intensity chooses which voices play. Each voice names the level at which it enters. Higher
intensity also plays closer to the page.

The same seed, score, expression, intensity and sample rate produce the same samples. A
different seed changes how deeply each phrase breathes.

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
