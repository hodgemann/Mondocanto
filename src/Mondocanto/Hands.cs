// Copyright 2026 🪿 MAXIMUM GOOSE LABORATORY
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;

namespace Mondocanto
{
    /// <summary>
    /// Checks a written score against what a player can physically do. The result is a list of
    /// notices: they describe the page, never block a performance, and do not depend on the
    /// performance plan. Expression 0 still plays an impossible passage exactly as written; the
    /// Hands gesture performs it the way a pianist would.
    /// </summary>
    public static class Technique
    {
        /// <summary>
        /// Adds one notice per physically impossible event of the page to
        /// <paramref name="notices"/>: a piano hand that must strike more keys than it has
        /// fingers, a chord wider than one hand reaches, or a leap the hand cannot travel in the
        /// written time (measured at the written tempo, without rubato). Returns false, and adds
        /// nothing, when the score itself is not valid; <see cref="Performer.Realize"/> names
        /// those problems.
        /// </summary>
        public static bool Check(Score? score, IList<string> notices)
        {
            if (notices == null) throw new ArgumentNullException(nameof(notices));
            var issues = new List<string>();
            long nominal;
            var page = new PerformancePlan(0, 0, 0, HouseStyle.DefaultSampleRate);
            if (!Performer.Validate(score, page, issues, out nominal) || score == null) return false;
            HandPlan plan = HandPlanner.Plan(score);
            for (int i = 0; i < plan.Notices.Length; i++) notices.Add(plan.Notices[i]);
            return true;
        }
    }

    /// <summary>Which hand plays each note of a score, and what the page asks that no hand can do.</summary>
    internal sealed class HandPlan
    {
        /// <summary>Per written note index: -1 for a note that is not piano, 0 left hand, 1 right hand.</summary>
        public int[] Hand = Array.Empty<int>();
        public string[] Notices = Array.Empty<string>();
    }

    /// <summary>
    /// One pianist with two hands plays every piano voice of a score. The plan reads the whole
    /// page, every voice at every level, so an intensity change never reassigns a hand.
    /// </summary>
    internal static class HandPlanner
    {
        private const int Left = 0;
        private const int Right = 1;
        private const long MicrosPerSecond = 1000000L;

        private struct State
        {
            public bool Has;
            public int Low;
            public int High;
            public PageTime Time;
        }

        /// <summary>A written time: whole microseconds plus a remainder in 1/Denom of a microsecond.</summary>
        private struct PageTime
        {
            /// <summary>How many ticks before this one had their share rounded down.</summary>
            public long Inexact;
            public long Micros;
            public long Remainder;
        }

        /// <summary>
        /// How much later than the written gap a move of <paramref name="need"/> microseconds
        /// lands, in whole microseconds; 0 when it fits. A tick whose share of a tempo mark was
        /// rounded down lost less than 1/<paramref name="denom"/> of a microsecond, so the gap
        /// gets that back for each such tick: a leap that takes exactly the written time fits.
        /// Ticks at the written tempo are exact and get nothing back.
        /// </summary>
        private static long Lateness(long need, PageTime from, PageTime to, long denom)
        {
            if (need <= 0) return 0;
            BigInteger gap = ((BigInteger)to.Micros - from.Micros) * denom + to.Remainder - from.Remainder
                + (to.Inexact - from.Inexact);
            if ((BigInteger)need * denom <= gap) return 0;
            long whole = to.Micros - from.Micros;
            return need > whole ? need - whole : 1;
        }

        /// <summary>Travel past reach, in semitones, for a hand moving from one key span to another.</summary>
        internal static int Distance(int fromLow, int fromHigh, int toLow, int toHigh)
        {
            int low = fromLow < toLow ? fromLow : toLow;
            int high = fromHigh > toHigh ? fromHigh : toHigh;
            int d = high - low - HouseStyle.HandReachSemitones;
            return d > 0 ? d : 0;
        }

        /// <summary>The time a hand needs to travel <paramref name="distance"/> semitones past its reach, in units per second.</summary>
        internal static long Travel(int distance, long unitsPerSecond)
        {
            if (distance <= 0) return 0;
            // Distance is at most 127 semitones and units per second fits an int or a million,
            // so the product fits a long; widen anyway to keep the division exact.
            return (long)((BigInteger)distance * HouseStyle.LeapMsPerOctave * unitsPerSecond / 12 / 1000);
        }

        /// <summary>Plans the hands for a score that has passed validation.</summary>
        public static HandPlan Plan(Score score)
        {
            Voice[] voices = score.Voices ?? Array.Empty<Voice>();
            ScoreNote[] notes = score.Notes ?? Array.Empty<ScoreNote>();
            var hand = new int[notes.Length];
            var piano = new List<int>();
            for (int i = 0; i < notes.Length; i++)
            {
                hand[i] = -1;
                if (voices[notes[i].Voice].Timbre == Timbre.Piano) piano.Add(i);
            }
            piano.Sort(delegate (int a, int b)
            {
                int cmp = notes[a].Start.CompareTo(notes[b].Start);
                if (cmp != 0) return cmp;
                cmp = notes[a].Pitch.CompareTo(notes[b].Pitch);
                if (cmp != 0) return cmp;
                return a.CompareTo(b);
            });
            var found = new List<string>();
            long denom;
            PageTime[]? times = PageTimes(score, notes, piano, found, out denom);
            var state = new State[2];
            int onset = 0;
            int group = 0;
            while (group < piano.Count)
            {
                int end = group + 1;
                while (end < piano.Count && notes[piano[end]].Start == notes[piano[group]].Start) end++;
                PageTime time = times == null ? default(PageTime) : times[onset];
                PlanOnset(score, voices, notes, piano, group, end, time, times != null, denom, state, hand, found);
                onset++;
                group = end;
            }
            return new HandPlan { Hand = hand, Notices = found.ToArray() };
        }

        private static void PlanOnset(Score score, Voice[] voices, ScoreNote[] notes, List<int> piano, int group, int end,
            PageTime time, bool timed, long denom, State[] state, int[] hand, List<string> found)
        {
            var fixedKeys = new[] { new bool[128], new bool[128] };
            for (int i = group; i < end; i++)
            {
                PianoHand written = voices[notes[piano[i]].Voice].Hand;
                if (written == PianoHand.Left) fixedKeys[Left][notes[piano[i]].Pitch] = true;
                else if (written == PianoHand.Right) fixedKeys[Right][notes[piano[i]].Pitch] = true;
            }
            // A key written in both hands is one key: the hand with fewer keys strikes it, the
            // left hand on a tie.
            var counted = new int[2];
            for (int h = 0; h < 2; h++)
                for (int p = 0; p < 128; p++)
                    if (fixedKeys[h][p]) counted[h]++;
            for (int p = 0; p < 128; p++)
            {
                if (!fixedKeys[Left][p] || !fixedKeys[Right][p]) continue;
                int drop = counted[Left] <= counted[Right] ? Right : Left;
                fixedKeys[drop][p] = false;
                counted[drop]--;
            }
            // Distinct keys of Auto notes that no fixed hand already strikes, low to high.
            var auto = new List<int>();
            for (int i = group; i < end; i++)
            {
                int pitch = notes[piano[i]].Pitch;
                if (voices[notes[piano[i]].Voice].Hand != PianoHand.Auto) continue;
                if (fixedKeys[Left][pitch] || fixedKeys[Right][pitch]) continue;
                if (auto.Count > 0 && auto[auto.Count - 1] == pitch) continue;
                auto.Add(pitch);
            }
            var fixedCount = new int[2];
            var fixedLow = new[] { int.MaxValue, int.MaxValue };
            var fixedHigh = new[] { int.MinValue, int.MinValue };
            for (int h = 0; h < 2; h++)
                for (int p = 0; p < 128; p++)
                {
                    if (!fixedKeys[h][p]) continue;
                    fixedCount[h]++;
                    if (p < fixedLow[h]) fixedLow[h] = p;
                    if (p > fixedHigh[h]) fixedHigh[h] = p;
                }

            // Split the Auto keys by pitch: the left hand takes the k lowest. The best split
            // keeps each hand to its fingers, then within its reach, then on time, then travels
            // least, then keeps each key in its register, then splits at the widest gap.
            int m = auto.Count;
            int best = -1;
            long[] bestCost = Array.Empty<long>();
            for (int k = 0; k <= m; k++)
            {
                long fingers = 0, reach = 0, late = 0, travel = 0, register = 0;
                for (int h = 0; h < 2; h++)
                {
                    int count = fixedCount[h] + (h == Left ? k : m - k);
                    if (count == 0) continue;
                    int low = fixedLow[h], high = fixedHigh[h];
                    if (h == Left && k > 0) { low = Math.Min(low, auto[0]); high = Math.Max(high, auto[k - 1]); }
                    if (h == Right && k < m) { low = Math.Min(low, auto[k]); high = Math.Max(high, auto[m - 1]); }
                    if (count > HouseStyle.HandFingers) fingers += count - HouseStyle.HandFingers;
                    if (high - low > HouseStyle.HandReachSemitones) reach += high - low - HouseStyle.HandReachSemitones;
                    if (state[h].Has)
                    {
                        int d = Distance(state[h].Low, state[h].High, low, high);
                        travel += d;
                        if (timed) late += Lateness(Travel(d, MicrosPerSecond), state[h].Time, time, denom);
                    }
                }
                for (int a = 0; a < m; a++)
                    if (a < k ? auto[a] >= 60 : auto[a] < 60) register++;
                long split = k > 0 && k < m ? auto[k] - auto[k - 1] : 0;
                long[] cost = { fingers, reach, late, travel, register, -split };
                if (best < 0 || Less(cost, bestCost)) { best = k; bestCost = cost; }
            }

            var members = new[] { new List<int>(), new List<int>() };
            for (int i = group; i < end; i++)
            {
                int index = piano[i];
                int pitch = notes[index].Pitch;
                PianoHand written = voices[notes[index].Voice].Hand;
                int h;
                // A fixed voice keeps its hand unless the other hand strikes its shared key.
                if (written == PianoHand.Left) h = fixedKeys[Left][pitch] ? Left : Right;
                else if (written == PianoHand.Right) h = fixedKeys[Right][pitch] ? Right : Left;
                else if (fixedKeys[Left][pitch]) h = Left;
                else if (fixedKeys[Right][pitch]) h = Right;
                else h = auto.IndexOf(pitch) < best ? Left : Right;
                hand[index] = h;
                members[h].Add(index);
            }

            long tick = notes[piano[group]].Start;
            for (int h = 0; h < 2; h++)
            {
                if (members[h].Count == 0) continue;
                int keys = 0, low = int.MaxValue, high = int.MinValue, last = -1;
                foreach (int index in members[h])
                {
                    int pitch = notes[index].Pitch;
                    if (pitch != last) keys++;
                    last = pitch;
                    if (pitch < low) low = pitch;
                    if (pitch > high) high = pitch;
                }
                string where = Where(score, tick, h, members[h]);
                if (keys > HouseStyle.HandFingers)
                    found.Add(where + "must strike " + keys + " keys at once; a hand has " + HouseStyle.HandFingers + " fingers");
                if (high - low > HouseStyle.HandReachSemitones)
                    found.Add(where + "spans " + (high - low) + " semitones; one hand reaches " + HouseStyle.HandReachSemitones);
                if (state[h].Has && timed)
                {
                    int d = Distance(state[h].Low, state[h].High, low, high);
                    long need = Travel(d, MicrosPerSecond);
                    if (Lateness(need, state[h].Time, time, denom) > 0)
                        found.Add(where + "leaps " + d + " semitones past its reach in " + Ms(time.Micros - state[h].Time.Micros)
                            + "; the move takes " + Ms(need));
                }
                state[h] = new State { Has = true, Low = low, High = high, Time = time };
            }
        }

        private static bool Less(long[] a, long[] b)
        {
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] < b[i]) return true;
                if (a[i] > b[i]) return false;
            }
            return false;
        }

        private static string Where(Score score, long tick, int h, List<int> members)
        {
            long barTicks = (long)score.Divisions * score.BeatsPerBar;
            long bar = barTicks > 0 ? tick / barTicks + 1 : 1;
            string list = string.Join(", ", members.ConvertAll(i => i.ToString(CultureInfo.InvariantCulture)));
            return "music.hand: bar " + bar.ToString(CultureInfo.InvariantCulture) + ", tick " + tick.ToString(CultureInfo.InvariantCulture)
                + ", notes " + list + ": the " + (h == Left ? "left" : "right") + " hand ";
        }

        private static string Ms(long micros)
        {
            long whole = micros / 1000;
            long tenth = micros % 1000 / 100;
            return whole.ToString(CultureInfo.InvariantCulture) + "." + tenth.ToString(CultureInfo.InvariantCulture) + " ms";
        }

        /// <summary>
        /// The written time of each piano onset in microseconds, with the exact remainder in
        /// 1/<paramref name="denom"/> of a microsecond: the written tempo and tempo marks, never
        /// rubato, so the result is the page and the same for every plan. Only the onset times
        /// are kept. Returns null, with a notice, if the time overflows.
        /// </summary>
        private static PageTime[]? PageTimes(Score score, ScoreNote[] notes, List<int> piano, List<string> found, out long denom)
        {
            denom = 1;
            var onsets = new List<long>();
            for (int i = 0; i < piano.Count; i++)
            {
                long tick = notes[piano[i]].Start;
                if (onsets.Count == 0 || onsets[onsets.Count - 1] != tick) onsets.Add(tick);
            }
            var times = new PageTime[onsets.Count];
            if (onsets.Count == 0) return times;
            TempoMark[] tempos = score.TempoMarks ?? Array.Empty<TempoMark>();
            try
            {
                denom = checked((long)score.TempoBpm * score.Divisions * 1000L);
                long micros = 0, remainder = 0, inexact = 0;
                int next = 0;
                for (long tick = 0; next < onsets.Count; tick++)
                {
                    if (tick == onsets[next]) times[next++] = new PageTime { Inexact = inexact, Micros = micros, Remainder = remainder };
                    if (next >= onsets.Count) break;
                    int tempo = Performer.TempoPerMilleAt(tempos, tick);
                    long numer;
                    if (tempo == 1000) numer = checked(MicrosPerSecond * 60L * 1000L);
                    else
                    {
                        BigInteger lost;
                        numer = (long)BigInteger.DivRem((BigInteger)MicrosPerSecond * 60L * 1000L * 1000L, tempo, out lost);
                        if (!lost.IsZero) inexact++;
                    }
                    remainder = checked(remainder + numer);
                    micros = checked(micros + remainder / denom);
                    remainder %= denom;
                }
            }
            catch (OverflowException)
            {
                found.Add("music.hand: the written time does not fit in 64-bit microseconds; leaps are not checked");
                return null;
            }
            return times;
        }
    }

    /// <summary>
    /// The Hands gesture: the house pianist's hands in sample time. A hand rolls a chord it
    /// cannot reach, arrives late after a leap it cannot travel in time, and leaves its keys
    /// early to make the leap. Lateness carries: the next attack waits for the hand. Every move
    /// is scaled by the expression amount before the walk goes on, so a hand's attacks stay in
    /// order at every expression.
    /// </summary>
    internal static class HandPerformer
    {
        internal struct Leap
        {
            public int Hand;
            public int From;
            public int To;
            /// <summary>The physical travel time, in samples, before scaling.</summary>
            public long Travel;
        }

        private static long Scale(long value, long amount)
        {
            BigInteger wide = (BigInteger)value * amount / 1000;
            if (wide > long.MaxValue) throw new OverflowException();
            return (long)wide;
        }

        /// <summary>
        /// Moves the attacks of piano notes for the hands. <paramref name="realized"/> is in
        /// written order (tick, pitch, voice, index). Returns the leap each note's hand leaves
        /// it for (-1 for none), for <see cref="Release"/> after the agogic tails. Returns false
        /// when the timing overflows.
        /// </summary>
        public static bool Shift(RealizedNote[] realized, bool[] pedaled, HandPlan plan, int sampleRate, long amount,
            out int[] leapOf, out List<Leap> leaps)
        {
            leapOf = new int[realized.Length];
            for (int i = 0; i < leapOf.Length; i++) leapOf[i] = -1;
            leaps = new List<Leap>();
            var start = new long[realized.Length];
            for (int i = 0; i < realized.Length; i++) start[i] = realized[i].StartSample;
            var has = new bool[2];
            var low = new int[2];
            var high = new int[2];
            var lastAttack = new long[2];
            var open = new[] { new List<int>(), new List<int>() };
            var members = new List<int>();
            try
            {
                long reachRoll = Scale((long)((BigInteger)HouseStyle.ReachRollMs * sampleRate / 1000), amount);
                int group = 0;
                while (group < realized.Length)
                {
                    int end = group + 1;
                    while (end < realized.Length && realized[end].Tick == realized[group].Tick) end++;
                    for (int h = 0; h < 2; h++)
                    {
                        members.Clear();
                        for (int i = group; i < end; i++)
                            if (realized[i].Timbre == Timbre.Piano && plan.Hand[realized[i].Index] == h) members.Add(i);
                        if (members.Count == 0) continue;
                        int keys = 0, last = -1;
                        int lo = int.MaxValue, hi = int.MinValue;
                        foreach (int i in members)
                        {
                            if (realized[i].Pitch != last) keys++;
                            last = realized[i].Pitch;
                            if (last < lo) lo = last;
                            if (last > hi) hi = last;
                        }
                        // A chord the hand cannot hold rolls across its keys in the order they
                        // already sound: upward, unless the melody lead put the melody first. A
                        // wider house roll stays; the hand never moves a key earlier.
                        if (keys >= 2 && (keys > HouseStyle.HandFingers || hi - lo > HouseStyle.HandReachSemitones))
                        {
                            var order = new List<int>(members);
                            order.Sort(delegate (int a, int b)
                            {
                                int cmp = start[a].CompareTo(start[b]);
                                if (cmp != 0) return cmp;
                                cmp = realized[a].Pitch.CompareTo(realized[b].Pitch);
                                return cmp != 0 ? cmp : a.CompareTo(b);
                            });
                            // Notes sounding together on one key share a step; the steps rise in
                            // sounding order, so the roll never reorders what already sounds.
                            long first = start[order[0]];
                            var step = new int[order.Count];
                            for (int o = 1; o < order.Count; o++)
                            {
                                bool together = start[order[o]] == start[order[o - 1]] && realized[order[o]].Pitch == realized[order[o - 1]].Pitch;
                                step[o] = together ? step[o - 1] : step[o - 1] + 1;
                            }
                            int steps = step[order.Count - 1];
                            for (int o = 0; o < order.Count && steps > 0; o++)
                            {
                                long target = checked(first + (long)((BigInteger)reachRoll * step[o] / steps));
                                if (target > start[order[o]]) start[order[o]] = target;
                            }
                        }
                        if (has[h])
                        {
                            // The hand strikes after its previous keys, and after the leap.
                            long travel = HandPlanner.Travel(HandPlanner.Distance(low[h], high[h], lo, hi), sampleRate);
                            long earliest = checked(lastAttack[h] + 1 + Scale(travel, amount));
                            long first = long.MaxValue;
                            foreach (int i in members) if (start[i] < first) first = start[i];
                            if (first < earliest)
                            {
                                long late = earliest - first;
                                foreach (int i in members) start[i] = checked(start[i] + late);
                            }
                            if (travel > 0)
                            {
                                leaps.Add(new Leap { Hand = h, From = group, To = end, Travel = travel });
                                foreach (int p in open[h]) leapOf[p] = leaps.Count - 1;
                                open[h].Clear();
                            }
                        }
                        has[h] = true;
                        low[h] = lo;
                        high[h] = hi;
                        long latest = long.MinValue;
                        foreach (int i in members)
                        {
                            if (start[i] > latest) latest = start[i];
                            open[h].Add(i);
                        }
                        lastAttack[h] = latest;
                    }
                    group = end;
                }

                for (int i = 0; i < realized.Length; i++)
                {
                    long delta = start[i] - realized[i].StartSample;
                    if (delta == 0) continue;
                    RealizedNote note = realized[i];
                    // A pedaled key struck before the lift rings to the pedal, whose lift does
                    // not wait for the hand. Any other key keeps the length it had.
                    bool held = pedaled[i] && start[i] < note.EndSample;
                    note.StartSample = start[i];
                    if (!held)
                    {
                        note.EndSample = checked(note.EndSample + delta);
                        note.DecayEndSample = checked(note.DecayEndSample + delta);
                        // Struck after the lift, the key is the finger's again: it leaves early too.
                        pedaled[i] = false;
                    }
                    if (note.EndSample <= note.StartSample) note.EndSample = checked(note.StartSample + 1);
                    if (note.DecayEndSample < note.EndSample) note.DecayEndSample = note.EndSample;
                    realized[i] = note;
                }
            }
            catch (OverflowException)
            {
                return false;
            }
            return true;
        }

        /// <summary>
        /// The hand leaves its keys before a leap. From expression 100 up a note that is not
        /// pedaled ends the scaled travel time before the hand's next attack; below 100 the cut
        /// blends in from nothing at 0, so it grows with expression and never jumps. The pedal holds a pedaled note; the written
        /// release still decides pedal coverage, so an early release never becomes pedaled.
        /// A note keeps at least one sample.
        /// </summary>
        public static void Release(RealizedNote[] realized, bool[] pedaled, HandPlan plan, int[] leapOf, List<Leap> leaps, long amount)
        {
            for (int p = 0; p < realized.Length; p++)
            {
                if (leapOf[p] < 0 || pedaled[p]) continue;
                Leap leap = leaps[leapOf[p]];
                long arrival = long.MaxValue;
                for (int i = leap.From; i < leap.To; i++)
                    if (realized[i].Timbre == Timbre.Piano && plan.Hand[realized[i].Index] == leap.Hand
                        && realized[i].StartSample < arrival)
                        arrival = realized[i].StartSample;
                BigInteger travel = (BigInteger)leap.Travel * amount / 1000;
                BigInteger full = (BigInteger)realized[p].EndSample - ((BigInteger)arrival - travel);
                if (full <= 0) continue;
                BigInteger newEnd = amount >= 1000 ? realized[p].EndSample - full : realized[p].EndSample - full * amount / 1000;
                long floor = realized[p].StartSample + 1;
                long end = newEnd < floor ? floor : (long)newEnd;
                if (end >= realized[p].EndSample) continue;
                realized[p].EndSample = end;
                realized[p].DecayEndSample = end;
            }
        }
    }
}
