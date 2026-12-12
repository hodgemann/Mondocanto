// Copyright 2026 🪿 MAXIMUM GOOSE LABORATORY
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Mondocanto
{
    /// <summary>
    /// The performer's phrasing where the page writes none. Most MIDI files and many generated
    /// scores carry no phrase marks, so rubato, roll and breath would have no span to shape. This
    /// reads phrases from the notes themselves, for every stretch of the score that no written
    /// phrase mark covers:
    /// <list type="bullet">
    /// <item>The line it listens to is the top note of each onset, across every voice of the page.</item>
    /// <item>A phrase boundary is likelier after silence (the whole score resting, or the top line
    /// resting), after a note held longer than the one before it, after a cadence-like arrival (a
    /// note of a beat or more, on the beat, reached by step), and before a wide leap.</item>
    /// <item>Phrases group in whole bars when they can, preferring four, then two or eight, and
    /// stay between <see cref="HouseStyle.InferredPhraseMinBars"/> and
    /// <see cref="HouseStyle.InferredPhraseMaxBars"/> bars where the notes allow.</item>
    /// </list>
    /// A phrase starts on its first onset (a pickup belongs to the phrase it leads into) and ends
    /// where its last note ends. Inferred phrases never overlap a written one, so a written mark
    /// and its dynamics always win where they are. The reading depends only on the page — every
    /// voice at every level — so an intensity change never moves a phrase. Integer arithmetic
    /// only: the same score always reads the same phrases.
    /// </summary>
    public static class PhraseInference
    {
        // Boundary evidence, in points. A phrase costs PhraseCost, so a boundary needs evidence (or
        // a good bar grouping) to be taken. These weigh the cues against each other; they are not
        // heard on their own.
        private const int RestPoints = 4;
        private const int BreathPoints = 2;
        private const int TopRestPoints = 2;
        private const int LongNotePoints = 2;
        private const int LongerThanNextPoints = 1;
        private const int ArrivalPoints = 2;
        private const int DownbeatArrivalPoints = 1;
        private const int LeapPoints = 1;
        private const int LeapSemitones = 7;
        private const int StepSemitones = 2;
        private const int FourBarPoints = 3;
        private const int TwoOrEightBarPoints = 2;
        private const int WholeBarPoints = 1;
        private const int PhraseCost = 3;
        private const int OutOfRangePenalty = 10;

        private struct Onset
        {
            public long Tick;
            public int Pitch;
            public long Duration;
            public long End;
        }

        /// <summary>
        /// The phrases read from the notes of every stretch no written phrase mark covers, in
        /// order. Each has the written dynamic 1000 at both ends: inferring a phrase never writes
        /// a dynamic. Empty for a score with no divisions, no meter or no notes, and for a score
        /// whose written phrase marks cover every onset. A stretch between written marks shorter
        /// than the shortest inferred phrase is left alone.
        /// </summary>
        public static PhraseMark[] Infer(Score? score)
        {
            if (score == null || score.Divisions <= 0 || score.BeatsPerBar <= 0) return Array.Empty<PhraseMark>();
            ScoreNote[] notes = score.Notes ?? Array.Empty<ScoreNote>();
            var list = new List<ScoreNote>(notes.Length);
            for (int i = 0; i < notes.Length; i++)
            {
                ScoreNote n = notes[i];
                if (n == null || n.Start < 0 || n.Duration <= 0 || n.Start > long.MaxValue - n.Duration) continue;
                list.Add(n);
            }
            if (list.Count == 0) return Array.Empty<PhraseMark>();
            list.Sort(delegate (ScoreNote a, ScoreNote b)
            {
                int cmp = a.Start.CompareTo(b.Start);
                if (cmp != 0) return cmp;
                cmp = b.Pitch.CompareTo(a.Pitch);
                if (cmp != 0) return cmp;
                return b.Duration.CompareTo(a.Duration);
            });
            // One onset per written attack time: its top note and the latest release of the onset.
            var onsets = new List<Onset>();
            for (int i = 0; i < list.Count;)
            {
                int j = i;
                long end = 0;
                while (j < list.Count && list[j].Start == list[i].Start)
                {
                    long e = list[j].Start + list[j].Duration;
                    if (e > end) end = e;
                    j++;
                }
                onsets.Add(new Onset { Tick = list[i].Start, Pitch = list[i].Pitch, Duration = list[i].Duration, End = end });
                i = j;
            }
            // The score-wide sounding end before each onset: silence before an onset is a breath.
            var soundingBefore = new long[onsets.Count];
            long running = 0;
            for (int i = 0; i < onsets.Count; i++)
            {
                soundingBefore[i] = running;
                if (onsets[i].End > running) running = onsets[i].End;
            }

            List<long[]> written = Covered(score.Phrases ?? Array.Empty<PhraseMark>());
            bool anyWritten = written.Count > 0;
            long div = score.Divisions;
            long bar = div * score.BeatsPerBar;
            long minLength = Math.Max(bar * HouseStyle.InferredPhraseMinBars, div * HouseStyle.InferredPhraseMinQuarters);
            long maxLength = Math.Max(bar * HouseStyle.InferredPhraseMaxBars, div * HouseStyle.InferredPhraseMaxQuarters);

            var result = new List<PhraseMark>();
            int k = 0;
            while (k < onsets.Count)
            {
                if (IsCovered(written, onsets[k].Tick)) { k++; continue; }
                // A stretch: uncovered onsets with no written mark beginning between them.
                long limit = NextWrittenStart(written, onsets[k].Tick);
                int stop = k + 1;
                while (stop < onsets.Count && onsets[stop].Tick < limit) stop++;
                long regionEnd = 0;
                for (int i = k; i < stop; i++) if (onsets[i].End > regionEnd) regionEnd = onsets[i].End;
                if (regionEnd > limit) regionEnd = limit;
                if (!anyWritten || regionEnd - onsets[k].Tick >= minLength)
                    Segment(onsets, soundingBefore, k, stop, regionEnd, div, bar, minLength, maxLength, result);
                k = stop;
            }
            return result.ToArray();
        }

        /// <summary>
        /// Which voices are written at one flat velocity: two or more notes, every one at the same
        /// velocity. Such a voice says nothing about where the weight of the bar falls, so inside an
        /// inferred phrase the performer gives it a metric accent.
        /// </summary>
        public static bool[] FlatVoices(Score? score)
        {
            if (score == null) return Array.Empty<bool>();
            Voice[] voices = score.Voices ?? Array.Empty<Voice>();
            var count = new int[voices.Length];
            var velocity = new int[voices.Length];
            var flat = new bool[voices.Length];
            for (int i = 0; i < flat.Length; i++) flat[i] = true;
            ScoreNote[] notes = score.Notes ?? Array.Empty<ScoreNote>();
            for (int i = 0; i < notes.Length; i++)
            {
                ScoreNote n = notes[i];
                if (n == null || n.Voice < 0 || n.Voice >= voices.Length) continue;
                if (count[n.Voice] == 0) velocity[n.Voice] = n.Velocity;
                else if (velocity[n.Voice] != n.Velocity) flat[n.Voice] = false;
                count[n.Voice]++;
            }
            for (int i = 0; i < flat.Length; i++) if (count[i] < 2) flat[i] = false;
            return flat;
        }

        /// <summary>
        /// Says what the performer will shape on a score without written phrasing, as notices:
        /// <list type="bullet">
        /// <item>With the Phrasing gesture, a score with no phrase marks names how many phrases
        /// the performer reads from the notes and how many voices take a metric accent; a score
        /// whose marks leave stretches open names how many phrases fill them.</item>
        /// <item>Without it, a score with no phrase marks says that rubato and breath have nothing
        /// to shape.</item>
        /// </list>
        /// Says nothing at expression 0, where the page plays as written, and nothing for a score
        /// whose written marks cover every onset. Like <see cref="Technique.Check"/>, it never
        /// blocks a performance. Returns false, and adds nothing, for an invalid score or plan.
        /// </summary>
        public static bool Check(Score? score, PerformancePlan? plan, IList<string> notices)
        {
            if (notices == null) throw new ArgumentNullException(nameof(notices));
            var issues = new List<string>();
            long nominal;
            if (!Performer.Validate(score, plan, issues, out nominal) || score == null || plan == null) return false;
            if (plan.Expression <= 0) return true;
            int written = (score.Phrases ?? Array.Empty<PhraseMark>()).Length;
            if ((plan.Gestures & HouseGestures.Phrasing) == 0)
            {
                if (written == 0)
                    notices.Add("music.phrase: the score has no phrase marks and phrasing is isolated out: rubato and breath have nothing to shape");
                return true;
            }
            PhraseMark[] inferred = Infer(score);
            if (inferred.Length == 0) return true;
            string count = inferred.Length.ToString(CultureInfo.InvariantCulture);
            string phrases = inferred.Length == 1 ? " phrase" : " phrases";
            if (written > 0)
            {
                notices.Add("music.phrase: the written phrase marks leave stretches open: the performer reads " + count + phrases + " there from the notes");
                return true;
            }
            int flat = 0;
            foreach (bool f in FlatVoices(score)) if (f) flat++;
            string accent = flat == 0 ? ""
                : ", with a metric accent on " + flat.ToString(CultureInfo.InvariantCulture) + (flat == 1 ? " voice" : " voices") + " of flat velocity";
            notices.Add("music.phrase: the score has no phrase marks: the performer reads " + count + phrases + " from the notes" + accent);
            return true;
        }

        /// <summary>
        /// The inferred dynamic factor at <paramref name="tick"/> inside an inferred phrase, in parts
        /// per thousand, already scaled by <paramref name="amount"/> (expression × response / 100,
        /// so 1000 is expression 100 at level 0): the arch, times the metric accent for a flat voice.
        /// </summary>
        internal static long ShapePerMille(PhraseMark phrase, long tick, bool flatVoice, long div, long bar, int beatsPerBar, long amount)
        {
            long span = phrase.End - phrase.Start;
            if (span < 1) span = 1;
            long u = (tick - phrase.Start) * 1000L / span;
            if (u < 0) u = 0;
            if (u > 1000) u = 1000;
            long peakAt = HouseStyle.InferredArchPeakAtPerMille;
            long arch = u <= peakAt
                ? HouseStyle.InferredArchStartPerMille + (HouseStyle.InferredArchPeakPerMille - (long)HouseStyle.InferredArchStartPerMille) * u / peakAt
                : HouseStyle.InferredArchPeakPerMille + (HouseStyle.InferredArchEndPerMille - (long)HouseStyle.InferredArchPeakPerMille) * (u - peakAt) / (1000L - peakAt);
            System.Numerics.BigInteger factor = Scale(arch, amount);
            if (flatVoice) factor = factor * Scale(MetricPerMille(tick, div, bar, beatsPerBar), amount) / 1000;
            if (factor < 0) return 0;
            if (factor > long.MaxValue) return long.MaxValue;
            return (long)factor;
        }

        private static System.Numerics.BigInteger Scale(long perMille, long amount)
        {
            System.Numerics.BigInteger value = 1000 + (System.Numerics.BigInteger)(perMille - 1000L) * amount / 1000;
            return value < 0 ? System.Numerics.BigInteger.Zero : value;
        }

        private static long MetricPerMille(long tick, long div, long bar, int beatsPerBar)
        {
            if (bar <= 0 || div <= 0) return 1000;
            long inBar = tick % bar;
            if (inBar == 0) return HouseStyle.MetricDownbeatPerMille;
            if (beatsPerBar >= 4 && beatsPerBar % 2 == 0 && inBar == bar / 2) return HouseStyle.MetricHalfBarPerMille;
            if (tick % div == 0) return 1000;
            return HouseStyle.MetricOffbeatPerMille;
        }

        private static void Segment(List<Onset> onsets, long[] soundingBefore, int from, int to, long regionEnd,
            long div, long bar, long minLength, long maxLength, List<PhraseMark> result)
        {
            int m = to - from;
            var t = new long[m];
            var anchor = new long[m + 1];
            var boundary = new int[m];
            for (int i = 0; i < m; i++)
            {
                t[i] = onsets[from + i].Tick;
                // A pickup within a beat of the bar line counts its phrase from the bar line.
                long inBar = t[i] % bar;
                anchor[i] = inBar != 0 && bar - inBar <= div ? t[i] + (bar - inBar) : t[i];
            }
            anchor[m] = regionEnd > t[m - 1] ? regionEnd : t[m - 1] + 1;
            long half = Math.Max(1, div / 2);
            for (int i = 1; i < m; i++)
            {
                Onset now = onsets[from + i], prev = onsets[from + i - 1];
                int points = 0;
                long silence = now.Tick - soundingBefore[from + i];
                if (silence >= half) points += RestPoints;
                else if (silence > 0) points += BreathPoints;
                if (now.Tick - (prev.Tick + prev.Duration) >= half) points += TopRestPoints;
                long prevIoi = now.Tick - prev.Tick;
                long beforeIoi = i >= 2 ? prev.Tick - onsets[from + i - 2].Tick : prevIoi;
                long nextIoi = i + 1 < m ? onsets[from + i + 1].Tick - now.Tick : now.Duration;
                if (i >= 2 && prevIoi >= 2 * beforeIoi && prevIoi >= half) points += LongNotePoints;
                if (prevIoi > nextIoi) points += LongerThanNextPoints;
                if (i >= 2 && prev.Tick % div == 0 && prevIoi >= div
                    && Math.Abs((long)prev.Pitch - onsets[from + i - 2].Pitch) <= StepSemitones)
                {
                    points += ArrivalPoints;
                    if (prev.Tick % bar == 0) points += DownbeatArrivalPoints;
                }
                if (Math.Abs((long)now.Pitch - prev.Pitch) >= LeapSemitones) points += LeapPoints;
                boundary[i] = points;
            }
            int[] next = Group(anchor, boundary, bar, minLength, maxLength);
            for (int i = 0; i < m; i = next[i])
            {
                int j = next[i];
                long cap = j < m ? t[j] : regionEnd;
                long end = 0;
                for (int c = i; c < j; c++) if (onsets[from + c].End > end) end = onsets[from + c].End;
                if (end > cap) end = cap;
                if (end <= t[i]) end = t[i] + 1;
                result.Add(new PhraseMark { Start = t[i], End = end });
            }
        }

        /// <summary>
        /// The best grouping of a stretch: for each onset, where its phrase ends (the next phrase's
        /// first onset, or <c>m</c> for the stretch's end). A phrase from i to j scores the boundary
        /// evidence at j, its bar-grouping points and a penalty outside the length range, less the
        /// cost of a phrase; ties keep the longer phrase. Every candidate end within the longest
        /// phrase is weighed, through a range-maximum tree, so a dense stretch costs n log n per
        /// bar grouping, never a scan of every pair of onsets.
        /// </summary>
        internal static int[] Group(long[] anchor, int[] boundary, long bar, long minLength, long maxLength)
        {
            int m = boundary.Length;
            var best = new long[m + 1];
            var next = new int[m + 1];
            int size = 1;
            while (size < Math.Max(1, m)) size <<= 1;
            var treeValue = new long[2 * size];
            var treeIndex = new int[2 * size];
            for (int i = 0; i < 2 * size; i++) { treeValue[i] = long.MinValue; treeIndex[i] = -1; }
            for (int i = m - 1; i >= 0; i--)
            {
                long bestScore = long.MinValue;
                int bestNext = -1;
                void Offer(long score, int j)
                {
                    if (score > bestScore || (score == bestScore && j > bestNext)) { bestScore = score; bestNext = j; }
                }
                long Penalty(long length, int j)
                {
                    long pen = 0;
                    if (length < minLength && (j < m || i > 0)) pen += OutOfRangePenalty;
                    if (length > maxLength) pen += OutOfRangePenalty;
                    return pen;
                }
                // The candidate ends: every onset whose phrase stays within the longest phrase, and
                // the next onset however far it is.
                int hi = UpperBound(anchor, i + 1, m + 1, anchor[i] + maxLength) - 1;
                if (hi < i + 1)
                {
                    long length = anchor[i + 1] - anchor[i];
                    Offer((i + 1 < m ? boundary[i + 1] : 0) + LengthPoints(length, bar) - PhraseCost - Penalty(length, i + 1) + best[i + 1], i + 1);
                }
                else
                {
                    if (hi == m)
                    {
                        long length = anchor[m] - anchor[i];
                        Offer(LengthPoints(length, bar) - PhraseCost - Penalty(length, m), m);
                    }
                    int last = Math.Min(hi, m - 1);
                    if (last >= i + 1)
                    {
                        // Ends short of the shortest phrase, then ends within range; bar points are
                        // weighed exactly below, so here they count as none.
                        int lo = LowerBound(anchor, i + 1, last + 1, anchor[i] + minLength);
                        if (lo > i + 1)
                        {
                            Query(treeValue, treeIndex, size, i + 1, lo - 1, out long v, out int j);
                            if (j >= 0) Offer(v - PhraseCost - OutOfRangePenalty, j);
                        }
                        if (lo <= last)
                        {
                            Query(treeValue, treeIndex, size, lo, last, out long v, out int j);
                            if (j >= 0) Offer(v - PhraseCost, j);
                        }
                        // Ends a whole number of bars on: the bar points, exactly.
                        for (long length = bar; length <= maxLength; length += bar)
                        {
                            int points = LengthPoints(length, bar);
                            int a = LowerBound(anchor, i + 1, last + 1, anchor[i] + length);
                            int b = UpperBound(anchor, i + 1, last + 1, anchor[i] + length) - 1;
                            if (a > b) continue;
                            Query(treeValue, treeIndex, size, a, b, out long v, out int j);
                            if (j >= 0) Offer(v + points - PhraseCost - Penalty(length, j), j);
                        }
                    }
                }
                best[i] = bestScore;
                next[i] = bestNext;
                // This onset is now a candidate end for the onsets before it.
                int leaf = size + i;
                treeValue[leaf] = boundary[i] + best[i];
                treeIndex[leaf] = i;
                for (leaf >>= 1; leaf >= 1; leaf >>= 1)
                {
                    int l = 2 * leaf, r = l + 1;
                    bool right = treeValue[r] > treeValue[l] || (treeValue[r] == treeValue[l] && treeIndex[r] > treeIndex[l]);
                    treeValue[leaf] = right ? treeValue[r] : treeValue[l];
                    treeIndex[leaf] = right ? treeIndex[r] : treeIndex[l];
                }
            }
            return next;
        }

        /// <summary>The same grouping by weighing every pair of onsets: the reference <see cref="Group"/> must match.</summary>
        internal static int[] GroupPairwise(long[] anchor, int[] boundary, long bar, long minLength, long maxLength)
        {
            int m = boundary.Length;
            var best = new long[m + 1];
            var next = new int[m + 1];
            for (int i = m - 1; i >= 0; i--)
            {
                long bestScore = long.MinValue;
                int bestNext = i + 1;
                for (int j = i + 1; j <= m; j++)
                {
                    long length = anchor[j] - anchor[i];
                    if (length > maxLength && j > i + 1) break;
                    long score = (j < m ? boundary[j] : 0) + LengthPoints(length, bar) - PhraseCost;
                    // A short last remainder joins the phrase before it, unless the stretch is all one phrase.
                    if (length < minLength && (j < m || i > 0)) score -= OutOfRangePenalty;
                    if (length > maxLength) score -= OutOfRangePenalty;
                    score += best[j];
                    if (score >= bestScore) { bestScore = score; bestNext = j; }
                }
                best[i] = bestScore;
                next[i] = bestNext;
            }
            return next;
        }

        // The largest value in [from, to], the later index on a tie.
        private static void Query(long[] value, int[] index, int size, int from, int to, out long bestValue, out int bestIndex)
        {
            bestValue = long.MinValue;
            bestIndex = -1;
            for (int l = from + size, r = to + size + 1; l < r; l >>= 1, r >>= 1)
            {
                if ((l & 1) == 1) { Take(value[l], index[l], ref bestValue, ref bestIndex); l++; }
                if ((r & 1) == 1) { r--; Take(value[r], index[r], ref bestValue, ref bestIndex); }
            }
        }

        private static void Take(long v, int j, ref long bestValue, ref int bestIndex)
        {
            if (j < 0) return;
            if (v > bestValue || (v == bestValue && j > bestIndex)) { bestValue = v; bestIndex = j; }
        }

        // First index in [from, to) whose value is at least key (to if none).
        private static int LowerBound(long[] values, int from, int to, long key)
        {
            while (from < to)
            {
                int mid = (int)(((long)from + to) >> 1);
                if (values[mid] < key) from = mid + 1; else to = mid;
            }
            return from;
        }

        // First index in [from, to) whose value is above key (to if none).
        private static int UpperBound(long[] values, int from, int to, long key)
        {
            while (from < to)
            {
                int mid = (int)(((long)from + to) >> 1);
                if (values[mid] <= key) from = mid + 1; else to = mid;
            }
            return from;
        }

        private static int LengthPoints(long length, long bar)
        {
            if (length <= 0 || length % bar != 0) return 0;
            long bars = length / bar;
            if (bars == 4) return FourBarPoints;
            if (bars == 2 || bars == 8) return TwoOrEightBarPoints;
            return WholeBarPoints;
        }

        // The written phrase spans, merged and in order.
        private static List<long[]> Covered(PhraseMark[] phrases)
        {
            var spans = new List<long[]>();
            foreach (PhraseMark p in phrases)
                if (p != null && p.End > p.Start) spans.Add(new[] { p.Start, p.End });
            spans.Sort(delegate (long[] a, long[] b) { return a[0].CompareTo(b[0]); });
            var merged = new List<long[]>();
            foreach (long[] s in spans)
            {
                if (merged.Count > 0 && s[0] <= merged[merged.Count - 1][1])
                {
                    if (s[1] > merged[merged.Count - 1][1]) merged[merged.Count - 1][1] = s[1];
                }
                else merged.Add(new[] { s[0], s[1] });
            }
            return merged;
        }

        private static bool IsCovered(List<long[]> spans, long tick)
        {
            int lo = 0, hi = spans.Count - 1;
            while (lo <= hi)
            {
                int mid = (lo + hi) >> 1;
                if (tick < spans[mid][0]) hi = mid - 1;
                else if (tick >= spans[mid][1]) lo = mid + 1;
                else return true;
            }
            return false;
        }

        private static long NextWrittenStart(List<long[]> spans, long tick)
        {
            int lo = 0, hi = spans.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) >> 1;
                if (spans[mid][0] > tick) hi = mid;
                else lo = mid + 1;
            }
            return lo < spans.Count ? spans[lo][0] : long.MaxValue;
        }
    }
}
