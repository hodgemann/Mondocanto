// Copyright 2026 🪿 MAXIMUM GOOSE LABORATORY
// SPDX-License-Identifier: Apache-2.0

namespace Mondocanto
{
    /// <summary>
    /// Scientific pitch names and MIDI note numbers. MIDI 0..127 is the representation
    /// (C-1 is 0, C4 is 60). Names outside that range do not parse.
    /// </summary>
    public static class Pitch
    {
        private static readonly int[] Semitone = { 9, 11, 0, 2, 4, 5, 7 }; // a b c d e f g
        private static readonly string[] Sharp = { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };

        public static bool TryParse(string? text, out int midi)
        {
            midi = 0;
            if (text == null || string.IsNullOrWhiteSpace(text)) return false;
            text = text.Trim();
            int i = 0;
            char letter = char.ToLowerInvariant(text[i]);
            if (letter < 'a' || letter > 'g') return false;
            i++;
            int accidental = 0;
            if (i < text.Length && (text[i] == '#' || text[i] == 'b'))
            {
                accidental = text[i] == '#' ? 1 : -1;
                i++;
            }
            if (i >= text.Length) return false;
            int sign = 1;
            if (text[i] == '-') { sign = -1; i++; }
            if (i >= text.Length) return false;
            int octave = 0;
            for (; i < text.Length; i++)
            {
                if (text[i] < '0' || text[i] > '9') return false;
                octave = octave * 10 + (text[i] - '0');
                if (octave > 99) return false;
            }
            octave *= sign;
            int value = (octave + 1) * 12 + Semitone[letter - 'a'] + accidental;
            if (value < 0 || value > 127) return false;
            midi = value;
            return true;
        }

        public static string Name(int midi)
        {
            if (midi < 0 || midi > 127) return "?";
            int octave = midi / 12 - 1;
            return Sharp[midi % 12] + octave.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
