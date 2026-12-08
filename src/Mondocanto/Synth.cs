// Copyright 2026 🪿 MAXIMUM GOOSE LABORATORY
// SPDX-License-Identifier: Apache-2.0

using System;

namespace Mondocanto
{
    /// <summary>
    /// Which sound a performance renders. <see cref="House"/> is the shipped additive voice and is
    /// the default, so every existing render is unchanged. <see cref="Rich"/> is an opt-in richer
    /// reading of the same four timbres — more partials, unison beating, struck/bowed/breath noise
    /// and body resonance — plus a hall reverb on the bus. <see cref="Sampled"/> plays real recorded
    /// instrument samples for the four timbres (velocity layers, round-robins, sustain looping),
    /// honouring the same note times, gestures and expression. Both opt-in sounds change only the
    /// tone, never the note times, and stay deterministic for a given seed, score and plan.
    /// </summary>
    public enum Sound
    {
        House = 0,
        Rich = 1,
        Sampled = 2,
    }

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
            Add(timbre, pitch, velocity, start, end, sampleRate, cursor, frames, dst, offset, decayEnd, 0, Sound.House);
        }

        /// <summary>
        /// Adds one note as above. <paramref name="breathPerMille"/> shapes a phrase-start strings
        /// or horn note (bow bite, spectral bloom, vibrato onset); 0 is the page and renders exactly
        /// as before. Piano and bell ignore it.
        /// </summary>
        public static void Add(Timbre timbre, int pitch, int velocity, long start, long end, int sampleRate,
            long cursor, int frames, float[]? dst, int offset, long decayEnd, long breathPerMille)
        {
            Add(timbre, pitch, velocity, start, end, sampleRate, cursor, frames, dst, offset, decayEnd, breathPerMille, Sound.House);
        }

        /// <summary>
        /// Adds one note as above, choosing the sound. <see cref="Sound.House"/> renders exactly as
        /// the overloads without a sound; <see cref="Sound.Rich"/> is the opt-in richer tone;
        /// <see cref="Sound.Sampled"/> plays recorded samples.
        /// </summary>
        public static void Add(Timbre timbre, int pitch, int velocity, long start, long end, int sampleRate,
            long cursor, int frames, float[]? dst, int offset, long decayEnd, long breathPerMille, Sound sound)
        {
            AddCore(timbre, pitch, velocity, start, end, sampleRate, cursor, frames, dst, offset, decayEnd, breathPerMille, sound, null);
        }

        private static void AddCore(Timbre timbre, int pitch, int velocity, long start, long end, int sampleRate,
            long cursor, int frames, float[]? dst, int offset, long decayEnd, long breathPerMille, Sound sound, long[]? bowChanges)
        {
            if (velocity <= 0 || sampleRate <= 0 || dst == null || frames <= 0) return;
            if (offset < 0 || frames > dst.Length - offset)
                throw new ArgumentOutOfRangeException(nameof(offset), "Output slice is outside the destination buffer.");
            if (sound == Sound.Sampled)
            {
                var note = new ScheduledNote
                {
                    Timbre = timbre,
                    Pitch = pitch,
                    Velocity = velocity,
                    StartSample = start,
                    EndSample = end,
                    DecayEndSample = decayEnd,
                    BreathPerMille = breathPerMille,
                    BowChanges = bowChanges,
                };
                AddSampled(note, sampleRate, cursor, frames, dst, offset);
                return;
            }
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
            bool dip = timbre == Timbre.Strings && bowChanges != null;
            // The note's age uses the same arithmetic as its duration, with or without breath.
            for (long sample = overlapStart; sample < overlapEnd; sample++)
            {
                double t = ((double)sample - (double)start) / sampleRate;
                double wave = sound == Sound.Rich
                    ? RichWave(timbre, freq, t, dur, decay, breathPerMille, velocity, pitch, start, sample - start, sampleRate)
                    : Wave(timbre, freq, t, dur, decay, breathPerMille);
                if (dip) wave *= BowDipAt(bowChanges, sample, sampleRate);
                dst[offset + (int)(sample - from)] += (float)(gain * wave);
            }
        }

        /// <summary>
        /// The level multiplier of a mid-note bow change at <paramref name="sample"/>: the bow
        /// releases pressure to the dip level, then re-grips and recovers to full. 1 away from any
        /// change. A pure function of the change positions and the absolute sample, so a render is
        /// deterministic and independent of the host's chunk size.
        /// </summary>
        internal static double BowDipAt(long[]? changes, long sample, int sampleRate)
        {
            if (changes == null) return 1.0;
            double fall = HouseStyle.BowChangeDipFallMs / 1000.0 * sampleRate;
            double rise = HouseStyle.BowChangeDipRiseMs / 1000.0 * sampleRate;
            double floor = HouseStyle.BowChangeDipLevelPerMille / 1000.0;
            double level = 1.0;
            for (int i = 0; i < changes.Length; i++)
            {
                double age = sample - changes[i];
                if (age < 0 || age >= fall + rise) continue;
                double v;
                if (age < fall)
                {
                    v = 1.0 - (1.0 - floor) * age / fall;
                }
                else
                {
                    double x = (age - fall) / rise;
                    v = floor + (1.0 - floor) * (1.0 - (1.0 - x) * (1.0 - x));
                }
                if (v < level) level = v;
            }
            return level;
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
            Add(note, sampleRate, cursor, frames, dst, offset, Sound.House);
        }

        /// <summary>
        /// Adds one scheduled note, choosing the sound. <see cref="Sound.House"/> renders exactly as
        /// the overload without a sound; <see cref="Sound.Rich"/> is the opt-in richer tone;
        /// <see cref="Sound.Sampled"/> plays recorded samples, joined or not.
        /// </summary>
        public static void Add(in ScheduledNote note, int sampleRate, long cursor, int frames, float[]? dst, int offset, Sound sound)
        {
            if (sound == Sound.Sampled)
            {
                AddSampled(note, sampleRate, cursor, frames, dst, offset);
                return;
            }
            if (!IsJoined(note))
            {
                AddCore(note.Timbre, note.Pitch, note.Velocity, note.StartSample, note.EndSample, sampleRate,
                    cursor, frames, dst, offset, note.DecayEndSample, note.BreathPerMille, sound, note.BowChanges);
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
            bool dip = note.Timbre == Timbre.Strings && note.BowChanges != null;
            for (long sample = overlapStart; sample < overlapEnd; sample++)
            {
                double t = ((double)sample - (double)start) / sampleRate;
                double release = JoinedRelease(note, sampleRate, sample, t, dur);
                double wave = sound == Sound.Rich
                    ? RichShaped(note.Timbre, freq, t, dur, decay, note.BreathPerMille, release, note.Velocity, note.Pitch, note.StartSample, sample - start, sampleRate)
                    : Shaped(note.Timbre, freq, t, dur, decay, note.BreathPerMille, release);
                if (dip) wave *= BowDipAt(note.BowChanges, sample, sampleRate);
                dst[offset + (int)(sample - from)] += (float)(gain * wave);
            }
        }

        /// <summary>
        /// Renders a scheduled note from recorded samples. The note times, release fade and any join
        /// splice are the house ones, so pedal, articulation and gesture timing are unchanged; only
        /// the tone comes from the samples. A joined note keeps its attacked shape and continues the
        /// release from the splice, exactly as the additive voices do.
        /// </summary>
        private static void AddSampled(in ScheduledNote note, int sampleRate, long cursor, int frames, float[]? dst, int offset)
        {
            if (note.Velocity <= 0 || sampleRate <= 0 || dst == null || frames <= 0) return;
            if (offset < 0 || frames > dst.Length - offset)
                throw new ArgumentOutOfRangeException(nameof(offset), "Output slice is outside the destination buffer.");
            long start = note.StartSample;
            long end = note.EndSample;
            long from = cursor;
            long to = cursor > long.MaxValue - frames ? long.MaxValue : cursor + frames;
            // A piano's recorded damper fall rings past the sounding end, so the mix window extends
            // by the fall's resampled length — computed before the overlap test so a chunk that lies
            // wholly past the end still renders the fall (chunk independence).
            long tail = SampledVoice.DamperTailFrames(note.Timbre, note.Pitch, note.Velocity, start, sampleRate);
            long soundEnd = tail > 0 && end <= long.MaxValue - tail ? end + tail : end;
            long overlapStart = from > start ? from : start;
            long overlapEnd = to < soundEnd ? to : soundEnd;
            if (overlapEnd <= overlapStart) return;
            bool joined = IsJoined(note);
            double dur = joined ? ShapeSeconds(note, sampleRate) : ((double)end - (double)start) / sampleRate;
            if (dur <= 0) dur = 1.0 / sampleRate;
            long ring = note.DecayEndSample < 0 ? (joined ? note.ShapeEndSample : end) : note.DecayEndSample;
            double decay = ((double)ring - (double)start) / sampleRate;
            if (decay < dur) decay = dur;
            double gain = note.Velocity / 127.0 * HouseStyle.VoiceGain;
            // The damper fall begins where the release starts to fall: the written end for a plain
            // note, the join's new end for a spliced one.
            double fade = Math.Min(MaxFade(note.Timbre), dur * 0.5);
            double damperStart = note.Timbre == Timbre.Piano
                ? (joined ? ((double)end - fade * sampleRate - start) / sampleRate : dur - fade)
                : -1;
            bool dip = note.Timbre == Timbre.Strings && note.BowChanges != null;
            for (long sample = overlapStart; sample < overlapEnd; sample++)
            {
                double t = ((double)sample - (double)start) / sampleRate;
                double release = joined
                    ? JoinedRelease(note, sampleRate, sample, t, dur)
                    : ReleaseEnvelope(t, dur, MaxFade(note.Timbre));
                double wave = SampledVoice.Wave(note.Timbre, note.Articulation, note.Pitch, note.Velocity,
                    start, t, dur, decay, release, sampleRate, damperStart);
                if (dip) wave *= BowDipAt(note.BowChanges, sample, sampleRate);
                dst[offset + (int)(sample - from)] += (float)(gain * wave);
            }
        }

        /// <summary>
        /// Extra frames a note sounds past <see cref="ScheduledNote.EndSample"/> for the given sound:
        /// the sampled piano's recorded damper fall, zero for house and rich. The conductor keeps a
        /// note in the mix for this long so the fall is chunk-independent.
        /// </summary>
        internal static long TailSamples(in ScheduledNote note, int sampleRate, Sound sound)
        {
            if (sound != Sound.Sampled) return 0;
            return SampledVoice.DamperTailFrames(note.Timbre, note.Pitch, note.Velocity, note.StartSample, sampleRate);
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

        // The richer voices (opt-in Sound.Rich). They keep the house attack, release, swell, bow
        // bite, bloom and vibrato envelopes, and enrich only the tone: more partials, unison beating,
        // a struck/bowed/breath noise transient and a body formant. Every term is a pure function of
        // the note's age and identity, so a render is deterministic and independent of chunk size.
        private static readonly double[] RichPianoAmp = { 1.0, 0.50, 0.32, 0.22, 0.16, 0.12, 0.09, 0.07, 0.055, 0.045, 0.037, 0.030 };
        private static readonly double[] RichStringAmp = { 1.0, 0.62, 0.42, 0.30, 0.22, 0.16, 0.11, 0.08 };
        private static readonly double[] RichHornAmp = { 1.0, 0.30, 0.62, 0.20, 0.38, 0.16, 0.22, 0.10, 0.12, 0.06 };
        private static readonly double[] RichBellRatio = { 1.0, 2.0, 2.99, 4.2, 5.4, 6.8, 8.1, 9.6 };
        private static readonly double[] RichBellAmp = { 1.0, 0.6, 0.42, 0.28, 0.18, 0.12, 0.08, 0.05 };
        // Three strings per piano key, four desks in the string section, detuned in cents so they beat.
        private static readonly double[] PianoUnison = { Math.Pow(2.0, -0.6 / 1200.0), 1.0, Math.Pow(2.0, 0.7 / 1200.0) };
        private static readonly double[] StringDesks = { Math.Pow(2.0, -1.6 / 1200.0), Math.Pow(2.0, -0.4 / 1200.0), Math.Pow(2.0, 0.5 / 1200.0), Math.Pow(2.0, 1.5 / 1200.0) };

        /// <summary>
        /// Deterministic white noise in [-1, 1) for a note's local sample index. The same note and
        /// age always give the same value, so the host's chunk size never changes a sample.
        /// </summary>
        private static double White(long key, long age)
        {
            // The hash deliberately wraps; unchecked keeps it correct even if the build enables overflow checks.
            unchecked
            {
                ulong x = (ulong)key * 0x9E3779B97F4A7C15UL + (ulong)age * 0xD1B54A32D192ED03UL;
                x ^= x >> 30; x *= 0xBF58476D1CE4E5B9UL;
                x ^= x >> 27; x *= 0x94D049BB133111EBUL;
                x ^= x >> 31;
                return (x >> 11) * (1.0 / 9007199254740992.0) * 2.0 - 1.0;
            }
        }

        /// <summary>One rich sample of a note whose phrase starts here; the release is derived from the duration.</summary>
        private static double RichWave(Timbre timbre, double freq, double t, double duration, double decay, long breathPerMille, int velocity, int pitch, long start, long age, int sampleRate)
        {
            return RichShaped(timbre, freq, t, duration, decay, breathPerMille, ReleaseEnvelope(t, duration, MaxFade(timbre)), velocity, pitch, start, age, sampleRate);
        }

        /// <summary>One rich sample with the release multiplier given. Mirrors <see cref="Shaped"/> over the richer voices.</summary>
        private static double RichShaped(Timbre timbre, double freq, double t, double duration, double decay, long breathPerMille, double release, int velocity, int pitch, long start, long age, int sampleRate)
        {
            double b = breathPerMille > 0 ? breathPerMille / 1000.0 : 0.0;
            switch (timbre)
            {
                case Timbre.Strings: return RichStrings(freq, t, duration, b, release, velocity, pitch, start, age, sampleRate);
                case Timbre.Horn: return RichHorn(freq, t, duration, b, release, velocity, pitch, start, age, sampleRate);
                case Timbre.Bell: return RichBell(freq, t, duration, release, velocity, pitch, start, age, sampleRate);
                default: return RichPiano(freq, t, duration, decay, release, velocity, pitch, start, age, sampleRate);
            }
        }

        private static double RichPiano(double freq, double t, double duration, double decay, double release, int velocity, int pitch, long start, long age, int sampleRate)
        {
            double attack = t < 0.004 ? t / 0.004 : 1.0;
            double ring = Math.Max(decay, 0.05);
            double reg = (pitch - 21) / 87.0;
            if (reg < 0) reg = 0; else if (reg > 1) reg = 1;
            double body = Math.Exp(-3.0 * t / ring);
            double bright = velocity / 127.0;
            // Bass strings are stiffer (more inharmonic) and ring longer than the treble.
            double stiff = 0.0002 + 0.0006 * (1.0 - reg);
            double pdecay = 1.4 * (0.7 + 0.6 * reg);
            double nyquist = sampleRate * 0.5;
            long key = ((long)pitch << 32) ^ start;
            double sum = 0, weight = 0;
            for (int h = 1; h <= RichPianoAmp.Length; h++)
            {
                double inharm = 1.0 + stiff * h * h;
                // Band-limit: a partial at or above Nyquist would fold back as a spurious tone.
                if (freq * h * inharm >= nyquist) break;
                double tilt = 1.0 + (bright - 0.5) * 0.5 * (h - 1);
                if (tilt < 0.2) tilt = 0.2;
                double amp = RichPianoAmp[h - 1] * tilt;
                double a = amp * Math.Exp(-h * pdecay * t / ring);
                weight += amp * PianoUnison.Length;
                double phase = 2.0 * Math.PI * freq * h * inharm * t;
                for (int u = 0; u < PianoUnison.Length; u++)
                    sum += a * Math.Sin(phase * PianoUnison[u]);
            }
            double hammer = 0.10 * White(key, age) * Math.Exp(-t / 0.004);
            return attack * release * (body * sum / weight + hammer);
        }

        private static double RichStrings(double freq, double t, double duration, double b, double release, int velocity, int pitch, long start, long age, int sampleRate)
        {
            double attack;
            if (b > 0)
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
                double k = b < 1.0 ? b : 1.0;
                attack = (1.0 - k) * linear + k * bite;
            }
            else attack = t < 0.07 ? t / 0.07 : 1.0;

            double basePhase;
            if (b > 0)
            {
                double straight = b * HouseStyle.VibratoStraightMsAtExpression100 / 1000.0;
                double ramp = b * HouseStyle.VibratoRampMsAtExpression100 / 1000.0;
                basePhase = 2.0 * Math.PI * freq * (t + 0.003 * VibratoIntegral(t, straight, ramp));
            }
            else
            {
                basePhase = 2.0 * Math.PI * freq * t + (0.003 * freq / 5.0) * (1.0 - Math.Cos(2.0 * Math.PI * 5.0 * t));
            }

            double bright = velocity / 127.0;
            double floor = HouseStyle.StringsBloomFloorPerMille / 1000.0;
            double nyquist = sampleRate * 0.5;
            double maxDesk = StringDesks[StringDesks.Length - 1];
            long key = ((long)pitch << 32) ^ start;
            double sum = 0, weight = 0;
            for (int h = 1; h <= RichStringAmp.Length; h++)
            {
                if (freq * h * maxDesk >= nyquist) break;
                double amp = RichStringAmp[h - 1];
                double bloom = b > 0 ? Bloom(h, t, b, HouseStyle.StringsBloomMsAtExpression100, floor) : 1.0;
                double d = (freq * h - 300.0) / 180.0;
                double formant = 1.0 + 0.6 * Math.Exp(-d * d);
                double tilt = 1.0 + (bright - 0.5) * 0.4 * (h - 1);
                if (tilt < 0.2) tilt = 0.2;
                double a = amp * bloom * formant * tilt;
                weight += amp * StringDesks.Length;
                double phase = basePhase * h;
                for (int u = 0; u < StringDesks.Length; u++)
                    sum += a * Math.Sin(phase * StringDesks[u]);
            }
            double bow = 0.05 * White(key, age) * Math.Exp(-t / 0.03);
            return attack * release * (sum / weight + bow);
        }

        private static double RichHorn(double freq, double t, double duration, double b, double release, int velocity, int pitch, long start, long age, int sampleRate)
        {
            double attack = t < 0.035 ? t / 0.035 : 1.0;
            double swell = t < duration * 0.25 ? 0.7 + 0.3 * (t / Math.Max(duration * 0.25, 0.0001)) : 1.0;
            double bright = velocity / 127.0;
            double floor = HouseStyle.HornBloomFloorPerMille / 1000.0;
            double nyquist = sampleRate * 0.5;
            long key = ((long)pitch << 32) ^ start;
            double sum = 0, weight = 0;
            for (int h = 1; h <= RichHornAmp.Length; h++)
            {
                if (freq * h >= nyquist) break;
                double amp = RichHornAmp[h - 1];
                double bloom = b > 0 ? Bloom(h, t, b, HouseStyle.HornBloomMsAtExpression100, floor) : 1.0;
                double d = (freq * h - 600.0) / 350.0;
                double formant = 1.0 + 0.7 * Math.Exp(-d * d);
                double tilt = 1.0 + (bright - 0.5) * 0.5 * (h - 1);
                if (tilt < 0.2) tilt = 0.2;
                double a = amp * bloom * formant * tilt;
                weight += amp;
                sum += a * Math.Sin(2.0 * Math.PI * freq * h * t);
            }
            double breath = 0.04 * White(key, age) * Math.Exp(-t / 0.04);
            return attack * release * swell * (sum / weight + breath);
        }

        private static double RichBell(double freq, double t, double duration, double release, int velocity, int pitch, long start, long age, int sampleRate)
        {
            double attack = t < 0.002 ? t / 0.002 : 1.0;
            double bright = velocity / 127.0;
            double nyquist = sampleRate * 0.5;
            long key = ((long)pitch << 32) ^ start;
            double sum = 0, weight = 0;
            for (int h = 0; h < RichBellRatio.Length; h++)
            {
                if (freq * RichBellRatio[h] >= nyquist) break;
                double decay = Math.Exp(-(h + 1) * 2.2 * t / Math.Max(duration, 0.05));
                double amp = RichBellAmp[h] * (1.0 + (bright - 0.5) * 0.3 * h);
                if (amp < 0.05) amp = 0.05;
                sum += amp * decay * Math.Sin(2.0 * Math.PI * freq * RichBellRatio[h] * t);
                weight += RichBellAmp[h];
            }
            double strike = 0.08 * White(key, age) * Math.Exp(-t / 0.003);
            return attack * release * (sum / weight + strike);
        }

        /// <summary>The longest release fade of each timbre, in seconds; a short note fades over half its length.</summary>
        internal static double MaxFade(Timbre timbre)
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
