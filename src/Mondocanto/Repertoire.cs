// Copyright 2026 🪿 MAXIMUM GOOSE LABORATORY
// SPDX-License-Identifier: Apache-2.0

namespace Mondocanto
{
    /// <summary>
    /// Lantern Prelude and Lantern Cadence, the pieces that ship with Mondocanto, and Lantern
    /// Stride and Lantern Strings, studies for the pianist's hands and the section's bow that are
    /// not in the rotation.
    /// </summary>
    public static class Repertoire
    {
        public const string PreludeId = "lantern-prelude";
        public const string CadenceId = "lantern-cadence";
        public const string StrideId = "lantern-stride";
        public const string StringsId = "lantern-strings";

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
                    new Voice { Id = "piano-bass", Timbre = Timbre.Piano, EnterAtLevel = 0, Hand = PianoHand.Left },
                    new Voice { Id = "piano-melody", Timbre = Timbre.Piano, EnterAtLevel = 0, Priority = 2, Hand = PianoHand.Right },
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
            // Horn, bars 5–8, in two breaths of two bars each.
            notes.Add(N(3, 50, 64, 4, 78, Articulation.Tenuto));           // D3
            notes.Add(N(3, 57, 68, 4, 82, Articulation.Tenuto));           // A3
            notes.Add(N(3, 62, 72, 8, 86, Articulation.Accent));           // D4
            notes.Add(N(3, 60, 80, 8, 80, Articulation.Tenuto));           // C4
            notes.Add(N(3, 57, 88, 7, 76, Articulation.Legato));           // A3, then a breath before bar 7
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

        /// <summary>
        /// Lantern Stride, a four-bar study for the hands in D minor. The left hand strides from
        /// a low bass note to a chord two octaves up on every beat, so it leaves each key early
        /// to make the leap. In bar 3 the right hand flourishes in widening leaps until the last
        /// one, A4 to A7, cannot be travelled in a thirty-second note: the page reports it and
        /// the hand arrives late. Both hands end on a chord wider than one hand reaches, rolled.
        /// It is not in the rotation.
        /// </summary>
        public static Score LanternStride()
        {
            const int q = 8; // ticks per quarter: one tick is a thirty-second note
            var score = new Score
            {
                Id = StrideId,
                Title = "Lantern Stride",
                Divisions = q,
                BeatsPerBar = 4,
                TempoBpm = 100,
                LengthTicks = 128,
                Voices = new[]
                {
                    new Voice { Id = "piano-left", Timbre = Timbre.Piano, EnterAtLevel = 0, Hand = PianoHand.Left },
                    new Voice { Id = "piano-right", Timbre = Timbre.Piano, EnterAtLevel = 0, Priority = 2, Hand = PianoHand.Right },
                },
                Phrases = new[]
                {
                    new PhraseMark { Start = 0, End = 128, DynamicFromPerMille = 900, DynamicToPerMille = 1100 },
                },
                Pedals = new[]
                {
                    new PedalMark { Start = 96, End = 128 },
                },
            };
            var notes = new System.Collections.Generic.List<ScoreNote>();
            // Left hand: bass on beats 1 and 3, chord on beats 2 and 4.
            int[] bass = { 38, 33, 31, 38, 33, 40 };                       // D2 A1 G1 D2 A1 E2
            int[][] chords =
            {
                new[] { 53, 57, 62 },                                      // F3 A3 D4
                new[] { 50, 55, 58 },                                      // D3 G3 Bb3
                new[] { 49, 52, 55 },                                      // C#3 E3 G3
            };
            for (int bar = 0; bar < 3; bar++)
            {
                long at = bar * 4L * q;
                notes.Add(N(0, bass[bar * 2], at, q, 76, Articulation.Tenuto));
                foreach (int pitch in chords[bar]) notes.Add(N(0, pitch, at + q, q, 60, Articulation.Sustain));
                notes.Add(N(0, bass[bar * 2 + 1], at + 2 * q, q, 72, Articulation.Tenuto));
                foreach (int pitch in chords[bar]) notes.Add(N(0, pitch, at + 3 * q, q, 58, Articulation.Sustain));
            }
            notes.Add(N(0, 26, 96, q, 84, Articulation.Tenuto));           // D1
            notes.Add(N(0, 38, 104, 24, 70, Articulation.Tenuto));         // D2 A2 F3: a tenth and more
            notes.Add(N(0, 45, 104, 24, 64, Articulation.Tenuto));
            notes.Add(N(0, 53, 104, 24, 66, Articulation.Tenuto));
            // Right hand melody.
            notes.Add(N(1, 69, 0, q, 84, Articulation.Legato));            // A4
            notes.Add(N(1, 65, 8, q, 78, Articulation.Legato));            // F4
            notes.Add(N(1, 74, 16, 2 * q, 88, Articulation.Tenuto));       // D5
            notes.Add(N(1, 70, 32, q, 84, Articulation.Legato));           // Bb4
            notes.Add(N(1, 67, 40, q, 78, Articulation.Legato));           // G4
            notes.Add(N(1, 74, 48, q, 86, Articulation.Legato));           // D5
            notes.Add(N(1, 70, 56, q, 80, Articulation.Legato));           // Bb4
            notes.Add(N(1, 69, 64, q, 90, Articulation.Accent));           // A4
            notes.Add(N(1, 73, 72, q, 82, Articulation.Legato));           // C#5
            // The flourish: A4 alternating with A5, D6, A6 and A7 in thirty-seconds.
            int[] flourish = { 69, 81, 69, 86, 69, 93, 69, 105 };
            for (int i = 0; i < flourish.Length; i++)
                notes.Add(N(1, flourish[i], 80 + i, i == flourish.Length - 1 ? 9 : 1, 80, Articulation.Sustain));
            notes.Add(N(1, 74, 96, 32, 92, Articulation.Tenuto));          // D5 A5 F6: a tenth and more
            notes.Add(N(1, 81, 96, 32, 80, Articulation.Tenuto));
            notes.Add(N(1, 89, 96, 32, 86, Articulation.Tenuto));
            score.Notes = notes.ToArray();
            return score;
        }

        /// <summary>
        /// Lantern Strings, a four-bar study for the section's bow in D minor. Bar 1 is a détaché
        /// run of sixteenths at 160 bpm: 93.75 ms apart, faster than the bow's 120 ms change, so the
        /// page reports three bow changes and the section arrives late, the lateness carrying until
        /// the long A4 lets it catch up. Bar 2 is a legato slur on one bow, bar 3 a divisi chord two
        /// desks share, and bar 4 a divisi slur: none asks a bow change the bow cannot make. It is
        /// not in the rotation.
        /// </summary>
        public static Score LanternStrings()
        {
            const int div = 4;
            var score = new Score
            {
                Id = StringsId,
                Title = "Lantern Strings",
                Divisions = div,
                BeatsPerBar = 4,
                TempoBpm = 160,
                LengthTicks = 64,
                Voices = new[]
                {
                    new Voice { Id = "strings", Timbre = Timbre.Strings, EnterAtLevel = 0, Priority = 1 },
                },
                Phrases = new[]
                {
                    new PhraseMark { Start = 0, End = 64, DynamicFromPerMille = 900, DynamicToPerMille = 1100 },
                },
            };
            var notes = new System.Collections.Generic.List<ScoreNote>();
            // Bar 1: a détaché run too fast for the bow, then a long note that lets it catch up.
            notes.Add(N(0, 62, 0, 1, 80, Articulation.Sustain));          // D4
            notes.Add(N(0, 64, 1, 1, 80, Articulation.Sustain));          // E4
            notes.Add(N(0, 65, 2, 1, 80, Articulation.Sustain));          // F4
            notes.Add(N(0, 67, 3, 1, 80, Articulation.Sustain));          // G4
            notes.Add(N(0, 69, 8, 8, 80, Articulation.Sustain));          // A4
            // Bar 2: a legato slur, one bow from the A4 through to the D4.
            notes.Add(N(0, 65, 16, 4, 80, Articulation.Legato));          // F4
            notes.Add(N(0, 64, 20, 4, 80, Articulation.Legato));          // E4
            notes.Add(N(0, 62, 24, 8, 80, Articulation.Legato));          // D4
            // Bar 3: a divisi chord, two desks, each bowing its own note.
            notes.Add(N(0, 62, 32, 16, 76, Articulation.Sustain));        // D4
            notes.Add(N(0, 69, 32, 16, 72, Articulation.Sustain));        // A4
            // Bar 4: a divisi slur to close.
            notes.Add(N(0, 62, 48, 16, 80, Articulation.Legato));         // D4
            notes.Add(N(0, 65, 48, 16, 76, Articulation.Legato));         // F4
            score.Notes = notes.ToArray();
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
