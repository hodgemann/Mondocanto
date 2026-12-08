// Copyright 2026 🪿 MAXIMUM GOOSE LABORATORY
// SPDX-License-Identifier: Apache-2.0

using System;

namespace Mondocanto
{
    /// <summary>
    /// Renders one note from recorded samples for <see cref="Sound.Sampled"/>. The value is a pure
    /// function of the note's identity (timbre, pitch, velocity, attack) and its age, so a render is
    /// deterministic and independent of the host's chunk size. Pitch is resampled from the take's
    /// recorded root; velocity selects a layer; round-robin alternates are chosen by a hash of the
    /// note identity. Sustained strings and horn loop their take with a crossfade; struck piano and
    /// bell play their natural decay. The house release/damper timing is applied as a multiplier, so
    /// articulation, pedal and gesture timing are honoured exactly as the additive voices honour them.
    /// </summary>
    internal static class SampledVoice
    {
        private static SampleLibrary? _library;
        private static bool _loaded;
        private static readonly object _gate = new object();

        internal static SampleLibrary? Library
        {
            get { EnsureLoaded(); return _library; }
        }

        internal static bool Available => Library != null;

        /// <summary>Overrides the library (tests point it at a small fixture). Null clears it.</summary>
        internal static void SetLibrary(SampleLibrary? library)
        {
            lock (_gate) { _library = library; _loaded = true; }
        }

        private static void EnsureLoaded()
        {
            if (_loaded) return;
            lock (_gate)
            {
                if (_loaded) return;
                if (SampleLibrary.TryFindRoot(out string root)) _library = SampleLibrary.Load(root);
                _loaded = true;
            }
        }

        /// <summary>
        /// One sample of a note at age <paramref name="t"/> seconds. <paramref name="release"/> is the
        /// house release/damper multiplier (1 while sounding, fading to 0 at the sounding end).
        /// <paramref name="damperStart"/> is the age (seconds) at which a piano's recorded damper fall
        /// begins, or negative when the note carries none; the fall rings past the sounding end.
        /// </summary>
        internal static double Wave(Timbre timbre, Articulation articulation, int pitch, int velocity,
            long start, double t, double dur, double decay, double release, int sampleRate, double damperStart)
        {
            SampleLibrary? lib = Library;
            if (lib == null) return 0;
            double v = 0;
            if (release > 0)
            {
                SampleSlot[] slots = lib.SlotsFor(timbre, articulation);
                if (slots.Length > 0)
                {
                    SampleSlot? primary = Select(slots, pitch, velocity);
                    if (primary != null && primary.Takes.Count > 0)
                    {
                        BlendLayers(slots, primary, velocity, out SampleSlot a, out double wa, out SampleSlot? b, out double wb);
                        v += wa * Sustain(lib, a, pitch, start, t, release);
                        if (b != null && wb > 0) v += wb * Sustain(lib, b, pitch, start, t, release);
                    }
                }
            }
            if (timbre == Timbre.Piano && damperStart >= 0 && t >= damperStart && lib.PianoDamped.Length > 0)
                v += Damper(lib, pitch, velocity, start, t - damperStart);
            return v;
        }

        /// <summary>One layer's take under the house release, or the recorded release contour for a loop.</summary>
        private static double Sustain(SampleLibrary lib, SampleSlot slot, int pitch, long start, double t, double release)
        {
            if (slot.Takes.Count == 0) return 0;
            SampleTake take = slot.Takes[RrIndex(pitch, start, slot.Takes.Count)];
            lib.EnsureDecoded(take);
            if (take.Frames == 0 || take.Data == null) return 0;
            double ratio = Math.Pow(2.0, (pitch - slot.RootPitch) / 12.0);
            double pos = t * take.Rate * ratio;
            if (!take.Loop && pos >= take.Frames) return 0;
            double v = SampleAt(take, pos);
            if (!take.Loop)
            {
                // Taper the last 30 ms of a struck take so an unfinished decay never clicks off.
                double endFade = take.Rate * 0.03;
                double remaining = take.Frames - pos;
                if (remaining < endFade) v *= Math.Max(0.0, remaining / endFade);
                return v * take.Trim * release;
            }
            // A looping strings/horn take follows its recorded release contour through the house
            // fade, so the note stops with the bow/breath's own taper rather than a linear ramp.
            double mult = release < 1 && take.ReleaseContour != null
                ? ContourAt(take.ReleaseContour, 1.0 - release)
                : release;
            return v * take.Trim * mult;
        }

        /// <summary>The recorded damper fall of the matching pedal-off take, at age <paramref name="age"/> into the fall.</summary>
        private static double Damper(SampleLibrary lib, int pitch, int velocity, long start, double age)
        {
            SampleSlot? slot = Select(lib.PianoDamped, pitch, velocity);
            if (slot == null || slot.Takes.Count == 0) return 0;
            SampleTake take = slot.Takes[RrIndex(pitch, start, slot.Takes.Count)];
            lib.EnsureDecoded(take);
            if (take.Frames == 0 || take.Data == null) return 0;
            double ratio = Math.Pow(2.0, (pitch - slot.RootPitch) / 12.0);
            double pos = take.ReleaseOnset + age * take.Rate * ratio;
            if (pos >= take.Frames) return 0;
            double v = SampleAt(take, pos);
            double endFade = take.Rate * 0.03;
            double remaining = take.Frames - pos;
            if (remaining < endFade) v *= Math.Max(0.0, remaining / endFade);
            return v * take.Trim;
        }

        /// <summary>
        /// Extra frames a piano note sounds past its end: the recorded damper fall's length, resampled.
        /// Zero for every other timbre and for a library with no pedal-off takes. Pure note identity.
        /// </summary>
        internal static long DamperTailFrames(Timbre timbre, int pitch, int velocity, long start, int sampleRate)
        {
            if (timbre != Timbre.Piano) return 0;
            SampleLibrary? lib = Library;
            if (lib == null || lib.PianoDamped.Length == 0) return 0;
            SampleSlot? slot = Select(lib.PianoDamped, pitch, velocity);
            if (slot == null || slot.Takes.Count == 0) return 0;
            SampleTake take = slot.Takes[RrIndex(pitch, start, slot.Takes.Count)];
            lib.EnsureDecoded(take);
            if (take.Frames == 0) return 0;
            double ratio = Math.Pow(2.0, (pitch - slot.RootPitch) / 12.0);
            double seconds = (take.Frames - take.ReleaseOnset) / (take.Rate * ratio);
            return (long)Math.Ceiling(seconds * sampleRate);
        }

        /// <summary>
        /// Crossfades the two dynamic layers bracketing the velocity at the selected root, so dynamics
        /// glide between layers instead of switching hard at a band edge. Weights are a pure function
        /// of velocity: triangular interpolation between the layers' band centres.
        /// </summary>
        private static void BlendLayers(SampleSlot[] slots, SampleSlot primary, int velocity,
            out SampleSlot a, out double wa, out SampleSlot? b, out double wb)
        {
            int vel = velocity < 1 ? 1 : velocity > 127 ? 127 : velocity;
            a = primary; wa = 1; b = null; wb = 0;
            // Scan the root's layers once, allocation-free (this runs per sample): the nearest centre
            // below and above the velocity bracket it; the extreme centres cover the outer ranges.
            SampleSlot? lower = null, upper = null, minL = null, maxL = null;
            double lc = double.NegativeInfinity, uc = double.PositiveInfinity;
            double minC = double.PositiveInfinity, maxC = double.NegativeInfinity;
            foreach (SampleSlot s in slots)
            {
                if (s.RootPitch != primary.RootPitch || s.Priority != primary.Priority) continue;
                double c = (s.LoVel + s.HiVel) / 2.0;
                if (c < minC) { minC = c; minL = s; }
                if (c > maxC) { maxC = c; maxL = s; }
                if (c <= vel && c > lc) { lc = c; lower = s; }
                if (c >= vel && c < uc) { uc = c; upper = s; }
            }
            if (minL == null) return;
            if (vel <= minC) { a = minL!; return; }
            if (vel >= maxC) { a = maxL!; return; }
            if (lower == null || upper == null || lower == upper) { a = lower ?? upper ?? primary; return; }
            double w = uc > lc ? (vel - lc) / (uc - lc) : 0;
            a = lower; wa = 1 - w; b = upper; wb = w;
        }

        private static double ContourAt(float[] contour, double progress)
        {
            if (progress <= 0) return contour[0];
            if (progress >= 1) return contour[contour.Length - 1];
            double f = progress * (contour.Length - 1);
            int i = (int)f; double fr = f - i;
            return contour[i] * (1 - fr) + contour[i + 1] * fr;
        }

        private static SampleSlot? Select(SampleSlot[] slots, int pitch, int velocity)
        {
            // Voicing/tenuto lifts can push velocity past 127; clamp for layer selection so the note
            // still sounds (the mix gain keeps the lifted velocity, as the house voice does).
            int vel = velocity < 1 ? 1 : velocity > 127 ? 127 : velocity;
            SampleSlot? best = null;
            foreach (SampleSlot s in slots)
            {
                if (vel < s.LoVel || vel > s.HiVel) continue;
                if (pitch < s.LoKey || pitch > s.HiKey) continue;
                if (Better(s, best, pitch)) best = s;
            }
            if (best != null) return best;
            // No slot spans this pitch: fall back to the nearest recorded root at this velocity.
            foreach (SampleSlot s in slots)
            {
                if (vel < s.LoVel || vel > s.HiVel) continue;
                if (Better(s, best, pitch)) best = s;
            }
            return best;
        }

        // Lower priority wins (a section over a solo), then the nearest root, then the narrowest key
        // range, then the highest velocity layer — so a voice stays on one instrument across notes.
        private static bool Better(SampleSlot s, SampleSlot? best, int pitch)
        {
            if (best == null) return true;
            if (s.Priority != best.Priority) return s.Priority < best.Priority;
            int ds = Math.Abs(s.RootPitch - pitch), db = Math.Abs(best.RootPitch - pitch);
            if (ds != db) return ds < db;
            int ws = s.HiKey - s.LoKey, wb = best.HiKey - best.LoKey;
            if (ws != wb) return ws < wb;
            return s.LoVel > best.LoVel;
        }

        private static int RrIndex(int pitch, long start, int count)
        {
            if (count <= 1) return 0;
            unchecked
            {
                ulong x = (ulong)pitch * 0x9E3779B97F4A7C15UL + (ulong)start * 0xD1B54A32D192ED03UL;
                x ^= x >> 30; x *= 0xBF58476D1CE4E5B9UL;
                x ^= x >> 27; x *= 0x94D049BB133111EBUL;
                x ^= x >> 31;
                return (int)(x % (ulong)count);
            }
        }

        /// <summary>Catmull-Rom (4-point cubic) interpolation at a fractional source position.</summary>
        private static double SampleAt(SampleTake take, double pos)
        {
            if (pos < 0) pos = 0;
            long i = (long)pos;
            double f = pos - i;
            double y0 = Frame(take, i - 1);
            double y1 = Frame(take, i);
            double y2 = Frame(take, i + 1);
            double y3 = Frame(take, i + 2);
            double a = -0.5 * y0 + 1.5 * y1 - 1.5 * y2 + 0.5 * y3;
            double b = y0 - 2.5 * y1 + 2.0 * y2 - 0.5 * y3;
            double c = -0.5 * y0 + 0.5 * y2;
            return ((a * f + b) * f + c) * f + y1;
        }

        /// <summary>
        /// One source frame, mapped through the sustain loop when the take loops. The loop body is
        /// [LoopStart, LoopEnd - Xfade); its first Xfade frames crossfade in the tail that precedes
        /// the wrap, so the seam is continuous. The crossfade weights blend equal-power (level-exact
        /// for uncorrelated head/tail, which would dip 3 dB under linear weights) toward linear
        /// (level-exact for the correlated material the loop-point search chose) by the take's
        /// measured head/tail correlation, so the wrap neither dips nor bumps.
        /// </summary>
        private static double Frame(SampleTake take, long i)
        {
            float[] data = take.Data!;
            if (take.Loop && i >= take.LoopStart)
            {
                long ls = take.LoopStart, le = take.LoopEnd, xf = take.Xfade;
                long period = le - ls - xf;
                if (period > 0)
                {
                    double rho = take.LoopCorrelation;
                    if (i < le)
                    {
                        // First pass: play straight (no click on entry), then crossfade the tail into
                        // the head so the wrap continues seamlessly from ls+xf.
                        if (i < le - xf) return data[i];
                        double t = (double)(i - (le - xf)) / xf;
                        double eqH = Math.Sqrt(t), eqT = Math.Sqrt(1.0 - t);
                        double wH = eqH + rho * (t - eqH);
                        double wT = eqT + rho * ((1.0 - t) - eqT);
                        return data[i] * wT + data[ls + (i - (le - xf))] * wH;
                    }
                    // Later passes cycle for ANY index — the note may ring far longer than the sample.
                    long q = (i - ls) % period;
                    double v = data[ls + q];
                    if (q < xf)
                    {
                        double t = (double)q / xf;
                        double eqH = Math.Sqrt(t), eqT = Math.Sqrt(1.0 - t);
                        double wH = eqH + rho * (t - eqH);
                        double wT = eqT + rho * ((1.0 - t) - eqT);
                        v = v * wH + data[le - xf + q] * wT;
                    }
                    return v;
                }
            }
            if (i < 0) i = 0;
            if (i >= take.Frames) i = take.Frames - 1;
            return data[i];
        }
    }
}