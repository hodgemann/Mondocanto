// Copyright 2026 🪿 MAXIMUM GOOSE LABORATORY
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;

namespace Mondocanto
{
    /// <summary>
    /// Checks a written score against what its players can physically do. The result is a list
    /// of notices: they describe the page, never block a performance, and do not depend on the
    /// performance plan or on which voices an intensity lets in. Expression 0 still plays an
    /// impossible passage exactly as written.
    /// </summary>
    public static class Technique
    {
        /// <summary>
        /// Adds one notice per physically impossible event of the page to
        /// <paramref name="notices"/>, in this order:
        /// <list type="bullet">
        /// <item><c>music.hand</c>: a piano hand that must strike more keys than it has fingers, a
        /// chord wider than one hand reaches, or a leap the hand cannot travel in the written time.</item>
        /// <item><c>music.bow</c>: a string desk asked to change bow faster than the bow can stroke
        /// and reverse. Slurred (legato) notes share a bow and need no reversal.</item>
        /// <item><c>music.horn</c>: a horn voice that sounds two notes at once (one player sounds
        /// one note), then a horn line that plays longer than one breath without a rest.</item>
        /// <item><c>music.range</c>: a note outside its instrument's house sounding range.</item>
        /// </list>
        /// Times are measured at the written tempo and tempo marks, without rubato. Returns false,
        /// and adds nothing, when the score itself is not valid; <see cref="Performer.Realize"/>
        /// names those problems.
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
            BowPlan bow = BowPlanner.Plan(score);
            for (int i = 0; i < bow.Notices.Length; i++) notices.Add(bow.Notices[i]);
            Instruments.Check(score, notices);
            return true;
        }

        /// <summary>"bar B, tick T" for a notice, bars counted from 1.</summary>
        internal static string At(Score score, long tick)
        {
            long barTicks = (long)score.Divisions * score.BeatsPerBar;
            long bar = barTicks > 0 ? tick / barTicks + 1 : 1;
            return "bar " + bar.ToString(CultureInfo.InvariantCulture) + ", tick " + tick.ToString(CultureInfo.InvariantCulture);
        }

        internal static string List(List<int> indices)
        {
            return string.Join(", ", indices.ConvertAll(i => i.ToString(CultureInfo.InvariantCulture)));
        }
    }

    /// <summary>A written time: whole microseconds plus a remainder in 1/denom of a microsecond.</summary>
    internal struct PageTime
    {
        /// <summary>How many ticks before this one had their share rounded down.</summary>
        public long Inexact;
        public long Micros;
        public long Remainder;
    }

    /// <summary>
    /// The page's clock: the written tempo and tempo marks, never rubato, so a time is the same
    /// for every plan. Each tick's share is exact at the written tempo; under a tempo mark it may
    /// be rounded down by less than 1/denom of a microsecond, and <see cref="PageTime.Inexact"/>
    /// counts those ticks so a comparison can give the player the benefit of the doubt.
    /// </summary>
    internal static class PageClock
    {
        public const long MicrosPerSecond = 1000000L;

        /// <summary>
        /// The written time of each tick in <paramref name="ticks"/> (ascending, distinct), with the
        /// exact remainder in 1/<paramref name="denom"/> of a microsecond. Returns null if the time
        /// overflows.
        /// </summary>
        public static PageTime[]? Times(Score score, List<long> ticks, out long denom)
        {
            denom = 1;
            var times = new PageTime[ticks.Count];
            if (ticks.Count == 0) return times;
            TempoMark[] tempos = score.TempoMarks ?? Array.Empty<TempoMark>();
            // The winning mark can change only where a mark starts or ends.
            var edges = new List<long>();
            foreach (TempoMark mark in tempos)
            {
                if (mark == null) continue;
                edges.Add(mark.Start);
                edges.Add(mark.End);
            }
            edges.Sort();
            int edge = 0;
            try
            {
                denom = checked((long)score.TempoBpm * score.Divisions * 1000L);
                long micros = 0, remainder = 0, inexact = 0;
                int next = 0;
                long tick = 0;
                while (next < ticks.Count)
                {
                    // Past a wrap of the counter the edges are behind it: look again from the first.
                    if (tick < 0) edge = 0;
                    if (tick == ticks[next]) times[next++] = new PageTime { Inexact = inexact, Micros = micros, Remainder = remainder };
                    if (next >= ticks.Count) break;
                    int winner = Performer.FindWinningTempo(tempos, tick);
                    int tempo = Performer.TempoPerMilleOf(tempos, winner, tick);
                    long numer;
                    bool lostShare = false;
                    if (tempo == 1000) numer = checked(MicrosPerSecond * 60L * 1000L);
                    else
                    {
                        BigInteger lost;
                        numer = (long)BigInteger.DivRem((BigInteger)MicrosPerSecond * 60L * 1000L * 1000L, tempo, out lost);
                        lostShare = !lost.IsZero;
                    }
                    // A span with one steady tempo and nothing requested inside it advances in one step.
                    // The per-tick loop adds the same share each tick and carries whole microseconds out of
                    // the remainder, so with everything non-negative the sum is the same. A tick whose
                    // remainder plus share could overflow keeps the per-tick step, which reports that overflow.
                    long count = 1;
                    // A mark starting before tick 0 is not one validation passes; its ramp formula can
                    // overflow on a later tick, so it keeps the per-tick step that reports it.
                    bool steady = winner < 0 || (tempos[winner].FromPerMille == tempos[winner].ToPerMille && tempos[winner].Start >= 0);
                    // Past a wrap of the tick counter (requests out of order) every step is per tick.
                    if (steady && tick >= 0 && ticks[next] > tick && tempo > 0 && denom > 0 && remainder >= 0 && numer <= long.MaxValue - (denom - 1))
                    {
                        while (edge < edges.Count && edges[edge] <= tick) edge++;
                        long until = ticks[next];
                        if (edge < edges.Count && edges[edge] < until) until = edges[edge];
                        count = until - tick;
                        if (count < 1) count = 1;
                    }
                    if (count == 1)
                    {
                        if (lostShare) inexact++;
                        remainder = checked(remainder + numer);
                        micros = checked(micros + remainder / denom);
                        remainder %= denom;
                    }
                    else
                    {
                        if (lostShare) inexact = checked(inexact + count);
                        BigInteger total = (BigInteger)remainder + (BigInteger)numer * count;
                        BigInteger whole = BigInteger.DivRem(total, denom, out BigInteger left);
                        BigInteger sum = micros + whole;
                        if (sum > long.MaxValue) throw new OverflowException();
                        micros = (long)sum;
                        remainder = (long)left;
                    }
                    tick += count;
                }
            }
            catch (OverflowException)
            {
                return null;
            }
            return times;
        }

        /// <summary>The computed span from one time to another, in 1/denom of a microsecond: never more than the exact span.</summary>
        public static BigInteger Lower(PageTime from, PageTime to, long denom)
        {
            return ((BigInteger)to.Micros - from.Micros) * denom + to.Remainder - from.Remainder;
        }

        /// <summary>
        /// The largest the exact span may be, in 1/denom of a microsecond: each rounded tick
        /// between the two times gives back its lost share.
        /// </summary>
        public static BigInteger Upper(PageTime from, PageTime to, long denom)
        {
            return Lower(from, to, denom) + (to.Inexact - from.Inexact);
        }
    }

    /// <summary>
    /// What the other instruments ask of their players: the horn is one player with one breath,
    /// and every instrument has a sounding range. Strings voices are sections, so a divisi chord
    /// is fine; the bell is free.
    /// </summary>
    internal static class Instruments
    {
        private struct Found
        {
            public long Tick;
            public int Order;
            public string Text;
        }

        public static void Check(Score score, IList<string> notices)
        {
            Voice[] voices = score.Voices ?? Array.Empty<Voice>();
            ScoreNote[] notes = score.Notes ?? Array.Empty<ScoreNote>();
            // Each horn voice's notes in written order: tick, then index.
            var horns = new List<List<int>>();
            var hornVoice = new List<int>();
            for (int v = 0; v < voices.Length; v++)
            {
                if (voices[v].Timbre != Timbre.Horn) continue;
                var mine = new List<int>();
                for (int i = 0; i < notes.Length; i++)
                    if (notes[i].Voice == v) mine.Add(i);
                mine.Sort(delegate (int a, int b)
                {
                    int cmp = notes[a].Start.CompareTo(notes[b].Start);
                    return cmp != 0 ? cmp : a.CompareTo(b);
                });
                if (mine.Count == 0) continue;
                horns.Add(mine);
                hornVoice.Add(v);
            }
            Emit(OnePlayer(score, voices, notes, horns, hornVoice), notices);
            Emit(Breath(score, voices, notes, horns, hornVoice), notices);
            Emit(Ranges(score, voices, notes), notices);
        }

        private static void Emit(List<Found> found, IList<string> notices)
        {
            // List.Sort is not stable: the order key breaks every tie.
            found.Sort(delegate (Found a, Found b)
            {
                int cmp = a.Tick.CompareTo(b.Tick);
                return cmp != 0 ? cmp : a.Order.CompareTo(b.Order);
            });
            foreach (Found f in found) notices.Add(f.Text);
        }

        /// <summary>The house sounding range of a timbre, in MIDI numbers. False for a timbre without one.</summary>
        internal static bool Range(Timbre timbre, out int lowest, out int highest)
        {
            switch (timbre)
            {
                case Timbre.Piano: lowest = HouseStyle.PianoLowestPitch; highest = HouseStyle.PianoHighestPitch; return true;
                case Timbre.Strings: lowest = HouseStyle.StringsLowestPitch; highest = HouseStyle.StringsHighestPitch; return true;
                case Timbre.Horn: lowest = HouseStyle.HornLowestPitch; highest = HouseStyle.HornHighestPitch; return true;
                default: lowest = 0; highest = 127; return false;
            }
        }

        private static string Name(Timbre timbre)
        {
            switch (timbre)
            {
                case Timbre.Piano: return "piano";
                case Timbre.Strings: return "strings";
                case Timbre.Horn: return "horn";
                default: return "bell";
            }
        }

        private static string Notes(List<int> indices)
        {
            return (indices.Count == 1 ? "note " : "notes ") + Technique.List(indices);
        }

        /// <summary>
        /// One horn player sounds one note. At each onset of a horn voice, the notes it starts and
        /// the notes of the voice still sounding there (by written ticks; a note that ends on the
        /// onset is done) must be one note. Two horn voices are two players.
        /// </summary>
        private static List<Found> OnePlayer(Score score, Voice[] voices, ScoreNote[] notes, List<List<int>> horns, List<int> hornVoice)
        {
            var found = new List<Found>();
            for (int h = 0; h < horns.Count; h++)
            {
                List<int> mine = horns[h];
                var held = new List<int>();
                int group = 0;
                while (group < mine.Count)
                {
                    long tick = notes[mine[group]].Start;
                    int end = group + 1;
                    while (end < mine.Count && notes[mine[end]].Start == tick) end++;
                    // Validation keeps Start + Duration inside the written length, so it cannot overflow.
                    held.RemoveAll(i => notes[i].Start + notes[i].Duration <= tick);
                    var struck = mine.GetRange(group, end - group);
                    if (held.Count + struck.Count >= 2)
                    {
                        var all = new List<int>(held);
                        all.AddRange(struck);
                        all.Sort();
                        held.Sort();
                        string who = "the horn '" + voices[hornVoice[h]].Id + "' ";
                        string what = held.Count == 0
                            ? who + "strikes " + struck.Count.ToString(CultureInfo.InvariantCulture) + " notes at once"
                            : who + "starts " + Notes(struck) + " while " + Notes(held) + (held.Count == 1 ? " still sounds" : " still sound");
                        found.Add(new Found
                        {
                            Tick = tick,
                            Order = hornVoice[h],
                            Text = "music.horn: " + Technique.At(score, tick) + ", " + Notes(all) + ": " + what + "; one player sounds one note",
                        });
                    }
                    held.AddRange(struck);
                    group = end;
                }
            }
            return found;
        }

        /// <summary>The tick a note stops sounding on the page: a staccato note sounds half its written length, as the performer plays it at every expression.</summary>
        private static long SoundingEnd(ScoreNote note)
        {
            long duration = note.Articulation == Articulation.Staccato ? Math.Max(1, note.Duration / 2) : note.Duration;
            return note.Start + duration;
        }

        /// <summary>
        /// One breath carries a horn line. A line runs from an attack to the furthest release
        /// before a written rest of at least <see cref="HouseStyle.HornCatchBreathMs"/>; a line
        /// that sounds longer than <see cref="HouseStyle.HornBreathMs"/> is reported. Rounding
        /// under a tempo mark goes the player's way: a rest that may be long enough is a breath,
        /// and a line is reported only when it is certainly too long.
        /// </summary>
        private static List<Found> Breath(Score score, Voice[] voices, ScoreNote[] notes, List<List<int>> horns, List<int> hornVoice)
        {
            var found = new List<Found>();
            if (horns.Count == 0) return found;
            var set = new SortedSet<long>();
            foreach (List<int> mine in horns)
                foreach (int i in mine)
                {
                    set.Add(notes[i].Start);
                    set.Add(SoundingEnd(notes[i]));
                }
            var ticks = new List<long>(set);
            long denom;
            PageTime[]? times = PageClock.Times(score, ticks, out denom);
            if (times == null)
            {
                found.Add(new Found
                {
                    Tick = -1,
                    Order = -1,
                    Text = "music.horn: the written time does not fit in 64-bit microseconds; horn breath is not checked",
                });
                return found;
            }
            BigInteger breath = (BigInteger)HouseStyle.HornBreathMs * 1000 * denom;
            BigInteger rest = (BigInteger)HouseStyle.HornCatchBreathMs * 1000 * denom;
            for (int h = 0; h < horns.Count; h++)
            {
                List<int> mine = horns[h];
                int first = mine[0];
                int last = mine[0];
                long release = SoundingEnd(notes[first]);
                for (int n = 1; n <= mine.Count; n++)
                {
                    if (n < mine.Count)
                    {
                        ScoreNote note = notes[mine[n]];
                        bool breathes = note.Start >= release
                            && PageClock.Upper(times[ticks.BinarySearch(release)], times[ticks.BinarySearch(note.Start)], denom) >= rest;
                        if (!breathes)
                        {
                            long end = SoundingEnd(note);
                            if (end > release) { release = end; last = mine[n]; }
                            continue;
                        }
                    }
                    long start = notes[first].Start;
                    BigInteger length = PageClock.Lower(times[ticks.BinarySearch(start)], times[ticks.BinarySearch(release)], denom);
                    if (length > breath)
                    {
                        // The line's first note and the note whose release ends it, in index order
                        // like every notice; the text says which is which.
                        var named = new List<int> { first };
                        if (last != first) named.Add(last);
                        named.Sort();
                        string span = first == last ? ""
                            : " from note " + first.ToString(CultureInfo.InvariantCulture) + " to the release of note " + last.ToString(CultureInfo.InvariantCulture);
                        found.Add(new Found
                        {
                            Tick = start,
                            Order = hornVoice[h],
                            Text = "music.horn: " + Technique.At(score, start) + ", " + Notes(named) + ": the horn '" + voices[hornVoice[h]].Id
                                + "' plays " + Seconds(length, denom) + span + " without a rest of " + HouseStyle.HornCatchBreathMs.ToString(CultureInfo.InvariantCulture)
                                + " ms; one breath lasts " + Seconds((BigInteger)HouseStyle.HornBreathMs * 1000 * denom, denom),
                        });
                    }
                    if (n < mine.Count)
                    {
                        first = mine[n];
                        last = mine[n];
                        release = SoundingEnd(notes[first]);
                    }
                }
            }
            return found;
        }

        /// <summary>A span in 1/denom of a microsecond as seconds, rounded up to the millisecond, so a line just past the limit never reads as the limit.</summary>
        private static string Seconds(BigInteger units, long denom)
        {
            BigInteger perMs = (BigInteger)denom * 1000;
            BigInteger ms = (units + perMs - 1) / perMs;
            BigInteger whole = ms / 1000;
            int frac = (int)(ms % 1000);
            return whole.ToString(CultureInfo.InvariantCulture) + "." + frac.ToString("000", CultureInfo.InvariantCulture) + " s";
        }

        /// <summary>One notice per note outside its instrument's house sounding range. Every voice counts, at every level.</summary>
        private static List<Found> Ranges(Score score, Voice[] voices, ScoreNote[] notes)
        {
            var found = new List<Found>();
            for (int i = 0; i < notes.Length; i++)
            {
                ScoreNote note = notes[i];
                Voice voice = voices[note.Voice];
                int lowest, highest;
                if (!Range(voice.Timbre, out lowest, out highest)) continue;
                if (note.Pitch >= lowest && note.Pitch <= highest) continue;
                string name = Name(voice.Timbre);
                found.Add(new Found
                {
                    Tick = note.Start,
                    Order = i,
                    Text = "music.range: " + Technique.At(score, note.Start) + ", note " + i.ToString(CultureInfo.InvariantCulture)
                        + ": the " + name + " '" + voice.Id + "' sounds " + Pitch.Name(note.Pitch) + " (MIDI "
                        + note.Pitch.ToString(CultureInfo.InvariantCulture) + "), outside the " + name + "'s house sounding range "
                        + Pitch.Name(lowest) + " to " + Pitch.Name(highest) + " (MIDI " + lowest.ToString(CultureInfo.InvariantCulture)
                        + " to " + highest.ToString(CultureInfo.InvariantCulture) + ")",
                });
            }
            return found;
        }
    }
}
