// Copyright 2026 🪿 MAXIMUM GOOSE LABORATORY
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using System.Linq;

namespace Mondocanto
{
    /// <summary>
    /// Voices a MusicXML chord symbol (<c>&lt;harmony&gt;</c>) into semitone intervals above its root.
    /// Each kind is a set of scale degrees with chromatic alterations; <c>&lt;degree&gt;</c> edits
    /// (add/alter/subtract) act on those degrees, so an added ninth or a flattened fifth lands where
    /// the notation says. The intervals are relative to the root; the reader places them in register
    /// and adds the bass. A kind with no fixed chord (none, an undefined other, an unknown kind) reads
    /// as null so the caller can report it rather than drop it silently.
    /// </summary>
    internal static class HarmonyVoicing
    {
        // The major-scale semitones of degrees 1–7; higher degrees wrap with an octave per seven.
        private static readonly int[] MajorScale = { 0, 2, 4, 5, 7, 9, 11 };

        /// <summary>The semitones above the root of a 1-based scale degree (1→0, 3→4, 7→11, 9→14…).</summary>
        public static int DegreeSemitone(int degree)
        {
            if (degree < 1) return 0;
            int idx = (degree - 1) % 7;
            int oct = (degree - 1) / 7;
            return MajorScale[idx] + 12 * oct;
        }

        /// <summary>A step letter (C–B) as its semitone above C, or -1 when it is not a step.</summary>
        public static int StepSemitone(string step)
        {
            switch (step)
            {
                case "C": return 0;
                case "D": return 2;
                case "E": return 4;
                case "F": return 5;
                case "G": return 7;
                case "A": return 9;
                case "B": return 11;
                default: return -1;
            }
        }

        /// <summary>
        /// The kind's scale degrees and their chromatic alterations, or null when the kind has no
        /// fixed chord. "other" is an empty set the degrees fill; "none" and unknown kinds are null.
        /// </summary>
        public static Dictionary<int, int>? KindDegrees(string kind)
        {
            switch (kind)
            {
                case "major": return Deg((1, 0), (3, 0), (5, 0));
                case "minor": return Deg((1, 0), (3, -1), (5, 0));
                case "augmented": return Deg((1, 0), (3, 0), (5, 1));
                case "diminished": return Deg((1, 0), (3, -1), (5, -1));
                case "dominant": return Deg((1, 0), (3, 0), (5, 0), (7, -1));
                case "major-seventh": return Deg((1, 0), (3, 0), (5, 0), (7, 0));
                case "minor-seventh": return Deg((1, 0), (3, -1), (5, 0), (7, -1));
                case "diminished-seventh": return Deg((1, 0), (3, -1), (5, -1), (7, -2));
                case "augmented-seventh": return Deg((1, 0), (3, 0), (5, 1), (7, -1));
                case "half-diminished": return Deg((1, 0), (3, -1), (5, -1), (7, -1));
                case "major-minor": return Deg((1, 0), (3, -1), (5, 0), (7, 0));
                case "major-sixth": return Deg((1, 0), (3, 0), (5, 0), (6, 0));
                case "minor-sixth": return Deg((1, 0), (3, -1), (5, 0), (6, 0));
                case "dominant-ninth": return Deg((1, 0), (3, 0), (5, 0), (7, -1), (9, 0));
                case "major-ninth": return Deg((1, 0), (3, 0), (5, 0), (7, 0), (9, 0));
                case "minor-ninth": return Deg((1, 0), (3, -1), (5, 0), (7, -1), (9, 0));
                case "dominant-11th": return Deg((1, 0), (3, 0), (5, 0), (7, -1), (9, 0), (11, 0));
                case "major-11th": return Deg((1, 0), (3, 0), (5, 0), (7, 0), (9, 0), (11, 0));
                case "minor-11th": return Deg((1, 0), (3, -1), (5, 0), (7, -1), (9, 0), (11, 0));
                case "dominant-13th": return Deg((1, 0), (3, 0), (5, 0), (7, -1), (9, 0), (11, 0), (13, 0));
                case "major-13th": return Deg((1, 0), (3, 0), (5, 0), (7, 0), (9, 0), (11, 0), (13, 0));
                case "minor-13th": return Deg((1, 0), (3, -1), (5, 0), (7, -1), (9, 0), (11, 0), (13, 0));
                case "suspended-fourth": return Deg((1, 0), (4, 0), (5, 0));
                case "suspended-second": return Deg((1, 0), (2, 0), (5, 0));
                case "Neapolitan": return Deg((1, 0), (3, 0), (5, 0));
                case "Italian": return Deg((1, 0), (3, 0), (7, -1));
                case "French": return Deg((1, 0), (3, 0), (5, -1), (7, -1));
                case "German": return Deg((1, 0), (3, 0), (5, 0), (7, -1));
                case "Tristan": return Deg((1, 0), (4, 1), (7, -1), (9, 1));
                case "power": return Deg((1, 0), (5, 0));
                case "pedal": return Deg((1, 0));
                case "other": return new Dictionary<int, int>();
                default: return null;
            }
        }

        private static Dictionary<int, int> Deg(params (int Degree, int Alter)[] tones)
        {
            var d = new Dictionary<int, int>();
            foreach ((int degree, int alter) in tones) d[degree] = alter;
            return d;
        }

        /// <summary>
        /// The chord's semitone intervals above the root, sorted ascending, after the degree edits.
        /// Null when the kind has no fixed chord and the degrees do not define one. A degree edit's
        /// value is a 1-based scale degree (9→14, 11→17, 13→21, kept compound). Per the MusicXML
        /// spec, an add's alter is relative to a dominant chord (its seventh minor), while an alter
        /// or subtract is relative to the tone the kind already places at that degree. Subtractions
        /// apply first, then alterations, then additions, so an addition is not undone by a later
        /// subtraction and an added degree replaces any the kind already had.
        /// </summary>
        public static int[]? Intervals(string kind, IReadOnlyList<MusicXmlDegree> degrees)
        {
            Dictionary<int, int>? tones = Tones(kind, degrees);
            if (tones == null) return null;
            var intervals = new List<int>(tones.Count);
            foreach (KeyValuePair<int, int> tone in tones)
                intervals.Add(DegreeSemitone(tone.Key) + tone.Value);
            intervals.Sort();
            return intervals.ToArray();
        }

        /// <summary>
        /// The chord's semitone intervals in chord-tone order — the stacked thirds (1, 3, 5, 7, 9,
        /// 11, 13) first, then any added tones — so an inversion picks the third, fifth or seventh
        /// rather than whichever interval sorts second. Null when the chord cannot be voiced.
        /// </summary>
        public static int[]? ChordTones(string kind, IReadOnlyList<MusicXmlDegree> degrees)
        {
            Dictionary<int, int>? tones = Tones(kind, degrees);
            if (tones == null) return null;
            var ordered = new List<int>(tones.Count);
            foreach (KeyValuePair<int, int> tone in tones.OrderBy(t => t.Key % 2 == 0).ThenBy(t => t.Key))
                ordered.Add(DegreeSemitone(tone.Key) + tone.Value);
            return ordered.ToArray();
        }

        /// <summary>
        /// The semitone interval of the chord's fifth (degree 5) after the degree edits, or null when
        /// the chord has no fifth. A suspension keeps its fifth (so it is not the suspended tone at
        /// chord-tone index 2); the Italian sixth and Tristan chord have no degree 5.
        /// </summary>
        public static int? FifthInterval(string kind, IReadOnlyList<MusicXmlDegree> degrees)
        {
            Dictionary<int, int>? tones = Tones(kind, degrees);
            if (tones != null && tones.TryGetValue(5, out int alter)) return DegreeSemitone(5) + alter;
            return null;
        }

        // The kind's degrees after the edits, or null when no chord remains. Subtractions apply
        // first, then alterations, then additions, so an addition is not undone by a later
        // subtraction and an added degree replaces any the kind already had.
        private static Dictionary<int, int>? Tones(string kind, IReadOnlyList<MusicXmlDegree> degrees)
        {
            Dictionary<int, int>? tones = KindDegrees(kind);
            if (tones == null) return null;
            foreach (MusicXmlDegree edit in degrees)
                if (edit.Type == "subtract" && edit.Value >= 1) tones.Remove(edit.Value);
            foreach (MusicXmlDegree edit in degrees)
            {
                if (edit.Value < 1) continue;
                if (edit.Type == "alter" && tones.TryGetValue(edit.Value, out int existing))
                    tones[edit.Value] = existing + edit.Alter;
                else if (edit.Type == "add" || edit.Type == "alter")
                    tones[edit.Value] = AddAlter(edit.Value, edit.Alter);
            }
            return tones.Count == 0 ? null : tones;
        }

        // An added degree's alter relative to the major scale: degree-alter is measured from a
        // dominant chord, whose seventh (degree 7, 14, …) is a semitone below the major scale's.
        private static int AddAlter(int degree, int alter) => alter - (degree % 7 == 0 ? 1 : 0);
    }
}
