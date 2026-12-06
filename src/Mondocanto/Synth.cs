// Copyright 2026 🪿 MAXIMUM GOOSE LABORATORY
// SPDX-License-Identifier: Apache-2.0

using System;

namespace Mondocanto
{
    /// <summary>
    /// Additive voices for the four timbres. Each note's phase starts at zero, so a performance
    /// renders to the same samples every time.
    /// </summary>
    public static class Synth
    {
        private static readonly double[] PianoAmp = { 1, 0.35, 0.18, 0.10, 0.06, 0.04 };
        private static readonly double[] StringAmp = { 1, 0.55, 0.30, 0.18, 0.10 };
        private static readonly double[] HornAmp = { 1, 0.2, 0.55, 0.12, 0.3 };
        private static readonly double[] BellRatio = { 1.0, 2.0, 2.99, 4.2, 5.4 };
        private static readonly double[] BellAmp = { 1, 0.6, 0.4, 0.25, 0.15 };

        public static double Frequency(int pitch)
        {
            if (pitch < 0 || pitch > 127)
                throw new ArgumentOutOfRangeException(nameof(pitch), "Pitch must be a MIDI number from 0 to 127.");
            return 440.0 * Math.Pow(2.0, (pitch - 69) / 12.0);
        }

        /// <summary>
        /// Adds one note into <paramref name="dst"/> at <paramref name="offset"/> for <paramref name="frames"/> frames.
        /// <paramref name="decayEnd"/> is where the decay curve ends; a damped pedal note keeps its long
        /// decay past its sounding end. A negative value means the sounding end.
        /// </summary>
        public static void Add(Timbre timbre, int pitch, int velocity, long start, long end, int sampleRate,
            long cursor, int frames, float[]? dst, int offset, long decayEnd = -1)
        {
            Add(timbre, pitch, velocity, start, end, sampleRate, cursor, frames, dst, offset, decayEnd, 0);
        }

        /// <summary>
        /// Adds one note as above. <paramref name="breathPerMille"/> shapes a phrase-start strings
        /// or horn note (bow bite, spectral bloom, vibrato onset); 0 is the page and renders exactly
        /// as before. Piano and bell ignore it.
        /// </summary>
        public static void Add(Timbre timbre, int pitch, int velocity, long start, long end, int sampleRate,
            long cursor, int frames, float[]? dst, int offset, long decayEnd, long breathPerMille)
        {
            if (velocity <= 0 || sampleRate <= 0 || dst == null || frames <= 0) return;
            if (offset < 0 || frames > dst.Length - offset)
                throw new ArgumentOutOfRangeException(nameof(offset), "Output slice is outside the destination buffer.");
            long from = cursor;
            long to = cursor > long.MaxValue - frames ? long.MaxValue : cursor + frames;
            long overlapStart = from > start ? from : start;
            long overlapEnd = to < end ? to : end;
            if (overlapEnd <= overlapStart) return;
            double dur = ((double)end - (double)start) / sampleRate;
            if (dur <= 0) dur = 1.0 / sampleRate;
            long ring = decayEnd < 0 ? end : decayEnd;
            double decay = ((double)ring - (double)start) / sampleRate;
            if (decay < dur) decay = dur;
            double gain = velocity / 127.0 * HouseStyle.VoiceGain;
            double freq = Frequency(pitch);
            // The note's age uses the same arithmetic as its duration, with or without breath.
            for (long sample = overlapStart; sample < overlapEnd; sample++)
            {
                double t = ((double)sample - (double)start) / sampleRate;
                dst[offset + (int)(sample - from)] += (float)(gain * Wave(timbre, freq, t, dur, decay, breathPerMille));
            }
        }

        /// <summary>
        /// Adds one scheduled note. A note no join has changed renders exactly as the overloads
        /// above. A joined note keeps the shape it was attacked with (release fade length, horn
        /// swell, bell decay, piano decay floor) from <see cref="ScheduledNote.ShapeEndSample"/>;
        /// from <see cref="ScheduledNote.JoinSample"/> on its release multiplier starts at
        /// <see cref="ScheduledNote.JoinLevel"/>, rises back to full over the fade, and falls to
        /// zero at the new end at the timbre's own release slope.
        /// </summary>
        public static void Add(in ScheduledNote note, int sampleRate, long cursor, int frames, float[]? dst, int offset)
        {
            if (!IsJoined(note))
            {
                Add(note.Timbre, note.Pitch, note.Velocity, note.StartSample, note.EndSample, sampleRate,
                    cursor, frames, dst, offset, note.DecayEndSample, note.BreathPerMille);
                return;
            }
            if (note.Velocity <= 0 || sampleRate <= 0 || dst == null || frames <= 0) return;
            if (offset < 0 || frames > dst.Length - offset)
                throw new ArgumentOutOfRangeException(nameof(offset), "Output slice is outside the destination buffer.");
            long start = note.StartSample;
            long end = note.EndSample;
            long from = cursor;
            long to = cursor > long.MaxValue - frames ? long.MaxValue : cursor + frames;
            long overlapStart = from > start ? from : start;
            long overlapEnd = to < end ? to : end;
            if (overlapEnd <= overlapStart) return;
            double dur = ShapeSeconds(note, sampleRate);
            long ring = note.DecayEndSample < 0 ? note.ShapeEndSample : note.DecayEndSample;
            double decay = ((double)ring - (double)start) / sampleRate;
            if (decay < dur) decay = dur;
            double gain = note.Velocity / 127.0 * HouseStyle.VoiceGain;
            double freq = Frequency(note.Pitch);
            for (long sample = overlapStart; sample < overlapEnd; sample++)
            {
                double t = ((double)sample - (double)start) / sampleRate;
                double release = JoinedRelease(note, sampleRate, sample, t, dur);
                dst[offset + (int)(sample - from)] += (float)(gain * Shaped(note.Timbre, freq, t, dur, decay, note.BreathPerMille, release));
            }
        }

        /// <summary>True when a join has spliced this note's release.</summary>
        internal static bool IsJoined(in ScheduledNote note)
        {
            return note.JoinSample > note.StartSample && note.ShapeEndSample > note.StartSample;
        }

        /// <summary>
        /// The release multiplier the note has at <paramref name="sample"/>, with the arithmetic
        /// its rendering uses. A join reads it to continue the envelope from where it stands.
        /// </summary>
        internal static double ReleaseAt(in ScheduledNote note, int sampleRate, long sample)
        {
            double t = ((double)sample - (double)note.StartSample) / sampleRate;
            if (!IsJoined(note))
            {
                double dur = ((double)note.EndSample - (double)note.StartSample) / sampleRate;
                if (dur <= 0) dur = 1.0 / sampleRate;
                return ReleaseEnvelope(t, dur, MaxFade(note.Timbre));
            }
            return JoinedRelease(note, sampleRate, sample, t, ShapeSeconds(note, sampleRate));
        }

        /// <summary>
        /// The release fade, in samples, of a note attacked to end at <paramref name="shapeEnd"/>:
        /// the shortest a join may stop it in without a step, from full level.
        /// </summary>
        internal static double FadeSamples(Timbre timbre, long start, long shapeEnd, int sampleRate)
        {
            double dur = ((double)shapeEnd - (double)start) / sampleRate;
            if (dur <= 0) dur = 1.0 / sampleRate;
            return Math.Min(MaxFade(timbre), dur * 0.5) * sampleRate;
        }

        private static double ShapeSeconds(in ScheduledNote note, int sampleRate)
        {
            double dur = ((double)note.ShapeEndSample - (double)note.StartSample) / sampleRate;
            return dur <= 0 ? 1.0 / sampleRate : dur;
        }

        private static double JoinedRelease(in ScheduledNote note, int sampleRate, long sample, double t, double shapeDur)
        {
            // Before the splice: the envelope the note was attacked with (those samples have played).
            if (sample < note.JoinSample) return ReleaseEnvelope(t, shapeDur, MaxFade(note.Timbre));
            double fade = Math.Min(MaxFade(note.Timbre), shapeDur * 0.5) * sampleRate;
            if (fade <= 0) return 1.0;
            // Sample differences are exact integers here; only the ratio is a double.
            double rise = note.JoinLevel + (1.0 - note.JoinLevel) * (double)(sample - note.JoinSample) / fade;
            double fall = note.EndSample > sample ? (double)(note.EndSample - sample) / fade : 0.0;
            double level = rise < fall ? rise : fall;
            if (level > 1.0) return 1.0;
            return level < 0 ? 0 : level;
        }

        public static double Wave(Timbre timbre, double freq, double t, double duration)
        {
            return Wave(timbre, freq, t, duration, duration);
        }

        /// <summary>
        /// One sample of a note whose phrase starts here. <paramref name="breathPerMille"/> 0 is
        /// the page; 1000 is the house breath at expression 100. Piano and bell are struck and
        /// ignore it.
        /// </summary>
        public static double Wave(Timbre timbre, double freq, double t, double duration, double decay, long breathPerMille)
        {
            if (breathPerMille <= 0) return Wave(timbre, freq, t, duration, decay);
            double b = breathPerMille / 1000.0;
            switch (timbre)
            {
                case Timbre.Strings: return BowedStrings(freq, t, duration, b, ReleaseEnvelope(t, duration, MaxFade(timbre)));
                case Timbre.Horn: return BreathedHorn(freq, t, duration, b, ReleaseEnvelope(t, duration, MaxFade(timbre)));
                default: return Wave(timbre, freq, t, duration, decay);
            }
        }

        public static double Wave(Timbre timbre, double freq, double t, double duration, double decay)
        {
            return Shaped(timbre, freq, t, duration, decay, 0, ReleaseEnvelope(t, duration, MaxFade(timbre)));
        }

        /// <summary>One sample with the release multiplier given instead of derived from the duration.</summary>
        private static double Shaped(Timbre timbre, double freq, double t, double duration, double decay, long breathPerMille, double release)
        {
            if (breathPerMille > 0)
            {
                double b = breathPerMille / 1000.0;
                if (timbre == Timbre.Strings) return BowedStrings(freq, t, duration, b, release);
                if (timbre == Timbre.Horn) return BreathedHorn(freq, t, duration, b, release);
            }
            switch (timbre)
            {
                case Timbre.Strings: return Strings(freq, t, duration, release);
                case Timbre.Horn: return Horn(freq, t, duration, release);
                case Timbre.Bell: return Bell(freq, t, duration, release);
                default: return Piano(freq, t, duration, decay, release);
            }
        }

        /// <summary>The longest release fade of each timbre, in seconds; a short note fades over half its length.</summary>
        private static double MaxFade(Timbre timbre)
        {
            switch (timbre)
            {
                case Timbre.Strings: return 0.1;
                case Timbre.Horn: return 0.08;
                default: return 0.015;
            }
        }

        private static double ReleaseEnvelope(double t, double duration, double maxFade)
        {
            double fade = Math.Min(maxFade, duration * 0.5);
            if (fade <= 0 || t <= duration - fade) return 1.0;
            double release = (duration - t) / fade;
            return release < 0 ? 0 : release;
        }

        private static double Piano(double freq, double t, double duration, double decay, double release)
        {
            double attack = t < 0.004 ? t / 0.004 : 1.0;
            // The body and partials decay over the pedaled ring, not the sounding span: a damper
            // fall stops the note without rewriting the decay that already happened.
            double body = Math.Exp(-3.0 * t / Math.Max(decay, 0.05));
            double sum = 0;
            double weight = 0;
            for (int h = 1; h <= PianoAmp.Length; h++)
            {
                double inharm = 1.0 + 0.00015 * h * h;
                double partial = Math.Exp(-h * 1.4 * t / Math.Max(decay, 0.05));
                sum += PianoAmp[h - 1] * partial * Math.Sin(2.0 * Math.PI * freq * h * inharm * t);
                weight += PianoAmp[h - 1];
            }
            return attack * release * body * sum / weight;
        }

        private static double Strings(double freq, double t, double duration, double release)
        {
            double attack = t < 0.07 ? t / 0.07 : 1.0;
            // Integrate instantaneous frequency f(t) = freq * (1 + 0.003 * sin(2*pi*5*t)) so vibrato depth stays constant over t.
            double basePhase = 2.0 * Math.PI * freq * t + (0.003 * freq / 5.0) * (1.0 - Math.Cos(2.0 * Math.PI * 5.0 * t));
            double sum = 0, weight = 0;
            for (int h = 1; h <= StringAmp.Length; h++)
            {
                sum += StringAmp[h - 1] * Math.Sin(basePhase * h);
                weight += StringAmp[h - 1];
            }
            return attack * release * sum / weight;
        }

        /// <summary>
        /// A bow start. The bow grips at once and the tone rises quickly to the bite level, then
        /// eases to full by the end of the ordinary attack; the upper partials bloom in behind
        /// the fundamental; the tone starts straight and the vibrato grows in afterwards.
        /// </summary>
        private static double BowedStrings(double freq, double t, double duration, double b, double release)
        {
            double linear = t < 0.07 ? t / 0.07 : 1.0;
            double biteTime = HouseStyle.BowBiteMs / 1000.0;
            double biteLevel = HouseStyle.BowBiteLevelPerMille / 1000.0;
            double bite;
            if (t < biteTime) bite = biteLevel * t / biteTime;
            else if (t < 0.07)
            {
                double x = (t - biteTime) / (0.07 - biteTime);
                bite = biteLevel + (1.0 - biteLevel) * (1.0 - (1.0 - x) * (1.0 - x));
            }
            else bite = 1.0;
            // Blend toward the bite as the breath grows; both reach full level at 70 ms.
            double k = b < 1.0 ? b : 1.0;
            double attack = (1.0 - k) * linear + k * bite;
            double straight = b * HouseStyle.VibratoStraightMsAtExpression100 / 1000.0;
            double ramp = b * HouseStyle.VibratoRampMsAtExpression100 / 1000.0;
            double basePhase = 2.0 * Math.PI * freq * (t + 0.003 * VibratoIntegral(t, straight, ramp));
            double floor = HouseStyle.StringsBloomFloorPerMille / 1000.0;
            double sum = 0, weight = 0;
            for (int h = 1; h <= StringAmp.Length; h++)
            {
                sum += StringAmp[h - 1] * Bloom(h, t, b, HouseStyle.StringsBloomMsAtExpression100, floor) * Math.Sin(basePhase * h);
                weight += StringAmp[h - 1];
            }
            return attack * release * sum / weight;
        }

        /// <summary>A breathed horn start: the upper partials bloom as the breath fills the tube.</summary>
        private static double BreathedHorn(double freq, double t, double duration, double b, double release)
        {
            double attack = t < 0.035 ? t / 0.035 : 1.0;
            double swell = t < duration * 0.25 ? 0.7 + 0.3 * (t / Math.Max(duration * 0.25, 0.0001)) : 1.0;
            double floor = HouseStyle.HornBloomFloorPerMille / 1000.0;
            double sum = 0, weight = 0;
            for (int h = 1; h <= HornAmp.Length; h++)
            {
                sum += HornAmp[h - 1] * Bloom(h, t, b, HouseStyle.HornBloomMsAtExpression100, floor) * Math.Sin(2.0 * Math.PI * freq * h * t);
                weight += HornAmp[h - 1];
            }
            return attack * release * swell * sum / weight;
        }

        /// <summary>
        /// How far partial <paramref name="h"/> has bloomed at <paramref name="t"/>. The fundamental
        /// is always full; higher partials rise linearly from <paramref name="floor"/>, each one later.
        /// The weight normalisation stays fixed, so the note is a little quieter while it blooms.
        /// </summary>
        private static double Bloom(int h, double t, double b, int firstMs, double floor)
        {
            if (h <= 1) return 1.0;
            double span = b * (firstMs + (h - 2) * HouseStyle.BloomStepMsAtExpression100) / 1000.0;
            if (span <= 0 || t >= span) return 1.0;
            return floor + (1.0 - floor) * t / span;
        }

        /// <summary>
        /// The integral of depth(u) * sin(2*pi*5*u) from 0 to <paramref name="t"/>, where depth is 0
        /// for the straight tone, ramps linearly to 1 over <paramref name="ramp"/>, then stays at 1.
        /// With no straight tone and no ramp it is the page's (1 - cos) / omega, so the phase is a
        /// pure function of the note's age and the instantaneous frequency stays exact.
        /// </summary>
        internal static double VibratoIntegral(double t, double straight, double ramp)
        {
            const double omega = 2.0 * Math.PI * 5.0;
            if (t <= straight) return 0.0;
            double rampEnd = straight + ramp;
            if (ramp <= 0) return (Math.Cos(omega * straight) - Math.Cos(omega * t)) / omega;
            double upTo = t < rampEnd ? t : rampEnd;
            double inRamp = (-(upTo - straight) * Math.Cos(omega * upTo) / omega
                + (Math.Sin(omega * upTo) - Math.Sin(omega * straight)) / (omega * omega)) / ramp;
            if (t <= rampEnd) return inRamp;
            return inRamp + (Math.Cos(omega * rampEnd) - Math.Cos(omega * t)) / omega;
        }

        private static double Horn(double freq, double t, double duration, double release)
        {
            double attack = t < 0.035 ? t / 0.035 : 1.0;
            double swell = t < duration * 0.25 ? 0.7 + 0.3 * (t / Math.Max(duration * 0.25, 0.0001)) : 1.0;
            double sum = 0, weight = 0;
            for (int h = 1; h <= HornAmp.Length; h++)
            {
                sum += HornAmp[h - 1] * Math.Sin(2.0 * Math.PI * freq * h * t);
                weight += HornAmp[h - 1];
            }
            return attack * release * swell * sum / weight;
        }

        private static double Bell(double freq, double t, double duration, double release)
        {
            double attack = t < 0.002 ? t / 0.002 : 1.0;
            // Our bell preset: inharmonic partials, higher ones dying first. Not a copied FM patch.
            double sum = 0, weight = 0;
            for (int h = 0; h < BellRatio.Length; h++)
            {
                double decay = Math.Exp(-(h + 1) * 2.2 * t / Math.Max(duration, 0.05));
                sum += BellAmp[h] * decay * Math.Sin(2.0 * Math.PI * freq * BellRatio[h] * t);
                weight += BellAmp[h];
            }
            return attack * release * sum / weight;
        }
    }
}
