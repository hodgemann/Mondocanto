// Copyright 2026 🪿 MAXIMUM GOOSE LABORATORY
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;

namespace Mondocanto
{
    /// <summary>
    /// Builds the living accompaniment a MusicXML lead sheet's chord symbols imply: a real
    /// accompanist's reading rather than a mechanical oom-pah. The reader gathers and dedups the
    /// symbols and resolves the timbre; this turns them into notes, pedal windows and a notice.
    ///
    /// The character is chosen from the written tempo and the meter in quarters (the page, so it
    /// sounds at every expression): a lively score comps — <b>waltz</b> in a triple meter,
    /// <b>stride</b> in a duple or quadruple one, <b>pop comping</b> (syncopated offbeat pushes) in a
    /// fast quadruple one — and a slow one breathes as an <b>arpeggiated ballad</b>, or holds
    /// <b>sustained</b> blocks when very slow. A symbol shorter than two quarters is one block at any
    /// tempo. The meter is the reader's quarters-per-bar, so a compound meter is read in its quarters
    /// (6/8 as three, 12/8 as six) like every other meter the reader maps.
    ///
    /// On top of the pattern: the upper chord is voice-led (the inversion that moves least from the
    /// previous chord, a written <c>&lt;bass&gt;</c>/<c>&lt;inversion&gt;</c> always winning); the bass
    /// is active (a chromatic approach into the next root, and a walking fifth on the strong beats of
    /// a long span); a pedal window per symbol lets a piano harmony ring and connect, lifting at the
    /// change; and the velocities carry the weight of the meter and the bass/chord roles. The
    /// performer's own phrasing then breathes over the voice at expression &gt; 0, and its roll, lead,
    /// voicing and hands take it as any voice. Everything here is integer arithmetic and a pure
    /// function of the page, so the same score always reads the same accompaniment.
    /// </summary>
    internal static class HarmonyAccompaniment
    {
        /// <summary>The quarter tempo at or above which the accompaniment comps rather than blending.</summary>
        internal const int CompingTempoBpm = 100;

        /// <summary>The quarter tempo at or above which a quadruple meter comps pop (syncopated) rather than stride.</summary>
        internal const int PopTempoBpm = 160;

        /// <summary>The quarter tempo below which a slow score holds sustained blocks rather than arpeggiating.</summary>
        internal const int SustainedTempoBpm = 60;

        /// <summary>The bass register's base: C2, so a bass pitch class sounds in octave 2.</summary>
        internal const int BassBase = 36;

        /// <summary>The chord register's base: C3, so the voice-led upper structure sits in octave 3.</summary>
        internal const int ChordBase = 48;

        /// <summary>The written velocity of a bass strike before the metric weight.</summary>
        internal const int BassVelocity = 80;

        /// <summary>The written velocity of a chord strike before the metric weight.</summary>
        internal const int ChordVelocity = 75;

        /// <summary>The metric weight of a downbeat, in parts per thousand of the role velocity.</summary>
        internal const int DownbeatPerMille = 1100;

        /// <summary>The metric weight of the half-bar of an even meter of four or more quarters.</summary>
        internal const int HalfBarPerMille = 1050;

        /// <summary>The metric weight of a strike between the beats.</summary>
        internal const int OffbeatPerMille = 950;

        /// <summary>A span at least this many quarters walks its bass (root, fifth, …) instead of holding the root.</summary>
        internal const int WalkingSpanQuarters = 4;

        /// <summary>A symbol shorter than this many quarters is one block at any tempo.</summary>
        internal const int ShortSpanQuarters = 2;

        internal enum Style { Stride, Waltz, Pop, Ballad, Sustained }

        // One voiced symbol: its span, its structural bass and its voice-led upper structure.
        private struct Chord
        {
            public long Start;
            public long End;
            public int RootPc;
            public int BassPc;
            public int[] Upper;
            public int? Fifth;
        }

        internal static void Add(List<(long Tick, MusicXmlHarmonyEvent H)> harmonies, Timbre timbre, int voiceIndex,
            Score score, long measureEnd, List<Voice> voices, List<ScoreNote> noteList, List<PedalMark> pedals,
            HashSet<string> usedIds, ref long lengthTicks, IList<string> issues)
        {
            int div = score.Divisions;
            int beatsPerBar = score.BeatsPerBar;
            long barTicks = (long)div * beatsPerBar;
            long eighth = Math.Max(1, div / 2);
            Style style = ChooseStyle(score.TempoBpm, beatsPerBar);
            int felt = beatsPerBar;
            long beatTicks = div;

            // Phase 1 — voice each symbol, leading the upper structure from the previous chord. A
            // written bass/inversion is the page and wins; otherwise the least-motion inversion sets
            // both the upper voicing and the structural bass.
            var chords = new List<Chord>();
            int[]? prev = null;
            for (int i = 0; i < harmonies.Count; i++)
            {
                long start = harmonies[i].Tick;
                long end = i + 1 < harmonies.Count ? harmonies[i + 1].Tick : measureEnd;
                if (end <= start) end = start + div;
                MusicXmlHarmonyEvent h = harmonies[i].H;
                if (h.Function != null)
                {
                    issues.Add("musicxml: functional harmony '" + h.Function + "' at tick " + start + " is not voiced");
                    continue;
                }
                int rootStep = HarmonyVoicing.StepSemitone(h.RootStep);
                int[]? intervals = HarmonyVoicing.Intervals(h.Kind, h.Degrees);
                int[]? chordTones = HarmonyVoicing.ChordTones(h.Kind, h.Degrees);
                if (rootStep < 0 || intervals == null || chordTones == null)
                {
                    if (rootStep >= 0 && HarmonyVoicing.KindDegrees(h.Kind) != null)
                        issues.Add("musicxml: chord kind '" + h.Kind + "' at tick " + start + " has no tones left after its degrees; it is not voiced");
                    else
                        issues.Add("musicxml: chord kind '" + h.Kind + "' at tick " + start + " is not voiced");
                    continue;
                }
                int rootPc = Mod12(rootStep + h.RootAlter);

                // The written bass, else the written inversion's chord tone, else the Neapolitan
                // sixth's default first inversion. -1 means the notation leaves the bass free.
                int writtenBass = -1;
                if (h.HasBass && HarmonyVoicing.StepSemitone(h.BassStep) >= 0)
                    writtenBass = Mod12(HarmonyVoicing.StepSemitone(h.BassStep) + h.BassAlter);
                else
                {
                    int inversion = h.Inversion;
                    if (!h.HasInversion && !h.HasBass && h.Kind == "Neapolitan") inversion = 1;
                    // A written inversion (including an explicit 0) pins the bass; one past the
                    // chord's tones is reported and read as root position, not left free to voice-lead.
                    if (h.HasInversion || inversion > 0)
                    {
                        if (inversion >= chordTones.Length)
                        {
                            issues.Add("musicxml: inversion " + inversion + " at tick " + start + " is past the chord's tones; read as root position");
                            writtenBass = Mod12(rootPc + chordTones[0]);
                        }
                        else
                            writtenBass = Mod12(rootPc + chordTones[inversion]);
                    }
                }

                // The least-motion inversion of the upper structure. Ties keep the top note steadiest,
                // then the lowest inversion (root position first), so the reading is deterministic.
                int bestR = 0;
                long bestMotion = long.MaxValue, bestTop = long.MaxValue;
                int[] bestUpper = CloseVoicing(rootPc, intervals, 0);
                for (int r = 0; r < intervals.Length; r++)
                {
                    int[] upper = CloseVoicing(rootPc, intervals, r);
                    long motion = Motion(upper, prev);
                    long top = prev == null ? 0 : Math.Abs((long)upper[upper.Length - 1] - prev[prev.Length - 1]);
                    if (motion < bestMotion || (motion == bestMotion && top < bestTop)
                        || (motion == bestMotion && top == bestTop && r < bestR))
                    {
                        bestMotion = motion; bestTop = top; bestR = r; bestUpper = upper;
                    }
                }
                int bassPc = writtenBass >= 0 ? writtenBass : Mod12(rootPc + intervals[bestR]);
                // The walking fifth is the degree-5 tone, not a fixed chord-tone index: a suspension
                // orders its fifth before the suspended tone, and Italian/Tristan have no fifth.
                int? fifth = HarmonyVoicing.FifthInterval(h.Kind, h.Degrees);
                chords.Add(new Chord { Start = start, End = end, RootPc = rootPc, BassPc = bassPc, Upper = bestUpper, Fifth = fifth });
                prev = bestUpper;
            }
            if (chords.Count == 0) return;

            // Phase 2 — the pattern, the active bass and the pedal.
            var generated = new List<ScoreNote>();
            long endMost = lengthTicks;
            void AddNote(int pitch, long start, long dur, int velocity)
            {
                if (dur < 1) dur = 1;
                if (pitch < 0 || pitch > 127)
                {
                    issues.Add("musicxml: chord tone " + pitch + " at tick " + start + " is outside the MIDI range; it is skipped");
                    return;
                }
                generated.Add(new ScoreNote { Voice = voiceIndex, Pitch = pitch, Start = start, Duration = dur, Velocity = velocity });
                if (start + dur > endMost) endMost = start + dur;
            }
            int BassVel(long tick) => BassVelocity * Metric(tick, div, barTicks, beatsPerBar) / 1000;
            int ChordVel(long tick) => ChordVelocity * Metric(tick, div, barTicks, beatsPerBar) / 1000;

            for (int c = 0; c < chords.Count; c++)
            {
                Chord ch = chords[c];
                long start = ch.Start, end = ch.End, span = end - start;
                bool walking = span >= WalkingSpanQuarters * div;
                int bassMidi = BassBase + ch.BassPc;

                // A pedal window per symbol: the harmony rings through its span and lifts at the
                // change. It opens one tick in so a note releasing exactly on the change (the
                // approach, a held block) falls in no window and stops dry, rather than being latched
                // by the next symbol's pedal and ringing under it. Piano only; a one-tick span needs
                // no pedal. A sustained timbre needs none either.
                if (timbre == Timbre.Piano && end > start + 1)
                    pedals.Add(new PedalMark { Start = start + 1, End = end, Voice = voiceIndex });

                // A slow score blends; a brief symbol is one block at any tempo, so a quick change
                // is not thinned to a lone bass strike.
                if (style == Style.Sustained || span < ShortSpanQuarters * div)
                {
                    AddNote(bassMidi, start, span, BassVel(start));
                    foreach (int p in ch.Upper) AddNote(p, start, span, ChordVel(start));
                    continue;
                }

                // A pickup off the felt-beat grid still sounds its chord at the onset.
                if (start % beatTicks != 0)
                    foreach (int p in ch.Upper) AddNote(p, start, Math.Min(eighth, span), ChordVel(start));

                long firstBar = start / barTicks * barTicks;
                int bassIndex = 0, toneIndex = 0;
                for (long bar = firstBar; bar < end; bar += barTicks)
                {
                    for (int k = 0; k < felt; k++)
                    {
                        long tick = bar + k * beatTicks;
                        if (tick < start || tick >= end) continue;
                        long dur = Math.Min(eighth, end - tick);
                        // A walking span alternates the structural bass and the fifth on its strong
                        // beats; a chord with no fifth holds its structural bass.
                        int WalkPc() => walking && bassIndex % 2 == 1 && ch.Fifth.HasValue ? Mod12(ch.RootPc + ch.Fifth.Value) : ch.BassPc;

                        if (style == Style.Ballad)
                        {
                            // Bass on the downbeat, one voice-led chord tone per beat after it, cycling.
                            long toneDur = Math.Min(beatTicks, end - tick);
                            if (k == 0) { AddNote(BassBase + WalkPc(), tick, toneDur, BassVel(tick)); bassIndex++; }
                            else { AddNote(ch.Upper[toneIndex % ch.Upper.Length], tick, toneDur, ChordVel(tick)); toneIndex++; }
                            continue;
                        }
                        if (style == Style.Pop)
                        {
                            // Bass on the strong beats, the chord pushed onto every offbeat eighth.
                            if (k % 2 == 0) { AddNote(BassBase + WalkPc(), tick, dur, BassVel(tick)); bassIndex++; }
                            if (div >= 2)
                            {
                                long off = tick + beatTicks / 2;
                                if (off >= start && off < end)
                                    foreach (int p in ch.Upper) AddNote(p, off, Math.Min(eighth, end - off), ChordVel(off));
                            }
                            else if (k % 2 == 1)
                            {
                                // No offbeat grid when a quarter is one tick: play the on-beat pattern.
                                foreach (int p in ch.Upper) AddNote(p, tick, dur, ChordVel(tick));
                            }
                            continue;
                        }
                        bool bassBeat = style == Style.Waltz ? k == 0 : k % 2 == 0;
                        if (bassBeat) { AddNote(BassBase + WalkPc(), tick, dur, BassVel(tick)); bassIndex++; }
                        else foreach (int p in ch.Upper) AddNote(p, tick, dur, ChordVel(tick));
                    }
                }

                // An active bass: a chromatic approach into the next chord's root on the last eighth
                // of the span, so the bass walks to the change instead of sitting on the root. With
                // no offbeat grid (a quarter is one tick) there is no room for it, so it is skipped.
                if (div >= 2 && span >= ShortSpanQuarters * div && c + 1 < chords.Count)
                {
                    long at = end - eighth;
                    if (at >= start)
                    {
                        int approach = ApproachPitch(bassMidi, BassBase + chords[c + 1].BassPc);
                        if (approach >= 0) AddNote(approach, at, eighth, BassVel(at));
                    }
                }
            }

            string id = "harmony";
            string uniqueId = id;
            for (int suffix = 2; usedIds.Contains(uniqueId); suffix++) uniqueId = id + "-" + suffix;
            usedIds.Add(uniqueId);
            voices.Add(new Voice { Id = uniqueId, Timbre = timbre, EnterAtLevel = 0, Priority = -1, Hand = PianoHand.Auto });
            generated.Sort(delegate (ScoreNote a, ScoreNote b)
            {
                int cmp = a.Start.CompareTo(b.Start);
                return cmp != 0 ? cmp : a.Pitch.CompareTo(b.Pitch);
            });
            noteList.AddRange(generated);
            if (endMost > lengthTicks) lengthTicks = endMost;
            string article = style == Style.Ballad ? "an" : "a";
            issues.Add("musicxml: read " + chords.Count + " chord symbols as " + article + " " + StyleName(style) + " accompaniment");
        }

        internal static Style ChooseStyle(int tempoBpm, int beatsPerBar)
        {
            if (tempoBpm < CompingTempoBpm)
                return tempoBpm < SustainedTempoBpm ? Style.Sustained : Style.Ballad;
            if (beatsPerBar == 3) return Style.Waltz;
            if (beatsPerBar == 4 && tempoBpm >= PopTempoBpm) return Style.Pop;
            return Style.Stride;
        }

        private static string StyleName(Style style)
        {
            switch (style)
            {
                case Style.Waltz: return "waltz";
                case Style.Pop: return "pop comping";
                case Style.Ballad: return "arpeggiated ballad";
                case Style.Sustained: return "sustained";
                default: return "stride";
            }
        }

        // A close-position voicing of inversion r: interval r is the lowest tone, and each following
        // chord tone is placed in the next octave above the previous one, so the voicing is always
        // ascending with distinct pitches even when an interval is compound (a 9th or higher) or
        // negative. A floor-division octave shift then lands the lowest tone in [C3, C4).
        private static int[] CloseVoicing(int rootPc, int[] intervals, int r)
        {
            int n = intervals.Length;
            int rootMidi = ChordBase + rootPc;
            var pitches = new int[n];
            int prev = rootMidi + intervals[r];
            pitches[0] = prev;
            for (int j = 1; j < n; j++)
            {
                int p = rootMidi + intervals[(r + j) % n];
                while (p <= prev) p += 12;
                pitches[j] = p;
                prev = p;
            }
            int shift = 12 * FloorDiv(pitches[0] - ChordBase, 12);
            for (int j = 0; j < n; j++) pitches[j] -= shift;
            return pitches;
        }

        // Floor division (C# truncates toward zero); the divisor is positive.
        private static int FloorDiv(int a, int b)
        {
            int q = a / b;
            return a % b < 0 ? q - 1 : q;
        }

        // How far a candidate voicing sits from the previous one. Lower is smoother; the first chord
        // (no previous) is free. With the same number of tones the voices pair in pitch order (both
        // voicings ascend), so a voice is never abandoned; nearest-neighbour only when counts differ.
        internal static long Motion(int[] upper, int[]? prev)
        {
            if (prev == null) return 0;
            long sum = 0;
            if (upper.Length == prev.Length)
            {
                for (int i = 0; i < upper.Length; i++) sum += Math.Abs((long)upper[i] - prev[i]);
                return sum;
            }
            foreach (int c in upper)
            {
                int best = int.MaxValue;
                foreach (int p in prev)
                {
                    int d = Math.Abs(c - p);
                    if (d < best) best = d;
                }
                sum += best;
            }
            return sum;
        }

        // A chromatic approach into the next bass: the semitone below or above it, whichever is
        // nearer the current bass, but never the current bass itself (that would be a restrike, not
        // an approach). -1 when neither neighbour is a usable pitch.
        private static int ApproachPitch(int current, int next)
        {
            int below = next - 1, above = next + 1;
            int pick;
            if (below == current) pick = above;
            else if (above == current) pick = below;
            else pick = Math.Abs(below - current) <= Math.Abs(above - current) ? below : above;
            return pick < 0 || pick > 127 ? -1 : pick;
        }

        // The weight of the meter at a tick, in parts per thousand: downbeat heaviest, the half-bar
        // of an even meter of four or more quarters next, a strike between the beats lightest.
        private static int Metric(long tick, long div, long barTicks, int beatsPerBar)
        {
            long inBar = tick % barTicks;
            if (inBar == 0) return DownbeatPerMille;
            if (beatsPerBar >= 4 && beatsPerBar % 2 == 0 && inBar == barTicks / 2) return HalfBarPerMille;
            if (tick % div == 0) return 1000;
            return OffbeatPerMille;
        }

        private static int Mod12(int semitones)
        {
            int m = semitones % 12;
            return m < 0 ? m + 12 : m;
        }
    }
}
