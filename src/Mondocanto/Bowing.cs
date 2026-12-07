// Copyright 2026 🪿 MAXIMUM GOOSE LABORATORY
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;

namespace Mondocanto
{
    /// <summary>Which desk (player) bows each note of a score, and what the page asks that no bow can do.</summary>
    internal sealed class BowPlan
    {
        /// <summary>Per written note index: -1 for a note that is not strings, else its desk's number.</summary>
        public int[] Desk = Array.Empty<int>();
        /// <summary>How many desks the page's strings voices need.</summary>
        public int Desks;
        public string[] Notices = Array.Empty<string>();
    }

    /// <summary>
    /// The house string section's bowing. A strings voice is a section: its notes are played by
    /// desks, and a desk sounds one note at a time, so a divisi chord is several desks. The plan
    /// reads the whole page, every voice at every level, so an intensity change never moves a note
    /// to another desk. A legato note contiguous with its desk's previous note is slurred into the
    /// same bow; any other note starts a new bow, and the bow must reverse between strokes.
    /// </summary>
    internal static class BowPlanner
    {
        private struct Found
        {
            public long Tick;
            public int Order;
            public string Text;
        }

        /// <summary>The tick a note stops sounding on the page: a staccato note sounds half its written length.</summary>
        internal static long SoundingEnd(ScoreNote note)
        {
            long duration = note.Articulation == Articulation.Staccato ? Math.Max(1, note.Duration / 2) : note.Duration;
            return note.Start + duration;
        }

        /// <summary>
        /// True when <paramref name="note"/> is slurred into its desk's previous note: it is legato
        /// and begins no later than that note's sounding end, so the bow never leaves the string.
        /// </summary>
        internal static bool Slurred(ScoreNote previous, ScoreNote note)
        {
            return note.Articulation == Articulation.Legato && note.Start <= SoundingEnd(previous);
        }

        /// <summary>Plans the desks for a score that has passed validation.</summary>
        public static BowPlan Plan(Score score)
        {
            Voice[] voices = score.Voices ?? Array.Empty<Voice>();
            ScoreNote[] notes = score.Notes ?? Array.Empty<ScoreNote>();
            var desk = new int[notes.Length];
            for (int i = 0; i < notes.Length; i++) desk[i] = -1;
            var found = new List<string>();
            int desks = 0;
            // Each strings voice's notes in written order: tick, then pitch, then index.
            var starts = new SortedSet<long>();
            for (int v = 0; v < voices.Length; v++)
            {
                if (voices[v] == null || voices[v].Timbre != Timbre.Strings) continue;
                var mine = new List<int>();
                for (int i = 0; i < notes.Length; i++)
                    if (notes[i].Voice == v) mine.Add(i);
                if (mine.Count == 0) continue;
                mine.Sort(delegate (int a, int b)
                {
                    int cmp = notes[a].Start.CompareTo(notes[b].Start);
                    if (cmp != 0) return cmp;
                    cmp = notes[a].Pitch.CompareTo(notes[b].Pitch);
                    return cmp != 0 ? cmp : a.CompareTo(b);
                });
                // Greedy interval partitioning: a desk takes the next note once its previous note
                // has finished sounding; the fewest desks that cover the voice's overlaps.
                var free = new List<long>();
                var mineDesk = new List<int>();
                foreach (int i in mine)
                {
                    starts.Add(notes[i].Start);
                    int d = -1;
                    for (int k = 0; k < free.Count; k++)
                        if (free[k] <= notes[i].Start) { d = k; break; }
                    if (d < 0) { d = free.Count; free.Add(0); mineDesk.Add(desks++); }
                    desk[i] = mineDesk[d];
                    free[d] = SoundingEnd(notes[i]);
                }
            }
            // The page clock times each attack at the written tempo and tempo marks, never rubato.
            var ticks = new List<long>(starts);
            long denom;
            PageTime[]? times = PageClock.Times(score, ticks, out denom);
            if (times == null)
            {
                found.Add("music.bow: the written time does not fit in 64-bit microseconds; bow changes are not checked");
                return new BowPlan { Desk = desk, Desks = desks, Notices = found.ToArray() };
            }
            BigInteger need = (BigInteger)HouseStyle.BowChangeMs * 1000 * denom;
            // Walk each desk's notes in written order and report a bow change the bow cannot make.
            var byDesk = new List<List<int>>();
            for (int d = 0; d < desks; d++) byDesk.Add(new List<int>());
            for (int i = 0; i < notes.Length; i++)
                if (desk[i] >= 0) byDesk[desk[i]].Add(i);
            var ordered = new List<Found>();
            foreach (List<int> line in byDesk)
            {
                line.Sort(delegate (int a, int b)
                {
                    int cmp = notes[a].Start.CompareTo(notes[b].Start);
                    return cmp != 0 ? cmp : a.CompareTo(b);
                });
                for (int n = 1; n < line.Count; n++)
                {
                    int prev = line[n - 1], cur = line[n];
                    if (Slurred(notes[prev], notes[cur])) continue;
                    PageTime from = times[ticks.BinarySearch(notes[prev].Start)];
                    PageTime to = times[ticks.BinarySearch(notes[cur].Start)];
                    // A gap that may be long enough fits: rounding under a tempo mark goes the player's way.
                    if (PageClock.Upper(from, to, denom) >= need) continue;
                    var named = new List<int> { prev, cur };
                    named.Sort();
                    string who = "the strings '" + voices[notes[cur].Voice].Id + "' ";
                    ordered.Add(new Found
                    {
                        Tick = notes[cur].Start,
                        Order = cur,
                        Text = "music.bow: " + Technique.At(score, notes[cur].Start) + ", " + Notes(named) + ": "
                            + who + "changes bow in " + Ms((long)(PageClock.Lower(from, to, denom) / denom)) + "; a bow change takes "
                            + Ms(HouseStyle.BowChangeMs * 1000L),
                    });
                }
            }
            // List.Sort is not stable: the order key breaks every tie.
            ordered.Sort(delegate (Found a, Found b)
            {
                int cmp = a.Tick.CompareTo(b.Tick);
                return cmp != 0 ? cmp : a.Order.CompareTo(b.Order);
            });
            foreach (Found f in ordered) found.Add(f.Text);
            return new BowPlan { Desk = desk, Desks = desks, Notices = found.ToArray() };
        }

        private static string Notes(List<int> indices)
        {
            return (indices.Count == 1 ? "note " : "notes ") + Technique.List(indices);
        }

        private static string Ms(long micros)
        {
            long whole = micros / 1000;
            long tenth = micros % 1000 / 100;
            return whole.ToString(CultureInfo.InvariantCulture) + "." + tenth.ToString(CultureInfo.InvariantCulture) + " ms";
        }
    }

    /// <summary>
    /// The Bowing gesture: the house section's bow in sample time. A bow change the page asks too
    /// fast arrives late — the bow needs <see cref="HouseStyle.BowChangeMs"/> to stroke and reverse —
    /// and the lateness carries, so a desk's attacks never change order. A passage the bow can
    /// manage is left exactly as written, so the gesture is identity on a possible page.
    /// </summary>
    internal static class BowPerformer
    {
        /// <summary>
        /// Each desk's last sounded attack, carried across successive bar-line joins. A join drops
        /// the notes that finished before the bar, so the next join cannot see them in the schedule;
        /// this remembers them so the first bow after a later bar still measures from the desk's real
        /// last attack, not from one the new reading never played. Only sounded attacks are kept.
        /// </summary>
        internal sealed class Seed
        {
            public long[] Attack = Array.Empty<long>();
            public long[] End = Array.Empty<long>();
            public int[] Note = Array.Empty<int>();

            /// <summary>Resizes to the page's desks, clearing the seed when the desk count changes.</summary>
            public void Ensure(int desks)
            {
                if (Attack.Length == desks) return;
                Attack = new long[desks];
                End = new long[desks];
                Note = new int[desks];
                for (int d = 0; d < desks; d++) { Attack[d] = -1; Note[d] = -1; }
            }
        }

        /// <summary>
        /// Moves the attacks of strings notes for the bow. <paramref name="realized"/> is in written
        /// order (tick, pitch, voice, index); <paramref name="notes"/> is the written page. Returns
        /// false when the timing overflows.
        /// </summary>
        public static bool Shift(RealizedNote[] realized, ScoreNote[] notes, BowPlan plan, int sampleRate, long amount)
        {
            var lastAttack = new long[plan.Desks];
            var lastDelay = new long[plan.Desks];
            var lastEnd = new long[plan.Desks];
            var lastNote = new int[plan.Desks];
            for (int d = 0; d < plan.Desks; d++) lastNote[d] = -1;
            try
            {
                // Scale before rounding, so a low sample rate keeps the expression's share of the
                // interval instead of truncating the unscaled milliseconds to nothing.
                long need = (long)((BigInteger)HouseStyle.BowChangeMs * sampleRate * amount / 1000 / 1000);
                for (int i = 0; i < realized.Length; i++)
                {
                    RealizedNote note = realized[i];
                    if (note.Timbre != Timbre.Strings) continue;
                    int desk = plan.Desk[note.Index];
                    if (desk < 0) continue;
                    int prev = lastNote[desk];
                    long delay;
                    if (prev < 0)
                    {
                        delay = 0;
                    }
                    else if (BowPlanner.Slurred(notes[prev], notes[note.Index]))
                    {
                        // A slur carries its predecessor's delay: the bow never left the string, so
                        // the whole stroke moves together and the desk's attacks stay in order.
                        delay = lastDelay[desk];
                    }
                    else
                    {
                        // A new bow waits for the reversal and for the previous note to stop
                        // sounding, so one desk never sounds two separate bows at once. A gap the
                        // bow can manage clears the delay: the desk catches up.
                        long earliest = checked(Math.Max(lastAttack[desk] + Math.Max(1L, need), lastEnd[desk]));
                        delay = note.StartSample < earliest ? checked(earliest - note.StartSample) : 0;
                    }
                    if (delay != 0)
                    {
                        note.StartSample = checked(note.StartSample + delay);
                        note.EndSample = checked(note.EndSample + delay);
                        note.DecayEndSample = checked(note.DecayEndSample + delay);
                        if (note.EndSample <= note.StartSample) note.EndSample = checked(note.StartSample + 1);
                        if (note.DecayEndSample < note.EndSample) note.DecayEndSample = note.EndSample;
                        realized[i] = note;
                    }
                    // The written index, not the realized one: Slurred reads the written page.
                    lastNote[desk] = note.Index;
                    lastAttack[desk] = realized[i].StartSample;
                    lastDelay[desk] = delay;
                    lastEnd[desk] = realized[i].EndSample;
                }
            }
            catch (OverflowException)
            {
                return false;
            }
            return true;
        }

        /// <summary>
        /// Re-enforces the bow interval across a bar-line join. The join clamps a pending note the
        /// new reading wanted before the bar to the bar line, which can leave the next separate bow
        /// of its desk closer than the new reading's interval (or overlapping). This walks each
        /// desk's kept notes in written order and pushes the ones from the bar on back out to the
        /// interval, carrying the lateness as <see cref="Shift"/> does. Each desk is seeded with its
        /// last sounded attack — even a note the join dropped because it finished before the bar —
        /// and a slur carries its predecessor's clamp displacement so the stroke keeps the fresh
        /// reading's spacing and order. A join the bow already manages is left untouched.
        /// <paramref name="carry"/> remembers the seed across successive joins of one piece.
        /// </summary>
        public static bool Rejoin(List<ScheduledNote> kept, ScheduledNote[] before, Realization made, long shift,
            ScoreNote[] notes, BowPlan plan, int sampleRate, long amount, long barAt, Seed? carry = null)
        {
            long need = (long)((BigInteger)HouseStyle.BowChangeMs * sampleRate * amount / 1000 / 1000);
            // The fresh reading's attack per written index: a clamped note's displacement from it is
            // the stroke's delay, which a slur carries.
            var fresh = new Dictionary<int, long>();
            var freshEnd = new Dictionary<int, long>();
            // The bow's sounding span (its end before the agogic tail, less its attack): a clamp or a
            // push moves attack and end together, so the span survives and the bow end follows the attack.
            var bowSpan = new Dictionary<int, long>();
            for (int n = 0; n < made.Notes.Length; n++)
            {
                RealizedNote note = made.Notes[n];
                if (fresh.ContainsKey(note.Index)) continue;
                fresh[note.Index] = note.StartSample + shift;
                freshEnd[note.Index] = note.EndSample + shift;
                bowSpan[note.Index] = note.BowEndSample - note.StartSample;
            }
            var byDesk = new List<List<int>>();
            for (int d = 0; d < plan.Desks; d++) byDesk.Add(new List<int>());
            for (int k = 0; k < kept.Count; k++)
            {
                if (kept[k].Timbre != Timbre.Strings) continue;
                int desk = plan.Desk[kept[k].Index];
                if (desk >= 0 && desk < plan.Desks) byDesk[desk].Add(k);
            }
            // Seed each desk with its last sounded attack, including notes the join dropped because
            // they finished before the bar: the first bow after the bar still measures from it.
            var seedAttack = new long[plan.Desks];
            var seedEnd = new long[plan.Desks];
            var seedNote = new int[plan.Desks];
            for (int d = 0; d < plan.Desks; d++) { seedAttack[d] = -1; seedNote[d] = -1; }
            for (int i = 0; i < before.Length; i++)
            {
                ScheduledNote note = before[i];
                if (note.Timbre != Timbre.Strings || note.StartSample >= barAt) continue;
                // A note left silent never sounded, so it is no anchor for the next bow.
                if (note.EndSample <= note.StartSample) continue;
                int desk = plan.Desk[note.Index];
                if (desk < 0 || desk >= plan.Desks) continue;
                // The bow interval measures from the desk's latest attack and reverses at the later
                // end of any slur tied there. The lead can delay an earlier note past its successor,
                // so the latest attack is not always the last written note.
                if (note.StartSample > seedAttack[desk])
                {
                    seedAttack[desk] = note.StartSample;
                    seedEnd[desk] = BowEnd(note);
                }
                else if (note.StartSample == seedAttack[desk] && BowEnd(note) > seedEnd[desk])
                {
                    seedEnd[desk] = BowEnd(note);
                }
                // The next bow's slur predecessor is the desk's last sounded note in written order.
                if (seedNote[desk] < 0 || notes[note.Index].Start > notes[seedNote[desk]].Start)
                {
                    seedNote[desk] = note.Index;
                }
            }
            // A note an earlier join dropped is no longer in the schedule; the carried seed keeps
            // its sounded attack. Take the later of the two, then remember the merged seed for the
            // next join. Sounded attacks are a fact of the performance, so a second change on the
            // same bar reads the same seed.
            carry?.Ensure(plan.Desks);
            if (carry != null)
            {
                for (int d = 0; d < plan.Desks; d++)
                {
                    if (carry.Note[d] >= 0)
                    {
                        if (carry.Attack[d] > seedAttack[d])
                        {
                            seedAttack[d] = carry.Attack[d];
                            seedEnd[d] = carry.End[d];
                        }
                        else if (carry.Attack[d] == seedAttack[d] && carry.End[d] > seedEnd[d])
                        {
                            seedEnd[d] = carry.End[d];
                        }
                        if (seedNote[d] < 0 || notes[carry.Note[d]].Start > notes[seedNote[d]].Start)
                        {
                            seedNote[d] = carry.Note[d];
                        }
                    }
                    carry.Attack[d] = seedAttack[d];
                    carry.End[d] = seedEnd[d];
                    carry.Note[d] = seedNote[d];
                }
            }
            for (int d = 0; d < plan.Desks; d++)
            {
                List<int> line = byDesk[d];
                // Written order (tick, then pitch, then index), as the bow reads the page.
                line.Sort(delegate (int a, int b)
                {
                    int cmp = notes[kept[a].Index].Start.CompareTo(notes[kept[b].Index].Start);
                    if (cmp != 0) return cmp;
                    cmp = notes[kept[a].Index].Pitch.CompareTo(notes[kept[b].Index].Pitch);
                    return cmp != 0 ? cmp : kept[a].Index.CompareTo(kept[b].Index);
                });
                long lastAttack = seedAttack[d], lastEnd = seedEnd[d];
                int lastNote = seedNote[d];
                foreach (int k in line)
                {
                    ScheduledNote note = kept[k];
                    if (note.StartSample < barAt)
                    {
                        // Already sounded: a fixed anchor the next bow measures from. The interval
                        // takes the latest attack and the later end of any slur tied there; the slur
                        // predecessor is the last written note. A held note earlier than the seed
                        // clobbers neither. The bow reverses at the bow end, not the agogic tail.
                        long bowEnd = BowEnd(note);
                        if (note.StartSample > lastAttack)
                        {
                            lastAttack = note.StartSample;
                            lastEnd = bowEnd;
                        }
                        else if (note.StartSample == lastAttack && bowEnd > lastEnd)
                        {
                            lastEnd = bowEnd;
                        }
                        if (lastNote < 0 || notes[note.Index].Start > notes[lastNote].Start)
                        {
                            lastNote = note.Index;
                        }
                        continue;
                    }
                    // The join clamps a pending bow the new reading wanted before the bar to the bar
                    // line, saturating its sounding end at the end of 64-bit time. That truncates the
                    // stroke; report it even when the bow needs no further push, not a silent short bow.
                    // A wide sum: a negative rubato shift can make the shifted end negative, and the
                    // intended end is the clamp's own (barAt + the fresh span), which may still fit.
                    if (note.StartSample == barAt && fresh.TryGetValue(note.Index, out long clampedAt) && clampedAt < barAt
                        && freshEnd.TryGetValue(note.Index, out long clampedEnd)
                        && (BigInteger)clampedEnd + (barAt - clampedAt) > long.MaxValue)
                        return false;
                    long delay = 0;
                    if (lastNote >= 0)
                    {
                        if (BowPlanner.Slurred(notes[lastNote], notes[note.Index]))
                        {
                            // A slur keeps the fresh reading's spacing from its predecessor's real
                            // attack, carrying the clamp displacement as part of the stroke's delay.
                            // It sits at that spacing whether the join left it early or late, but never
                            // before the bar it was kept from.
                            long freshPrev = fresh.TryGetValue(lastNote, out long fp) ? fp : lastAttack;
                            long freshCur = fresh.TryGetValue(note.Index, out long fc) ? fc : note.StartSample;
                            long gap = freshCur > freshPrev ? freshCur - freshPrev : 0;
                            long target = Add(lastAttack, gap);
                            if (target < barAt) target = barAt;
                            delay = target - note.StartSample;
                        }
                        else
                        {
                            long earliest = Add(lastAttack, Math.Max(1L, need));
                            if (lastEnd > earliest) earliest = lastEnd;
                            if (note.StartSample < earliest) delay = earliest - note.StartSample;
                        }
                    }
                    if (delay != 0)
                    {
                        if (delay > 0)
                        {
                            // An attack or sounding end the bow cannot represent is a timing issue, not
                            // a silent pile at the end of time.
                            if (note.StartSample > long.MaxValue - delay || note.EndSample > long.MaxValue - delay) return false;
                            note.StartSample += delay;
                            note.EndSample += delay;
                            note.DecayEndSample = Add(note.DecayEndSample, delay);
                            note.UndampedEndSample = Add(note.UndampedEndSample, delay);
                            note.BowEndSample = Add(note.BowEndSample, delay);
                        }
                        else
                        {
                            // Pulled back to the stroke's spacing; the target is at or after the bar,
                            // so the attack and the ends stay in representable time.
                            note.StartSample += delay;
                            note.EndSample += delay;
                            note.DecayEndSample += delay;
                            note.UndampedEndSample += delay;
                            note.BowEndSample += delay;
                        }
                        if (note.EndSample <= note.StartSample) note.EndSample = Add(note.StartSample, 1);
                        if (note.DecayEndSample < note.EndSample) note.DecayEndSample = note.EndSample;
                        kept[k] = note;
                    }
                    long attack = kept[k].StartSample;
                    // The bow reverses at the end as it read it (before the agogic tail), carried with
                    // the attack; a note the fresh reading does not name keeps its sounding end. A
                    // slur tied at the same attack keeps the longer of the two ends.
                    long end = bowSpan.TryGetValue(note.Index, out long span) ? Add(attack, span) : kept[k].EndSample;
                    if (attack == lastAttack && lastEnd > end) end = lastEnd;
                    lastAttack = attack;
                    lastEnd = end;
                    lastNote = note.Index;
                }
            }
            return true;
        }

        /// <summary>A sum that saturates at the end of 64-bit time, like a ring tail, instead of overflowing.</summary>
        private static long Add(long a, long b)
        {
            return a > long.MaxValue - b ? long.MaxValue : a + b;
        }

        /// <summary>
        /// The end the bow reverses at: the sounding end as the bow read it, before the agogic tail.
        /// A note that carries no bow end (a hand-built schedule) falls back to its sounding end.
        /// </summary>
        private static long BowEnd(ScheduledNote note)
        {
            return note.BowEndSample > note.StartSample ? note.BowEndSample : note.EndSample;
        }
    }
}