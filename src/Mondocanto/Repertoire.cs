// Copyright 2026 🪿 MAXIMUM GOOSE LABORATORY
// SPDX-License-Identifier: Apache-2.0

namespace Mondocanto
{
    /// <summary>
    /// Lantern Prelude and Lantern Cadence, the pieces that ship with Mondocanto.
    /// </summary>
    public static class Repertoire
    {
        public const string PreludeId = "lantern-prelude";
        public const string CadenceId = "lantern-cadence";

        public static Rotation Pieces()
        {
            var rotation = new Rotation();
            rotation.Add(LanternPrelude());
            rotation.Add(LanternCadence());
            return rotation;
        }

        public static Conductor Start(int seed, int intensity, int expression, int sampleRate)
        {
            if (sampleRate <= 0) sampleRate = HouseStyle.DefaultSampleRate;
            return new Conductor(Pieces(), new PerformancePlan(seed, intensity, expression, sampleRate));
        }

        public static Score LanternPrelude()
        {
            const int div = 4;
            var score = new Score
            {
                Id = PreludeId,
                Title = "Lantern Prelude",
                Divisions = div,
                BeatsPerBar = 4,
                TempoBpm = 72,
                LengthTicks = 128,
                Voices = new[]
                {
                    new Voice { Id = "piano-bass", Timbre = Timbre.Piano, EnterAtLevel = 0 },
                    new Voice { Id = "piano-melody", Timbre = Timbre.Piano, EnterAtLevel = 0, Priority = 2 },
                    new Voice { Id = "strings", Timbre = Timbre.Strings, EnterAtLevel = 1, Priority = 1 },
                    new Voice { Id = "horn", Timbre = Timbre.Horn, EnterAtLevel = 2, Priority = 1 },
                    new Voice { Id = "bell", Timbre = Timbre.Bell, EnterAtLevel = 3 },
                },
                Phrases = new[]
                {
                    new PhraseMark { Start = 0, End = 64, DynamicFromPerMille = 850, DynamicToPerMille = 1000 },
                    new PhraseMark { Start = 64, End = 128, DynamicFromPerMille = 1000, DynamicToPerMille = 1200 },
                },
                // The bass rings under the whole prelude; each restrike damps the same string.
                Pedals = new[]
                {
                    new PedalMark { Start = 0, End = 128, Voice = 0 },
                },
            };
            var notes = new System.Collections.Generic.List<ScoreNote>();
            for (int bar = 0; bar < 8; bar++)
            {
                long at = bar * 16L;
                notes.Add(N(0, 38, at, 8, 72, Articulation.Tenuto));       // D2
                notes.Add(N(0, 45, at + 8, 8, 68, Articulation.Tenuto));   // A2
                notes.Add(N(2, 50, at, 16, 52, Articulation.Legato));      // D3
                notes.Add(N(2, 57, at, 16, 48, Articulation.Legato));      // A3
            }
            // Piano melody, D natural minor.
            notes.Add(N(1, 62, 0, 8, 84, Articulation.Legato));            // D4
            notes.Add(N(1, 65, 8, 8, 80, Articulation.Legato));            // F4
            notes.Add(N(1, 69, 16, 8, 86, Articulation.Legato));           // A4
            notes.Add(N(1, 65, 24, 8, 78, Articulation.Legato));           // F4
            notes.Add(N(1, 64, 32, 8, 82, Articulation.Tenuto));           // E4
            notes.Add(N(1, 62, 40, 8, 76, Articulation.Legato));           // D4
            notes.Add(N(1, 60, 48, 16, 74, Articulation.Tenuto));          // C4
            notes.Add(N(1, 69, 64, 4, 90, Articulation.Accent));           // A4
            notes.Add(N(1, 70, 68, 4, 88, Articulation.Legato));           // Bb4
            notes.Add(N(1, 69, 72, 8, 84, Articulation.Tenuto));           // A4
            notes.Add(N(1, 67, 80, 8, 80, Articulation.Legato));           // G4
            notes.Add(N(1, 65, 88, 8, 78, Articulation.Legato));           // F4
            notes.Add(N(1, 64, 96, 4, 86, Articulation.Accent));           // E4
            notes.Add(N(1, 65, 100, 4, 82, Articulation.Legato));          // F4
            notes.Add(N(1, 64, 104, 8, 80, Articulation.Tenuto));          // E4
            notes.Add(N(1, 62, 112, 16, 90, Articulation.Tenuto));         // D4
            // Horn, bars 4–7.
            notes.Add(N(3, 50, 64, 4, 78, Articulation.Tenuto));           // D3
            notes.Add(N(3, 57, 68, 4, 82, Articulation.Tenuto));           // A3
            notes.Add(N(3, 62, 72, 8, 86, Articulation.Accent));           // D4
            notes.Add(N(3, 60, 80, 8, 80, Articulation.Tenuto));           // C4
            notes.Add(N(3, 57, 88, 8, 76, Articulation.Legato));           // A3
            notes.Add(N(3, 58, 96, 8, 84, Articulation.Tenuto));           // Bb3
            notes.Add(N(3, 57, 104, 8, 78, Articulation.Legato));          // A3
            notes.Add(N(3, 50, 112, 16, 88, Articulation.Tenuto));         // D3
            // Bells on the last two bars.
            notes.Add(N(4, 81, 96, 2, 70, Articulation.Staccato));         // A5
            notes.Add(N(4, 86, 112, 2, 84, Articulation.Staccato));        // D6
            notes.Add(N(4, 81, 120, 2, 64, Articulation.Staccato));        // A5
            score.Notes = notes.ToArray();
            return score;
        }

        public static Score LanternCadence()
        {
            var score = new Score
            {
                Id = CadenceId,
                Title = "Lantern Cadence",
                Divisions = 4,
                BeatsPerBar = 4,
                TempoBpm = 72,
                LengthTicks = 32,
                Voices = new[]
                {
                    new Voice { Id = "piano", Timbre = Timbre.Piano, EnterAtLevel = 0 },
                },
                Phrases = new[]
                {
                    new PhraseMark { Start = 0, End = 32, DynamicFromPerMille = 1100, DynamicToPerMille = 700 },
                },
                // A written ritardando from the F4 onward, so the final chord arrives late and
                // the whole ring stays under the rit.
                TempoMarks = new[]
                {
                    new TempoMark { Start = 8, End = 40, FromPerMille = 1000, ToPerMille = 700 },
                },
                // The final chord rings past the written length. The F4 releases exactly at the
                // pedal downbeat, so it is caught too: it is the minor third of the D chord.
                Pedals = new[]
                {
                    new PedalMark { Start = 16, End = 40, Voice = 0 },
                },
            };
            score.Notes = new[]
            {
                N(0, 45, 0, 8, 80, Articulation.Tenuto),    // A2
                N(0, 50, 0, 8, 76, Articulation.Tenuto),    // D3
                N(0, 57, 0, 8, 74, Articulation.Tenuto),    // A3
                N(0, 65, 8, 8, 78, Articulation.Legato),    // F4
                N(0, 38, 16, 16, 86, Articulation.Tenuto),  // D2
                N(0, 50, 16, 16, 80, Articulation.Tenuto),  // D3
                N(0, 62, 16, 16, 90, Articulation.Tenuto),  // D4
            };
            return score;
        }

        private static ScoreNote N(int voice, int pitch, long start, long duration, int velocity, Articulation art)
        {
            return new ScoreNote
            {
                Voice = voice,
                Pitch = pitch,
                Start = start,
                Duration = duration,
                Velocity = velocity,
                Articulation = art,
            };
        }
    }
}
