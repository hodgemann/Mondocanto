// Copyright 2026 🪿 MAXIMUM GOOSE LABORATORY
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;

namespace Mondocanto
{
    /// <summary>
    /// Mapping conventions every score reader shares, whatever the file format: the General MIDI
    /// program map onto the four house timbres, tempo in microseconds per quarter, written tempo
    /// changes as per-mille spans, and sustain down/up events as pedal windows. A reader parses
    /// its own format into these quantities and calls here, so MIDI and MusicXML read the same
    /// page the same way.
    /// </summary>
    public static class ScoreMapping
    {
        /// <summary>
        /// The General MIDI program (0–127) read as one of the four house timbres. The map follows
        /// how the instrument sounds, not its GM family name:
        /// struck and plucked decay is piano (pianos, guitars, basses, pizzicato strings, harp,
        /// sitar, banjo, shamisen, koto, kalimba); sustained ensemble tone is strings (organ,
        /// bowed strings, ensembles, synth pads, fiddle); one sustained wind or lead line is horn
        /// (brass, reeds, pipes, bagpipe, shanai, synth leads); struck colour is bell (chromatic
        /// and orchestral percussion, synth effects and sound effects). A program outside 0–127
        /// reads as piano, the default instrument.
        /// </summary>
        public static Timbre TimbreForProgram(int program)
        {
            if (program < 0 || program > 127) return Timbre.Piano;
            if (program <= 7) return Timbre.Piano;                    // pianos
            if (program <= 15) return Timbre.Bell;                    // chromatic percussion
            if (program <= 23) return Timbre.Strings;                 // organ: sustained keyboard tone
            if (program <= 39) return Timbre.Piano;                   // guitars and basses: plucked decay
            if (program == 45 || program == 46) return Timbre.Piano;  // pizzicato strings, orchestral harp
            if (program <= 55) return Timbre.Strings;                 // bowed strings and ensembles
            if (program <= 87) return Timbre.Horn;                    // brass, reeds, pipes, synth leads
            if (program <= 95) return Timbre.Strings;                 // synth pads
            if (program <= 103) return Timbre.Bell;                   // synth effects
            if (program == 109 || program == 111) return Timbre.Horn; // bagpipe, shanai
            if (program == 110) return Timbre.Strings;                // fiddle
            if (program <= 111) return Timbre.Piano;                  // sitar, banjo, shamisen, koto, kalimba
            return Timbre.Bell;                                       // percussive and sound effects
        }

        /// <summary>General MIDI channel 9 (the tenth channel) is the unpitched percussion kit.</summary>
        public static bool IsPercussionChannel(int channel) => channel == 9;

        /// <summary>
        /// A tempo in microseconds per quarter note as quarters per minute, truncated. The caller
        /// reports a non-positive value; this divides the positive ones.
        /// </summary>
        public static int BpmForMicroseconds(long microsecondsPerQuarter) => (int)(60_000_000L / microsecondsPerQuarter);

        /// <summary>
        /// Written tempo changes as the page's per-mille tempo marks. <paramref name="tempos"/> is
        /// every tempo event in tick order, the last at a shared tick winning; its first entry is
        /// the written tempo the marks are relative to. Each later change holds until the next
        /// change or the sounding end, so an instant change is a flat span, never a ramp.
        /// <paramref name="soundingEnd"/> is the written length or a later pedal lift, so a
        /// pedaled tail keeps the tempo it was held at. A change at or past the sounding end
        /// sounds nothing and makes no mark; a change too extreme to notate in per-mille is
        /// reported and skipped.
        /// </summary>
        public static TempoMark[] TempoMarks(IReadOnlyList<(long Tick, int Bpm)> tempos, long soundingEnd, IList<string> issues)
        {
            if (tempos == null) throw new ArgumentNullException(nameof(tempos));
            if (issues == null) throw new ArgumentNullException(nameof(issues));
            var marks = new List<TempoMark>();
            if (tempos.Count < 2 || soundingEnd <= 0) return marks.ToArray();
            int baseBpm = tempos[0].Bpm;
            var changes = new List<(long Tick, int Bpm)>();
            int current = baseBpm;
            for (int i = 1; i < tempos.Count; i++)
            {
                if (tempos[i].Bpm == current) continue;
                current = tempos[i].Bpm;
                changes.Add(tempos[i]);
            }
            for (int i = 0; i < changes.Count; i++)
            {
                long start = changes[i].Tick;
                if (start >= soundingEnd) continue;
                long end = i + 1 < changes.Count ? changes[i + 1].Tick : soundingEnd;
                if (end > soundingEnd) end = soundingEnd;
                if (end <= start) continue;
                long perMille = ((long)changes[i].Bpm * 1000 + baseBpm / 2) / baseBpm;
                if (perMille < 1) perMille = 1;
                if (perMille > int.MaxValue)
                {
                    issues.Add("score.tempo: the change at tick " + start + " is too extreme to notate in per-mille");
                    continue;
                }
                marks.Add(new TempoMark { Start = start, End = end, FromPerMille = (int)perMille, ToPerMille = (int)perMille });
            }
            return marks.ToArray();
        }

        /// <summary>
        /// Sustain down/up events as pedal windows for one voice, in tick order. A down opens a
        /// window and the next up closes it; a down while already down changes nothing. A pedal
        /// still down at the end rings one tick past the written length, so the last written
        /// release falls inside the window. The caller maps only piano voices: the page pedals
        /// nothing else.
        /// </summary>
        public static PedalMark[] PedalWindows(IReadOnlyList<(long Tick, bool Down)> events, int voice, long lengthTicks)
        {
            if (events == null) throw new ArgumentNullException(nameof(events));
            var marks = new List<PedalMark>();
            long open = -1;
            for (int i = 0; i < events.Count; i++)
            {
                if (events[i].Down)
                {
                    if (open < 0) open = events[i].Tick;
                }
                else if (open >= 0)
                {
                    if (events[i].Tick > open) marks.Add(new PedalMark { Start = open, End = events[i].Tick, Voice = voice });
                    open = -1;
                }
            }
            if (open >= 0)
            {
                long end = lengthTicks < long.MaxValue ? lengthTicks + 1 : long.MaxValue;
                if (end > open) marks.Add(new PedalMark { Start = open, End = end, Voice = voice });
            }
            return marks.ToArray();
        }
    }
}
