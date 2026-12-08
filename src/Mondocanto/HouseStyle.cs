// Copyright 2026 🪿 MAXIMUM GOOSE LABORATORY
// SPDX-License-Identifier: Apache-2.0

namespace Mondocanto
{
    /// <summary>
    /// The performer's reading of a score. These numbers describe that reading.
    /// Expression 0 plays the page in time. Expression 100 is this reading at full size.
    /// Larger expression values scale the same gestures further.
    /// </summary>
    public static class HouseStyle
    {
        /// <summary>Playback rate used when a caller does not choose one.</summary>
        public const int DefaultSampleRate = 48000;

        /// <summary>Upward rolled chord, in milliseconds, when <see cref="PerformancePlan.Expression"/> is 100.</summary>
        public const int ChordRollMsAtExpression100 = 40;

        /// <summary>
        /// Melody lead, in milliseconds per priority rank, when expression is 100. At a shared
        /// onset the highest-priority voice speaks first; each lower rank waits this long per
        /// step below the top. When every voice at the onset shares a priority it reads as a plain roll.
        /// </summary>
        public const int MelodyLeadMsAtExpression100 = 20;

        /// <summary>
        /// Phrase tempo swing, in parts per thousand of the written tempo, when expression is 100
        /// and the phrase draw is 1000. Each phrase draws its own share of this budget.
        /// </summary>
        public const int RubatoPerMilleAtExpression100 = 80;

        /// <summary>Tenuto emphasis, in parts per thousand of velocity, when expression is 100.</summary>
        public const int TenutoVelocityPerMille = 1050;

        /// <summary>Agogic accent lengthening, in parts per thousand of the sounding span, when expression is 100.</summary>
        public const int AccentLengthPerMille = 1060;

        /// <summary>Legato overlap, in parts per thousand of the sounding span, when expression is 100.</summary>
        public const int LegatoLengthPerMille = 1020;

        /// <summary>Top-note voicing boost for a piano chord, in parts per thousand, when expression is 100.</summary>
        public const int VoicingTopPerMille = 1120;

        /// <summary>Inner-voice voicing cut for a piano chord, in parts per thousand, when expression is 100.</summary>
        public const int VoicingInnerPerMille = 940;

        /// <summary>Lowest phrase share of the rubato budget, in parts per thousand.</summary>
        public const int PhraseGainMin = 500;

        /// <summary>How many distinct shares a phrase may draw above <see cref="PhraseGainMin"/>.</summary>
        public const int PhraseGainSpan = 700;

        /// <summary>Lowest phrase share of the chord-roll budget, in parts per thousand.</summary>
        public const int RollGainMin = 800;

        /// <summary>How many distinct shares a phrase may draw above <see cref="RollGainMin"/>.</summary>
        public const int RollGainSpan = 400;

        /// <summary>
        /// Breath before a new phrase, in milliseconds, when expression is 100: the strings lift
        /// the bow this long before the phrase's first onset, so the previous phrase's tail ends
        /// early and real silence opens. The release fade tapers the tail into the gap.
        /// </summary>
        public const int BreathLiftMsStringsAtExpression100 = 90;

        /// <summary>The horn's breath before a new phrase, in milliseconds, when expression is 100.</summary>
        public const int BreathLiftMsHornAtExpression100 = 120;

        /// <summary>
        /// Bow bite on a phrase-start strings note: the bow grips and the tone rises this fast,
        /// in milliseconds, to <see cref="BowBiteLevelPerMille"/>, then eases to full by the end
        /// of the ordinary attack. It speaks sooner, never later.
        /// </summary>
        public const int BowBiteMs = 12;

        /// <summary>How far the bow bite rises in <see cref="BowBiteMs"/>, in parts per thousand of full level.</summary>
        public const int BowBiteLevelPerMille = 400;

        /// <summary>
        /// Spectral bloom on a phrase-start strings note, in milliseconds, when expression is
        /// 100: the second partial reaches full weight this long after the attack. Each higher
        /// partial takes <see cref="BloomStepMsAtExpression100"/> longer.
        /// </summary>
        public const int StringsBloomMsAtExpression100 = 40;

        /// <summary>The horn's spectral bloom for the second partial, in milliseconds, when expression is 100.</summary>
        public const int HornBloomMsAtExpression100 = 30;

        /// <summary>Extra bloom time per partial above the second, in milliseconds, when expression is 100.</summary>
        public const int BloomStepMsAtExpression100 = 10;

        /// <summary>Where a blooming strings partial starts, in parts per thousand of its settled weight.</summary>
        public const int StringsBloomFloorPerMille = 450;

        /// <summary>Where a blooming horn partial starts, in parts per thousand of its settled weight.</summary>
        public const int HornBloomFloorPerMille = 400;

        /// <summary>Straight tone before the vibrato on a phrase-start strings note, in milliseconds, when expression is 100.</summary>
        public const int VibratoStraightMsAtExpression100 = 50;

        /// <summary>How long the vibrato takes to reach full depth after the straight tone, in milliseconds, when expression is 100.</summary>
        public const int VibratoRampMsAtExpression100 = 150;

        /// <summary>
        /// The widest chord one hand strikes together, in semitones from its lowest to its
        /// highest key: a major ninth. This is the house pianist's hand; it does not scale with
        /// expression. A wider chord in one hand is reported and, with the Hands gesture, rolled.
        /// </summary>
        public const int HandReachSemitones = 14;

        /// <summary>How many keys one hand strikes at once.</summary>
        public const int HandFingers = 5;

        /// <summary>
        /// Hand travel, in milliseconds per octave the hand must move past its reach. A move
        /// whose old and new keys fit inside <see cref="HandReachSemitones"/> needs no travel: the
        /// fingers cover it. This is physical time; it does not scale with expression.
        /// </summary>
        public const int LeapMsPerOctave = 60;

        /// <summary>
        /// How long one hand takes to roll a chord it cannot reach, in milliseconds, lowest key
        /// to highest. With the Hands gesture the roll is this wide at expression 100, unless the
        /// house chord roll is already wider.
        /// </summary>
        public const int ReachRollMs = 60;

        /// <summary>
        /// The shortest time between two separate-bow attacks of one string player, in milliseconds
        /// of page time: the bow needs this long to stroke and reverse. A house guideline, not a law
        /// of the body: tempo, dynamic and the player's bowing change it. A faster passage is
        /// reported and, with the Bowing gesture, arrives late. Slurred (legato) notes share a bow
        /// and need no reversal. This is physical time; it does not scale with expression.
        /// </summary>
        public const int BowChangeMs = 120;

        /// <summary>
        /// The longest one bow sounds before it must change, in milliseconds of real sounding time.
        /// A house guideline, not a law of the body: tempo, dynamic and the player's bowing change
        /// it. With the opt-in BowCarry gesture a bow that runs out changes mid-note as a dip and
        /// re-grip, or at the note boundary with the reversal wait when it runs out before an
        /// attack. This is physical time; it does not scale with expression.
        /// </summary>
        public const int BowCarryMs = 8000;

        /// <summary>
        /// How fast the tone falls at a mid-note bow change, in milliseconds: the bow releases
        /// pressure to <see cref="BowChangeDipLevelPerMille"/>, then re-grips.
        /// </summary>
        public const int BowChangeDipFallMs = 12;

        /// <summary>How long the re-grip takes to recover to full tone after a mid-note bow change, in milliseconds.</summary>
        public const int BowChangeDipRiseMs = 60;

        /// <summary>The level a mid-note bow change dips to, in parts per thousand of full tone.</summary>
        public const int BowChangeDipLevelPerMille = 450;

        /// <summary>
        /// The longest a horn line sounds on one breath, in milliseconds of page time. A house
        /// guideline, not a law of the body: register, dynamic and player change it. A longer line
        /// without a rest of <see cref="HornCatchBreathMs"/> is reported.
        /// </summary>
        public const int HornBreathMs = 12000;

        /// <summary>The shortest written rest, in milliseconds of page time, in which a horn player catches a breath.</summary>
        public const int HornCatchBreathMs = 150;

        /// <summary>
        /// House sounding ranges, in MIDI numbers: written as they sound, never transposed. Piano
        /// is the 88-key keyboard, A0 to C8. Strings are a section from the double bass's E1 to
        /// the violins' G7. Horn is B1 to F5. The bell has no range.
        /// </summary>
        public const int PianoLowestPitch = 21;

        /// <summary>The piano's highest key, C8.</summary>
        public const int PianoHighestPitch = 108;

        /// <summary>The strings section's lowest sounding pitch, the double bass's E1.</summary>
        public const int StringsLowestPitch = 28;

        /// <summary>The strings section's highest house pitch, the violins' G7.</summary>
        public const int StringsHighestPitch = 103;

        /// <summary>The horn's lowest house sounding pitch, B1.</summary>
        public const int HornLowestPitch = 35;

        /// <summary>The horn's highest house sounding pitch, F5.</summary>
        public const int HornHighestPitch = 77;

        /// <summary>
        /// Per-voice mix gain before the bus volume. Several voices sum, then a tanh keeps the
        /// sample in range.
        /// </summary>
        public const float VoiceGain = 0.25f;

        /// <summary>
        /// The hinge frequency of the brightness tilt, in hertz: the tilt leans the spectrum above
        /// this toward the upper partials (brighter) or below it toward the fundamental (darker).
        /// A house guideline for the tone color, not a limit on the input.
        /// </summary>
        public const int BrightnessHingeHz = 2500;

        /// <summary>
        /// How long a brightness change eases on the mix bus, in milliseconds, so a tone-color
        /// shift glides rather than stepping. A house guideline.
        /// </summary>
        public const int BrightnessRampMs = 250;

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
