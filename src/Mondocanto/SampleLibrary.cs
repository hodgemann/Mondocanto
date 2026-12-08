// Copyright 2026 🪿 MAXIMUM GOOSE LABORATORY
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace Mondocanto
{
    /// <summary>One recorded take of a note: a WAV file plus how it maps and loops.</summary>
    internal sealed class SampleTake
    {
        public string Path = "";
        public float Trim = 1f;
        public bool Loop;
        /// <summary>Level the sustain to a steady tone — set for section takes, whose recordings
        /// carry one player's amplitude vibrato; a soloist's or horn's own swell is left as recorded.</summary>
        public bool Flatten;
        public long LoopStart, LoopEnd, Xfade;   // source frames
        /// <summary>
        /// The normalized waveform correlation between the loop's head and tail windows, measured
        /// when the loop points were chosen (0 when the fixed fallback points are kept). The seam
        /// crossfade blends linear weights (level-exact for correlated material) toward equal-power
        /// (level-exact for uncorrelated material) by this, so the wrap neither dips nor bumps.
        /// </summary>
        public double LoopCorrelation;
        public float[]? Data;                      // decoded mono, cached
        public int Rate;
        public long Frames;
        /// <summary>A pedal-off piano take whose tail carries the recorded damper fall.</summary>
        public bool Damper;
        /// <summary>
        /// Where the take's recorded release begins (source frame): the natural bow/breath release
        /// of a looping strings/horn take, or the damper fall of a <see cref="Damper"/> piano take.
        /// Equals <see cref="Frames"/> when no release was detected.
        /// </summary>
        public long ReleaseOnset;
        /// <summary>
        /// The recorded release's amplitude contour, normalized to start at 1 and end at 0, sampled
        /// at <see cref="ContourPoints"/> points. Shapes a strings/horn note's house release fade.
        /// </summary>
        public float[]? ReleaseContour;
        internal const int ContourPoints = 64;
    }

    /// <summary>A (key, velocity-layer) slot with one or more round-robin takes.</summary>
    internal sealed class SampleSlot
    {
        public int RootPitch, LoKey, HiKey, LoVel, HiVel;
        /// <summary>Lower wins when several sources cover a pitch, so a voice stays on one instrument.</summary>
        public int Priority;
        public readonly List<SampleTake> Takes = new List<SampleTake>();
    }

    /// <summary>
    /// The recorded samples behind <see cref="Sound.Sampled"/>, mapped onto the four house timbres.
    /// Loads lazily from a samples directory (see <see cref="TryFindRoot"/>); each take decodes on
    /// first use and stays cached. Selection is a pure function of pitch, velocity and note identity,
    /// so a render is deterministic and independent of the host's chunk size. The house and rich
    /// sounds never touch this library.
    /// </summary>
    internal sealed class SampleLibrary
    {
        internal SampleSlot[] Piano = Array.Empty<SampleSlot>();
        /// <summary>Pedal-off piano takes (the recorded damper fall), parallel to <see cref="Piano"/>.</summary>
        internal SampleSlot[] PianoDamped = Array.Empty<SampleSlot>();
        internal SampleSlot[] Strings = Array.Empty<SampleSlot>();
        internal SampleSlot[] Horn = Array.Empty<SampleSlot>();
        internal SampleSlot[] HornStac = Array.Empty<SampleSlot>();
        internal SampleSlot[] Bell = Array.Empty<SampleSlot>();

        private readonly object _gate = new object();
        private readonly string _root;

        private SampleLibrary(string root) { _root = root; }

        internal string Root => _root;

        /// <summary>
        /// Finds the samples directory: the MONDOCANTO_SAMPLES environment variable, else a
        /// "samples" folder walked up from the current directory and the assembly location.
        /// </summary>
        internal static bool TryFindRoot(out string root)
        {
            root = "";
            string? env = Environment.GetEnvironmentVariable("MONDOCANTO_SAMPLES");
            if (!string.IsNullOrWhiteSpace(env) && Directory.Exists(env)) { root = env; return true; }
            foreach (string start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
            {
                string? dir = start;
                while (!string.IsNullOrEmpty(dir))
                {
                    string candidate = Path.Combine(dir, "samples");
                    if (Directory.Exists(candidate) && LooksLikeLibrary(candidate)) { root = candidate; return true; }
                    dir = Path.GetDirectoryName(dir);
                }
            }
            return false;
        }

        private static bool LooksLikeLibrary(string dir)
        {
            return Directory.Exists(Path.Combine(dir, "vsco2ce"))
                || Directory.Exists(Path.Combine(dir, "piano162"))
                || Directory.Exists(Path.Combine(dir, "SalamanderGrandPianoV3_48khz24bit"));
        }

        /// <summary>Loads the map for a samples root. Returns null when the root has no usable samples.</summary>
        internal static SampleLibrary? Load(string root)
        {
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return null;
            var lib = new SampleLibrary(root);
            lib.Piano = BuildPiano(root, out SampleSlot[] damped);
            lib.PianoDamped = damped;
            lib.Strings = BuildStrings(root);
            lib.Horn = BuildHorn(root, false);
            lib.HornStac = BuildHorn(root, true);
            lib.Bell = BuildBell(root);
            if (lib.Piano.Length == 0 && lib.Strings.Length == 0 && lib.Horn.Length == 0 && lib.Bell.Length == 0)
                return null;
            return lib;
        }

        internal SampleSlot[] SlotsFor(Timbre timbre, Articulation articulation)
        {
            switch (timbre)
            {
                case Timbre.Strings: return Strings;
                case Timbre.Horn: return articulation == Articulation.Staccato && HornStac.Length > 0 ? HornStac : Horn;
                case Timbre.Bell: return Bell;
                default: return Piano;
            }
        }

        /// <summary>Decodes a take on first use and caches it. Thread-safe; deterministic.</summary>
        internal void EnsureDecoded(SampleTake take)
        {
            if (System.Threading.Volatile.Read(ref take.Data) != null) return;
            lock (_gate)
            {
                if (take.Data != null) return;
                byte[] bytes = File.ReadAllBytes(take.Path);
                float[] mono;
                int rate;
                if (SampleWav.TryDecode(bytes, out mono, out rate)) { }
                else { mono = Array.Empty<float>(); rate = 44100; }
                take.Rate = rate;
                take.Frames = mono.Length;
                take.ReleaseOnset = take.Frames;
                if (take.Frames > 0)
                {
                    if (take.Damper) DetectDamper(take, mono);
                    else if (take.Loop) DetectRelease(take, mono);
                }
                if (take.Loop && take.Frames > 0)
                {
                    // No embedded loop points: a crossfade loop over the settled sustain, past the
                    // attack and before the natural release. The crossfade hides the seam. The loop
                    // ends where the recorded release begins, so it never cycles through the fade.
                    long attack = Math.Min((long)(take.Rate * 1.5), take.Frames / 4);
                    long tail = take.ReleaseOnset < take.Frames
                        ? take.Frames - take.ReleaseOnset
                        : Math.Min((long)(take.Rate * 0.4), take.Frames / 8);
                    take.LoopStart = attack;
                    take.LoopEnd = take.Frames - tail;
                    long body = take.LoopEnd - take.LoopStart;
                    take.Xfade = Math.Min((long)(take.Rate * 0.3), body / 4);
                    if (take.LoopEnd <= take.LoopStart || take.Xfade <= 0) take.Loop = false;
                }
                if (take.Loop && take.Frames > 0)
                {
                    // Choose the loop points by waveform correlation rather than fixing them at the
                    // attack and release: correlated head/tail windows make the seam level-stable.
                    // A section take's recorded bow-change dip is located before flattening levels
                    // it (the timbral artifact survives the leveling) and excluded from the loop so
                    // it does not repeat once per pass.
                    long spanA = take.LoopStart, spanB = take.LoopEnd;
                    if (take.Flatten)
                    {
                        (spanA, spanB) = DipFreeSpan(take, mono);
                        FlattenSustain(take, mono);
                    }
                    ChooseLoop(take, mono, spanA, spanB);
                }
                // Publish the data last: a reader that sees Data non-null (the fast path above) is
                // guaranteed to see Rate, Frames, ReleaseOnset, the contour and the loop points too.
                System.Threading.Volatile.Write(ref take.Data, mono);
            }
        }

        // ---- release / damper detection (pure functions of the decoded take) ----

        /// <summary>RMS envelope in fixed windows, subsampled for speed; deterministic.</summary>
        private static double[] Envelope(float[] data, long frames, int rate, int winMs)
        {
            int win = Math.Max(1, rate * winMs / 1000);
            int count = (int)(frames / win);
            var env = new double[count];
            for (int k = 0; k < count; k++)
            {
                long i = (long)k * win;
                double s = 0; int c = 0;
                for (long j = i; j < i + win; j += 3) { double v = data[j]; s += v * v; c++; }
                env[k] = Math.Sqrt(s / Math.Max(1, c));
            }
            return env;
        }

        /// <summary>
        /// Finds a looping take's natural release: the last window near the sustain level, after
        /// which the envelope falls away to the end. Records its onset and amplitude contour
        /// so the sustain loop excludes it and the house fade can follow its shape.
        /// </summary>
        private static void DetectRelease(SampleTake take, float[] data)
        {
            double[] env = Envelope(data, take.Frames, take.Rate, 10);
            if (env.Length < 8) return;
            int a = env.Length / 6, b = (int)(env.Length * 0.8);
            double[] mid = new double[Math.Max(1, b - a)];
            Array.Copy(env, a, mid, 0, mid.Length);
            Array.Sort(mid);
            double sustain = mid[mid.Length / 2];
            if (sustain <= 0) return;
            double th = sustain * 0.8;
            int k = env.Length - 1;
            while (k > 0 && env[k] <= th) k--;
            long onset = (long)(k + 1) * Math.Max(1, take.Rate / 100);
            if (onset >= take.Frames - take.Rate / 7) return;   // no clear release: keep the fixed tail
            take.ReleaseOnset = onset;
            // Contour: the bow lift alone. The 10 ms envelope still carries the take's vibrato
            // pulse, which would flutter the house fade; the squared-envelope follower tracks the
            // lift. A lift only falls, so the contour follows its upper envelope (suffix max): a
            // running min would lock onto the first vibrato trough and dip the fade early.
            long rn = take.Frames - onset;
            if (rn < 2) return;
            double[] rel = SquaredEnvelope(data, onset, rn, Math.Max(1, take.Rate / 25));
            double start = rel[0];
            if (start <= 0) return;
            var contour = new float[SampleTake.ContourPoints];
            for (int p = 0; p < contour.Length; p++)
            {
                double f = (double)p / (contour.Length - 1) * (rn - 1);
                long i0 = (long)f; double fr = f - i0;
                double e = rel[i0] * (1 - fr) + rel[Math.Min(rn - 1, i0 + 1)] * fr;
                double v = e / start;
                contour[p] = (float)(v < 0 ? 0 : v > 1 ? 1 : v);
            }
            contour[contour.Length - 1] = 0f;
            for (int p = contour.Length - 2; p >= 0; p--)
                if (contour[p] < contour[p + 1]) contour[p] = contour[p + 1];
            contour[0] = 1f;
            take.ReleaseContour = contour;
        }

        /// <summary>
        /// Centered moving average of the squared signal: an envelope follower that smooths the
        /// carrier but tracks a ~5 Hz bow pulse. Pure function of the decoded take.
        /// </summary>
        private static double[] SquaredEnvelope(float[] data, long offset, long n, int w)
        {
            var env = new double[n];
            long lo = 0, hi = 0;
            double sum = 0;
            for (long i = 0; i < n; i++)
            {
                long wantLo = Math.Max(0, i - w / 2), wantHi = Math.Min(n, i + w / 2 + 1);
                while (hi < wantHi) { double v = data[offset + hi]; sum += v * v; hi++; }
                while (lo < wantLo) { double v = data[offset + lo]; sum -= v * v; lo++; }
                // Clamp roundoff: a window over digital silence can leave the sum a hair negative.
                env[i] = Math.Sqrt(Math.Max(0, sum) / (hi - lo));
            }
            return env;
        }

        /// <summary>
        /// Finds a pedal-off piano take's damper fall: a quiet thump near the end that rises out
        /// of the settled decay. The segment from there to the end is the recorded damper fall
        /// played at the note's release. A take that just decays to silence has no thump and so no
        /// fall — the search must not mistake the attack or the decay tail for one. The real thumps
        /// sit only ~2-3.5x above the noise floor, so there is no loudness threshold: a genuine
        /// thump is told by its rise out of the floor, not its level.
        /// </summary>
        private static void DetectDamper(SampleTake take, float[] data)
        {
            double[] env = Envelope(data, take.Frames, take.Rate, 10);
            if (env.Length < 4) { take.ReleaseOnset = take.Frames; return; }
            int win = Math.Max(1, take.Rate / 100);
            int w = Math.Min(env.Length, (int)(1.2 * take.Rate) / win);
            // Never reach back into the attack and early decay (the first third of the take).
            int tailStart = Math.Max(env.Length - w, env.Length / 3);
            if (tailStart >= env.Length - 1) { take.ReleaseOnset = take.Frames; return; }
            int pki = tailStart;
            for (int k = tailStart; k < env.Length; k++) if (env[k] > env[pki]) pki = k;
            double peak = env[pki];
            if (peak <= 0) { take.ReleaseOnset = take.Frames; return; }
            int onset = pki;
            while (onset > tailStart && env[onset] > peak * 0.5) onset--;
            // A genuine thump rises out of the floor: the walk-back stops before the window start.
            // If it reached the start, the "peak" is the decay itself, not a damper event.
            if (onset <= tailStart) { take.ReleaseOnset = take.Frames; return; }
            take.ReleaseOnset = Math.Min(take.Frames, (long)onset * win);
        }

        /// <summary>
        /// Levels a looping take's sustain to a steady section tone. The VSCO susvib recordings
        /// carry one player's deep ~5 Hz amplitude vibrato; a real section's vibrato desynchronizes
        /// across desks, so the pulse must go while the pitch vibrato, the bow catch and the
        /// recorded release stay. A centered moving average of the squared signal follows the
        /// pulse (40 ms: long enough to smooth the carrier, short enough to track a 5 Hz bow
        /// pulse); dividing by it normalizes the level. The gain eases in from 1 over 100 ms so
        /// the attack keeps its recorded shape, and the region ends at the loop end, never the
        /// release. The 0.05-of-median floor is a divide guard for near-silent windows.
        /// </summary>
        private static void FlattenSustain(SampleTake take, float[] data)
        {
            int rate = take.Rate;
            long start = Math.Min(rate / 10, take.Frames / 8);
            long n = take.LoopEnd - start;
            int w = Math.Max(1, rate / 25);
            if (n < 2 * w) return;
            double[] env = SquaredEnvelope(data, start, n, w);
            var sorted = (double[])env.Clone();
            Array.Sort(sorted);
            double med = sorted[sorted.Length / 2];
            if (med <= 0) return;
            long ramp = Math.Min(rate / 10, n);
            for (long i = 0; i < n; i++)
            {
                double g = med / Math.Max(env[i], med * 0.05);
                if (i < ramp) g = 1 + (g - 1) * i / ramp;
                data[start + i] = (float)(data[start + i] * g);
            }
        }

        /// <summary>
        /// The longest span of the settled sustain that avoids a recorded bow-change dip, read on
        /// the take before flattening levels it. A dip is a broad, deep envelope fall (below 0.45 of
        /// the sustain median for at least 120 ms) — wide enough to tell from the take's musical
        /// vibrato troughs, which are briefer. Returns the whole sustain when no dip-free span long
        /// enough to loop fits, so flattening's softened dip is kept rather than a too-short loop.
        /// </summary>
        private static (long a, long b) DipFreeSpan(SampleTake take, float[] data)
        {
            long start = take.LoopStart, end = take.LoopEnd;
            long n = end - start;
            int rate = take.Rate;
            int w = Math.Max(1, rate / 25);
            if (n < 4 * w) return (start, end);
            double[] env = SquaredEnvelope(data, start, n, w);
            var sorted = (double[])env.Clone();
            Array.Sort(sorted);
            double med = sorted[sorted.Length / 2];
            if (med <= 0) return (start, end);
            double th = med * 0.45;
            // SquaredEnvelope is one value per sample, so the run length and the span coordinates
            // are in samples (w is only its smoothing window, not a hop).
            int minRun = Math.Max(1, rate * 120 / 1000);
            var dips = new List<(long a, long b)>();
            int k = 0;
            while (k < env.Length)
            {
                if (env[k] < th)
                {
                    int s = k;
                    while (k < env.Length && env[k] < th) k++;
                    if (k - s >= minRun) dips.Add((start + s, start + k));
                }
                else k++;
            }
            if (dips.Count == 0) return (start, end);
            long minSpan = take.Xfade + Math.Max(take.Xfade, rate / 2);
            long bestA = start, bestB = start, bestLen = -1, cursor = start;
            foreach ((long a, long b) in dips)
            {
                long gapB = Math.Min(a, end);
                if (gapB - cursor > bestLen) { bestLen = gapB - cursor; bestA = cursor; bestB = gapB; }
                cursor = Math.Max(cursor, b);
            }
            if (end - cursor > bestLen) { bestLen = end - cursor; bestA = cursor; bestB = end; }
            return bestLen >= minSpan ? (bestA, bestB) : (start, end);
        }

        /// <summary>
        /// Chooses the loop points within <paramref name="a"/>..<paramref name="b"/> by waveform
        /// correlation: the head window at the loop start and the tail window that wraps into it
        /// should be as alike as possible, so the crossfade seam is level-stable. Candidate body
        /// lengths are rounded to the take's pitch period (estimated by autocorrelation) so the
        /// wrap lands in phase; the start is scanned across the span and the best-correlated pair
        /// wins (longest body, then earliest start, on ties). A pure function of the decoded take.
        /// </summary>
        private static void ChooseLoop(SampleTake take, float[] data, long a, long b)
        {
            take.LoopCorrelation = 0;
            long region = b - a;
            long xf = take.Xfade;
            int rate = take.Rate;
            long minL = Math.Max(xf, rate / 2);
            if (region < xf + minL || xf <= 0) return;   // too short to search: keep the fixed points
            long avail = region - xf;
            int period = EstimatePeriod(data, a + region / 4, Math.Min(region / 2, rate), rate);
            if (period < 1) period = 1;
            double bestRho = -1;
            long bestLs = take.LoopStart, bestL = avail;
            foreach (double frac in new[] { 1.0, 0.75, 0.5 })
            {
                long L = (long)(avail * frac);
                L = Math.Max(minL, L / period * period);
                if (L + xf > region) continue;
                long lsMax = b - xf - L;
                if (lsMax < a) continue;
                long step = Math.Max(1, (lsMax - a) / 256);
                for (long ls = a; ls <= lsMax; ls += step)
                {
                    double rho = Correlate(data, ls, ls + L, xf);
                    if (rho > bestRho) { bestRho = rho; bestLs = ls; bestL = L; }
                }
                double endRho = Correlate(data, lsMax, lsMax + L, xf);
                if (endRho > bestRho) { bestRho = endRho; bestLs = lsMax; bestL = L; }
            }
            if (bestRho < 0) return;
            take.LoopStart = bestLs;
            take.LoopEnd = bestLs + bestL + xf;
            take.Xfade = xf;
            take.LoopCorrelation = bestRho;
        }

        /// <summary>The pitch period in source frames, by autocorrelation of a sustain window.</summary>
        private static int EstimatePeriod(float[] data, long offset, long n, int rate)
        {
            int minLag = Math.Max(1, rate / 1000);
            int maxLag = Math.Max(minLag + 1, rate / 20);
            long window = Math.Min(n - maxLag, 4096);
            if (window < 64) return rate / 100;
            double best = -1;
            int bestLag = rate / 100;
            for (int lag = minLag; lag <= maxLag; lag++)
            {
                double s = 0, e1 = 0, e2 = 0;
                for (long j = 0; j < window; j += 2)
                {
                    double u = data[offset + j], v = data[offset + j + lag];
                    s += u * v; e1 += u * u; e2 += v * v;
                }
                double rho = e1 > 0 && e2 > 0 ? s / Math.Sqrt(e1 * e2) : 0;
                if (rho > best) { best = rho; bestLag = lag; }
            }
            return bestLag;
        }

        /// <summary>Normalized cross-correlation of two equal-length windows, subsampled for speed.</summary>
        private static double Correlate(float[] data, long i, long j, long len)
        {
            double s = 0, e1 = 0, e2 = 0;
            for (long k = 0; k < len; k += 4)
            {
                double u = data[i + k], v = data[j + k];
                s += u * v; e1 += u * u; e2 += v * v;
            }
            return e1 > 0 && e2 > 0 ? s / Math.Sqrt(e1 * e2) : 0;
        }

        // ---- piano ----

        private static SampleSlot[] BuildPiano(string root, out SampleSlot[] damped)
        {
            damped = Array.Empty<SampleSlot>();
            // Piano in 162 (grand, 5 dynamics, 2 round-robins) is the shipped piano; Salamander
            // (16 layers) and the CC0 uprights are alternates the loader also understands. Only
            // Piano in 162 ships pedal-off takes, so only it carries a recorded damper fall.
            string p162 = Path.Combine(root, "piano162");
            if (Directory.Exists(p162))
            {
                string? sfz = FindSfz(p162);
                if (sfz != null)
                {
                    SampleSlot[] slots = FromSfz(sfz, loop: false, trim: 2.2f, out SampleSlot[] ped);
                    if (slots.Length > 0) { damped = ped; return slots; }
                }
            }
            string yamaha = Path.Combine(root, "vcsl", "Chordophones", "Zithers", "Upright Piano, Yamaha", "Sustains");
            if (Directory.Exists(yamaha))
            {
                SampleSlot[] slots = ScanNamed(yamaha, Timbre.Piano, loop: false, dynOrder: null, trim: 4.0f, octaveOffset: 1);
                if (slots.Length > 0) return slots;
            }
            string ur1 = Path.Combine(root, "vsco2ce", "Keys", "Upright Nr1");
            if (Directory.Exists(ur1))
            {
                SampleSlot[] slots = ScanNamed(ur1, Timbre.Piano, loop: false, dynOrder: new[] { "pp", "mf", "f" }, trim: 4.0f, octaveOffset: 1);
                if (slots.Length > 0) return slots;
            }
            string salamander = Path.Combine(root, "SalamanderGrandPianoV3_48khz24bit");
            if (Directory.Exists(salamander))
            {
                string? sfz = FindSfz(salamander);
                if (sfz != null) return FromSfz(sfz, loop: false, trim: 4.0f, out _);
            }
            return Array.Empty<SampleSlot>();
        }

        private static string? FindSfz(string dir)
        {
            // Prefer the plain (non-retuned, non-NoFX) mapping; any .sfz will do.
            string[] all = Directory.GetFiles(dir, "*.sfz", SearchOption.AllDirectories);
            if (all.Length == 0) return null;
            Array.Sort(all, StringComparer.OrdinalIgnoreCase);
            // Prefer the close mic, then a plain (non-retuned, non-NoFX) mapping.
            foreach (string f in all)
                if (Path.GetFileName(f).ToLowerInvariant().Contains("close")) return f;
            foreach (string f in all)
            {
                string n = Path.GetFileName(f).ToLowerInvariant();
                if (!n.Contains("retuned") && !n.Contains("nofx")) return f;
            }
            return all[0];
        }

        // ---- strings ----

        private static SampleSlot[] BuildStrings(string root)
        {
            var slots = new List<SampleSlot>();
            string vsco = Path.Combine(root, "vsco2ce", "Strings");
            // VSCO names middle C "C3" (+12); the solo violin uses scientific names (0). Sections
            // outrank the solo so the strings voice stays a section across its register. The section
            // takes are leveled (flatten): their recordings carry one player's amplitude vibrato,
            // which a real section desynchronizes; the soloist's own vibrato is left as recorded.
            AddScan(slots, Path.Combine(vsco, "Cello Section", "susvib"), Timbre.Strings, loop: true, trim: 4.1f, octaveOffset: 1, priority: 0, flatten: true);
            AddScan(slots, Path.Combine(vsco, "Viola Section", "susvib"), Timbre.Strings, loop: true, trim: 5.0f, octaveOffset: 1, priority: 0, flatten: true);
            AddScan(slots, Path.Combine(vsco, "Violin Section", "susVib"), Timbre.Strings, loop: true, trim: 13.0f, octaveOffset: 1, priority: 0, flatten: true);
            AddScan(slots, Path.Combine(vsco, "Solo Violin", "Arco Vib"), Timbre.Strings, loop: true, dynOrder: new[] { "p", "f" }, trim: 7.7f, octaveOffset: 0, priority: 1);
            return slots.ToArray();
        }

        // ---- horn ----

        private static SampleSlot[] BuildHorn(string root, bool stac)
        {
            string dir = Path.Combine(root, "vsco2ce", "Brass", "F Horn", stac ? "stac" : "sus");
            if (!Directory.Exists(dir)) return Array.Empty<SampleSlot>();
            return ScanNamed(dir, Timbre.Horn, loop: !stac, dynOrder: null, trim: stac ? 2.4f : 11.5f, octaveOffset: 1);
        }

        // ---- bell ----

        private static SampleSlot[] BuildBell(string root)
        {
            var slots = new List<SampleSlot>();
            string idi = Path.Combine(root, "vcsl", "Idiophones", "Struck Idiophones");
            // VCSL names middle C "C3" (+12). Bells 1 (full dynamics) outranks Bells 2.
            AddScan(slots, Path.Combine(idi, "Tubular Bells 1"), Timbre.Bell, loop: false, dynOrder: new[] { "pp", "p", "f", "ff", "fff" }, trim: 3.5f, octaveOffset: 1, priority: 0);
            AddScan(slots, Path.Combine(idi, "Tubular Bells 2"), Timbre.Bell, loop: false, trim: 3.8f, octaveOffset: 1, priority: 1);
            return slots.ToArray();
        }

        private static void AddScan(List<SampleSlot> slots, string dir, Timbre timbre, bool loop, string[]? dynOrder = null, float trim = 1f, int octaveOffset = 0, int priority = 0, bool flatten = false)
        {
            if (!Directory.Exists(dir)) return;
            slots.AddRange(ScanNamed(dir, timbre, loop, dynOrder, trim, octaveOffset, priority, flatten));
        }

        /// <summary>
        /// Builds slots from a folder of WAVs named ..._NOTE_vN_rrN.wav (or _dyn_rrN). The note name
        /// gives the root pitch; the velocity token (vN / vlN / a dynamic word) gives the layer; the
        /// rr token gives round-robin alternates. Key ranges are the midpoints between neighbouring
        /// sampled roots, so every pitch maps to its nearest recorded note.
        /// </summary>
        private static SampleSlot[] ScanNamed(string dir, Timbre timbre, bool loop, string[]? dynOrder, float trim, int octaveOffset = 0, int priority = 0, bool flatten = false)
        {
            string[] files = Directory.GetFiles(dir, "*.wav", SearchOption.AllDirectories);
            var byRoot = new Dictionary<int, List<(int vel, string path)>>();
            foreach (string f in files)
            {
                string n = Path.GetFileNameWithoutExtension(f);
                int root = ParseNote(n);
                if (root < 0) continue;
                root += octaveOffset * 12;
                if (root < 0 || root > 127) continue;
                int vel = ParseVel(n, dynOrder, out _);
                if (!byRoot.TryGetValue(root, out var list)) { list = new List<(int, string)>(); byRoot[root] = list; }
                list.Add((vel, f));
            }
            if (byRoot.Count == 0) return Array.Empty<SampleSlot>();

            var bySlot = new Dictionary<(int, int), SampleSlot>();
            foreach (KeyValuePair<int, List<(int vel, string path)>> kv in byRoot)
            {
                int root = kv.Key;
                // Velocity bands are per root, from the layers THIS note actually has, so a note
                // missing a layer never borrows a distant recording's layer.
                var velSet = new SortedSet<int>();
                foreach (var p in kv.Value) velSet.Add(p.vel);
                int[] vels = new int[velSet.Count];
                velSet.CopyTo(vels);
                var band = new Dictionary<int, (int lo, int hi)>();
                for (int i = 0; i < vels.Length; i++)
                {
                    int lo = i == 0 ? 1 : (int)((long)127 * i / vels.Length) + 1;
                    int hi = i == vels.Length - 1 ? 127 : (int)((long)127 * (i + 1) / vels.Length);
                    band[vels[i]] = (lo, hi);
                }
                foreach (var p in kv.Value)
                {
                    var key = (root, p.vel);
                    if (!bySlot.TryGetValue(key, out SampleSlot? slot))
                    {
                        (int lo, int hi) = band[p.vel];
                        slot = new SampleSlot { RootPitch = root, LoKey = root, HiKey = root, LoVel = lo, HiVel = hi, Priority = priority };
                        bySlot[key] = slot;
                    }
                    slot.Takes.Add(new SampleTake { Path = p.path, Loop = loop, Trim = trim, Flatten = flatten });
                }
            }

            // Sort takes by path so round-robin order is stable, then widen key ranges to midpoints.
            var slots = new List<SampleSlot>(bySlot.Values);
            foreach (SampleSlot s in slots)
                s.Takes.Sort((a, b) => string.CompareOrdinal(a.Path, b.Path));
            AssignKeyRanges(slots);
            slots.Sort((a, b) => a.RootPitch != b.RootPitch ? a.RootPitch.CompareTo(b.RootPitch) : a.LoVel.CompareTo(b.LoVel));
            return slots.ToArray();
        }

        private static void AssignKeyRanges(List<SampleSlot> slots)
        {
            // Distinct roots across all velocity layers, sorted; each root owns the interval to the
            // midpoints of its neighbours. The outermost roots extend to the MIDI bounds.
            var roots = new SortedSet<int>();
            foreach (SampleSlot s in slots) roots.Add(s.RootPitch);
            int[] r = new int[roots.Count];
            roots.CopyTo(r);
            var range = new Dictionary<int, (int lo, int hi)>();
            for (int i = 0; i < r.Length; i++)
            {
                int lo = i == 0 ? 0 : (r[i - 1] + r[i]) / 2 + 1;
                int hi = i == r.Length - 1 ? 127 : (r[i] + r[i + 1]) / 2;
                range[r[i]] = (lo, hi);
            }
            foreach (SampleSlot s in slots)
            {
                (int lo, int hi) = range[s.RootPitch];
                s.LoKey = lo;
                s.HiKey = hi;
            }
        }

        // ---- minimal SFZ reader ----

        private static SampleSlot[] FromSfz(string sfzPath, bool loop, float trim, out SampleSlot[] damped)
        {
            string text = File.ReadAllText(sfzPath);
            string dir = Path.GetDirectoryName(sfzPath) ?? "";
            var regions = ParseSfzRegions(text);
            // When a mapping offers both pedal-up and pedal-down takes (Piano in 162), the pedal-down
            // (undamped, long) ones sustain the note and the pedal-up ones carry the recorded damper
            // fall. A mapping without pedal CCs (Salamander) is used as-is, with no damper map.
            bool hasPedalOn = false;
            foreach (var r in regions) if (r.LoCC64 >= 64) { hasPedalOn = true; break; }
            SampleSlot[] primary = BuildSfzSlots(regions, dir, loop, trim,
                reg => !hasPedalOn || reg.LoCC64 >= 64, damper: false);
            damped = hasPedalOn
                ? BuildSfzSlots(regions, dir, loop: false, trim, reg => reg.LoCC64 < 64, damper: true)
                : Array.Empty<SampleSlot>();
            return primary;
        }

        private static SampleSlot[] BuildSfzSlots(List<SfzRegion> regions, string dir, bool loop, float trim,
            Func<SfzRegion, bool> take, bool damper)
        {
            var slots = new List<SampleSlot>();
            // Group regions by (root, vel band) so seq_position / lorand alternates become takes.
            var bySlot = new Dictionary<(int, int, int), SampleSlot>();
            foreach (var reg in regions)
            {
                if (reg.Sample == null) continue;
                if (reg.Trigger == "release" || reg.Trigger == "release_key") continue;
                if (!take(reg)) continue;
                if (reg.LoKey < 0 || reg.HiKey < 0) continue;
                int root = reg.PitchKeycenter >= 0 ? reg.PitchKeycenter : (reg.LoKey + reg.HiKey) / 2;
                string path = ResolveSample(dir, reg.Sample);
                if (!File.Exists(path)) continue;
                var key = (root, reg.LoVel, reg.HiVel);
                if (!bySlot.TryGetValue(key, out SampleSlot? slot))
                {
                    slot = new SampleSlot
                    {
                        RootPitch = root,
                        LoKey = reg.LoKey,
                        HiKey = reg.HiKey,
                        LoVel = reg.LoVel < 0 ? 1 : reg.LoVel,
                        HiVel = reg.HiVel < 0 ? 127 : reg.HiVel,
                    };
                    bySlot[key] = slot;
                }
                slot.Takes.Add(new SampleTake
                {
                    Path = path,
                    Loop = loop || reg.LoopMode == "loop_continuous",
                    Trim = trim * DbToLinear(reg.Volume),
                    Damper = damper,
                });
            }
            foreach (SampleSlot s in bySlot.Values)
            {
                s.Takes.Sort((a, b) => string.CompareOrdinal(a.Path, b.Path));
                slots.Add(s);
            }
            slots.Sort((a, b) => a.RootPitch != b.RootPitch ? a.RootPitch.CompareTo(b.RootPitch) : a.LoVel.CompareTo(b.LoVel));
            return slots.ToArray();
        }

        private sealed class SfzRegion
        {
            public string? Sample;
            public int LoKey = -1, HiKey = -1, PitchKeycenter = -1;
            public int LoVel = -1, HiVel = -1;
            public float Volume;
            public string? LoopMode, Trigger;
            public int LoCC64 = -1, HiCC64 = -1;
        }

        private static List<SfzRegion> ParseSfzRegions(string text)
        {
            var regions = new List<SfzRegion>();
            var groupDefaults = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            SfzRegion? current = null;
            bool inGroup = false;
            // Tokenize: headers <...> and opcode words, ignoring // comments.
            int i = 0;
            var tokens = new List<string>();
            while (i < text.Length)
            {
                char c = text[i];
                if (c == '/' && i + 1 < text.Length && text[i + 1] == '/')
                {
                    while (i < text.Length && text[i] != '\n') i++;
                    continue;
                }
                if (c == '<')
                {
                    int end = text.IndexOf('>', i);
                    if (end < 0) break;
                    tokens.Add(text.Substring(i, end - i + 1));
                    i = end + 1;
                    continue;
                }
                if (char.IsWhiteSpace(c)) { i++; continue; }
                int start = i;
                // A sample path is the rest of the line and may contain spaces ("Piano in 162
                // Samples\..."); every other opcode value is a single whitespace-free word.
                if (AtOpcode(text, i, "sample="))
                {
                    while (i < text.Length && text[i] != '\n') i++;
                    tokens.Add(text.Substring(start, i - start).TrimEnd('\r', ' ', '\t'));
                    continue;
                }
                while (i < text.Length && !char.IsWhiteSpace(text[i]) && text[i] != '<') i++;
                tokens.Add(text.Substring(start, i - start));
            }
            foreach (string tok in tokens)
            {
                if (tok == "<group>")
                {
                    groupDefaults.Clear();
                    inGroup = true;
                    current = null;
                    continue;
                }
                if (tok == "<region>")
                {
                    current = new SfzRegion();
                    foreach (var kv in groupDefaults) ApplyOpcode(current, kv.Key, kv.Value);
                    regions.Add(current);
                    inGroup = false;
                    continue;
                }
                if (tok.StartsWith("<", StringComparison.Ordinal)) { inGroup = false; current = null; continue; }
                int eq = tok.IndexOf('=');
                if (eq <= 0) continue;
                string op = tok.Substring(0, eq);
                string val = tok.Substring(eq + 1);
                if (inGroup) groupDefaults[op] = val;
                else if (current != null) ApplyOpcode(current, op, val);
            }
            return regions;
        }

        private static void ApplyOpcode(SfzRegion r, string op, string val)
        {
            switch (op.ToLowerInvariant())
            {
                case "sample": r.Sample = val; break;
                case "lokey": r.LoKey = NoteOrInt(val); break;
                case "hikey": r.HiKey = NoteOrInt(val); break;
                case "key": r.LoKey = r.HiKey = NoteOrInt(val); break;
                case "pitch_keycenter": r.PitchKeycenter = NoteOrInt(val); break;
                case "lovel": r.LoVel = Int(val); break;
                case "hivel": r.HiVel = Int(val); break;
                case "volume": r.Volume = Float(val); break;
                case "loop_mode": r.LoopMode = val; break;
                case "trigger": r.Trigger = val; break;
                case "locc64": r.LoCC64 = Int(val); break;
                case "hicc64": r.HiCC64 = Int(val); break;
            }
        }

        private static string ResolveSample(string dir, string sample)
        {
            string rel = sample.Replace('\\', '/');
            // The fetch step converts FLAC sources to WAV siblings; the engine decodes WAV only.
            if (rel.EndsWith(".flac", StringComparison.OrdinalIgnoreCase))
                rel = rel.Substring(0, rel.Length - 5) + ".wav";
            return Path.GetFullPath(Path.Combine(dir, rel));
        }

        // ---- name parsing helpers ----

        private static readonly Dictionary<string, int> StepSemitone = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            { "C", 0 }, { "D", 2 }, { "E", 4 }, { "F", 5 }, { "G", 7 }, { "A", 9 }, { "B", 11 },
        };

        /// <summary>Finds a note name like C4, D#1, A#-1, Bb3 inside a file name and returns its MIDI number.</summary>
        private static int ParseNote(string name)
        {
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                if (!StepSemitone.ContainsKey(c.ToString())) continue;
                // A note token must be delimited (start, '_', '-', space) so "Sus" doesn't match S.
                if (i > 0)
                {
                    char p = name[i - 1];
                    if (p != '_' && p != '-' && p != ' ' && p != '.') continue;
                }
                int j = i + 1;
                int alter = 0;
                if (j < name.Length && (name[j] == '#' || name[j] == 'b'))
                {
                    alter = name[j] == '#' ? 1 : -1;
                    j++;
                }
                int k = j;
                bool neg = false;
                if (k < name.Length && name[k] == '-') { neg = true; k++; }
                int digits = k;
                while (k < name.Length && name[k] >= '0' && name[k] <= '9') k++;
                if (k == digits) continue;
                int octave = int.Parse(name.Substring(digits, k - digits), CultureInfo.InvariantCulture);
                if (neg) octave = -octave;
                int midi = (octave + 1) * 12 + StepSemitone[c.ToString()] + alter;
                if (midi < 0 || midi > 127) continue;
                return midi;
            }
            return -1;
        }

        private static int ParseVel(string name, string[]? dynOrder, out bool isDyn)
        {
            isDyn = false;
            // vlN or vN
            int idx = name.IndexOf("_vl", StringComparison.OrdinalIgnoreCase);
            if (idx >= 0) return DigitsAfter(name, idx + 3);
            idx = name.IndexOf("_v", StringComparison.OrdinalIgnoreCase);
            if (idx >= 0)
            {
                int v = DigitsAfter(name, idx + 2);
                if (v > 0) return v;
            }
            if (dynOrder != null)
            {
                for (int d = 0; d < dynOrder.Length; d++)
                {
                    if (name.IndexOf("_" + dynOrder[d] + "_", StringComparison.OrdinalIgnoreCase) >= 0
                        || name.EndsWith("_" + dynOrder[d], StringComparison.OrdinalIgnoreCase))
                    {
                        isDyn = true;
                        return d + 1;
                    }
                }
            }
            return 1;
        }

        private static int ParseRr(string name)
        {
            int idx = name.IndexOf("_rr", StringComparison.OrdinalIgnoreCase);
            if (idx >= 0) return Math.Max(1, DigitsAfter(name, idx + 3));
            return 1;
        }

        private static int DigitsAfter(string s, int at)
        {
            int k = at;
            while (k < s.Length && s[k] >= '0' && s[k] <= '9') k++;
            if (k == at) return 0;
            return int.Parse(s.Substring(at, k - at), CultureInfo.InvariantCulture);
        }

        private static int NoteOrInt(string val)
        {
            if (int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n)) return n;
            return ParseNote(val);
        }

        private static int Int(string val) => int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : 0;
        private static float Float(string val) => float.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out float f) ? f : 0f;
        private static float DbToLinear(float db) => db == 0 ? 1f : (float)Math.Pow(10.0, db / 20.0);

        private static bool AtOpcode(string text, int at, string op)
        {
            if (at + op.Length > text.Length) return false;
            return string.Compare(text, at, op, 0, op.Length, StringComparison.OrdinalIgnoreCase) == 0;
        }
    }
}