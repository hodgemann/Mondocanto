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
            for (long sample = overlapStart; sample < overlapEnd; sample++)
            {
                double t = ((double)sample - (double)start) / sampleRate;
                dst[offset + (int)(sample - from)] += (float)(gain * Wave(timbre, freq, t, dur, decay));
            }
        }

        public static double Wave(Timbre timbre, double freq, double t, double duration)
        {
            return Wave(timbre, freq, t, duration, duration);
        }

        public static double Wave(Timbre timbre, double freq, double t, double duration, double decay)
        {
            switch (timbre)
            {
                case Timbre.Strings: return Strings(freq, t, duration);
                case Timbre.Horn: return Horn(freq, t, duration);
                case Timbre.Bell: return Bell(freq, t, duration);
                default: return Piano(freq, t, duration, decay);
            }
        }

        private static double ReleaseEnvelope(double t, double duration, double maxFade)
        {
            double fade = Math.Min(maxFade, duration * 0.5);
            if (fade <= 0 || t <= duration - fade) return 1.0;
            double release = (duration - t) / fade;
            return release < 0 ? 0 : release;
        }

        private static double Piano(double freq, double t, double duration, double decay)
        {
            double attack = t < 0.004 ? t / 0.004 : 1.0;
            double release = ReleaseEnvelope(t, duration, 0.015);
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

        private static double Strings(double freq, double t, double duration)
        {
            double attack = t < 0.07 ? t / 0.07 : 1.0;
            double release = ReleaseEnvelope(t, duration, 0.1);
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

        private static double Horn(double freq, double t, double duration)
        {
            double attack = t < 0.035 ? t / 0.035 : 1.0;
            double release = ReleaseEnvelope(t, duration, 0.08);
            double swell = t < duration * 0.25 ? 0.7 + 0.3 * (t / Math.Max(duration * 0.25, 0.0001)) : 1.0;
            double sum = 0, weight = 0;
            for (int h = 1; h <= HornAmp.Length; h++)
            {
                sum += HornAmp[h - 1] * Math.Sin(2.0 * Math.PI * freq * h * t);
                weight += HornAmp[h - 1];
            }
            return attack * release * swell * sum / weight;
        }

        private static double Bell(double freq, double t, double duration)
        {
            double attack = t < 0.002 ? t / 0.002 : 1.0;
            double release = ReleaseEnvelope(t, duration, 0.015);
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
