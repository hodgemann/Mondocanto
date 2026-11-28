// Copyright 2026 🪿 MAXIMUM GOOSE LABORATORY
// SPDX-License-Identifier: Apache-2.0

namespace Mondocanto
{
    /// <summary>
    /// The house performer's reading of a score. These numbers describe that reading.
    /// They are not limits on score length, voice count, tempo or expression.
    /// Expression 0 plays the page in time. Expression 100 is this reading at full size.
    /// Larger expression values scale the same gestures further.
    /// </summary>
    public static class HouseStyle
    {
        /// <summary>Playback rate used when a caller does not choose one. 48 kHz is the rate, not a maximum.</summary>
        public const int DefaultSampleRate = 48000;

        /// <summary>Upward rolled chord, in milliseconds, when <see cref="PerformancePlan.Expression"/> is 100.</summary>
        public const int ChordRollMsAtExpression100 = 40;

        /// <summary>
        /// Phrase tempo swing, in parts per thousand of the written tempo, when expression is 100
        /// and the phrase draw is 1000. Each phrase draws its own share of this budget.
        /// </summary>
        public const int RubatoPerMilleAtExpression100 = 80;

        /// <summary>Lowest phrase share of the rubato budget, in parts per thousand.</summary>
        public const int PhraseGainMin = 500;

        /// <summary>How many distinct shares a phrase may draw above <see cref="PhraseGainMin"/>.</summary>
        public const int PhraseGainSpan = 700;

        /// <summary>
        /// Per-voice mix gain before the bus volume. Several voices sum, then a tanh keeps the
        /// sample in range. The tanh is the sample's headroom, not a limit on how many voices may play.
        /// </summary>
        public const float VoiceGain = 0.25f;

        /// <summary>
        /// Higher intensity plays more in time. The multiplier on rubato and chord roll is
        /// 1000 / (1000 + 180 × level) for level &gt; 0, in parts per thousand. Level 0 leaves the reading alone.
        /// </summary>
        public static int IntensityResponse(int level)
        {
            if (level <= 0) return 1000;
            long denom = 1000L + 180L * level;
            if (denom <= 0) return 1000;
            long value = 1000000L / denom;
            return value > 1000 ? 1000 : (int)value;
        }
    }
}
