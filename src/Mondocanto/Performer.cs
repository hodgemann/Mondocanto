// Copyright 2026 🪿 MAXIMUM GOOSE LABORATORY
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;

namespace Mondocanto
{
    /// <summary>How to read a score. Expression 0 is the page. Intensity chooses which voices enter.</summary>
    public sealed class PerformancePlan
    {
        public int Seed;
        public int IntensityLevel;
        public int Expression;
        public int SampleRate;

        public PerformancePlan(int seed, int intensityLevel, int expression, int sampleRate)
        {
            Seed = seed;
            IntensityLevel = intensityLevel;
            Expression = expression;
            SampleRate = sampleRate;
        }
    }

    public struct RealizedNote
    {
        public int Index;
        public int Voice;
        public int Pitch;
        public int Velocity;
        public Timbre Timbre;
        public long Tick;
        public long StartSample;
        public long EndSample;
        /// <summary>Where the decay curve ends. A damped note keeps its pedaled decay past EndSample.</summary>
        public long DecayEndSample;
    }

    /// <summary>One performance of a score, in sample indexes measured from the start of the piece.</summary>
    public sealed class Realization
    {
        public RealizedNote[] Notes = Array.Empty<RealizedNote>();
        public long[] BarSamples = Array.Empty<long>();
        public long LengthSamples;
    }

    /// <summary>
    /// Turns a score and a plan into note times. The same score, seed, expression, intensity and sample rate
    /// always produce the same samples. Content problems are reported in <paramref name="issues"/> and produce
    /// an empty realization. They are not thrown.
    /// </summary>
    public static class Performer
    {
        private struct Work
        {
            public int Index;
            public int Voice;
            public int Pitch;
            public int Velocity;
            public long Start;
            public long Duration;
            public Timbre Timbre;
        }

        public static Realization Realize(Score? score, PerformancePlan? plan, IList<string> issues)
        {
            if (issues == null) throw new ArgumentNullException(nameof(issues));
            int before = issues.Count;
            long nominal;
            if (!Validate(score, plan, issues, out nominal) || score == null || plan == null) return new Realization();
            Realization made = Build(score, plan, nominal, issues);
            if (issues.Count > before) return new Realization();
            return made;
        }

        private static bool Validate(Score? score, PerformancePlan? plan, IList<string> issues, out long nominal)
        {
            int before = issues.Count;
            nominal = 0;
            if (score == null) { issues.Add("music.score: missing score"); return false; }
            if (plan == null) { issues.Add("music.plan: missing plan"); return false; }
            if (plan.SampleRate <= 0) issues.Add("music.rate: sample rate must be a positive number of samples per second");
            if (plan.Expression < 0) issues.Add("music.expression: expression must be zero or positive");
            if (string.IsNullOrWhiteSpace(score.Id)) issues.Add("music.score: an id is required");
            if (score.Divisions <= 0) issues.Add("music.score: divisions (ticks per quarter) must be positive");
            if (score.BeatsPerBar <= 0) issues.Add("music.score: beats per bar must be positive");
            if (score.TempoBpm <= 0) issues.Add("music.score: tempo must be a positive number of quarters per minute");
            if (score.LengthTicks < 0) issues.Add("music.score: length must be zero (derive it) or positive");
            Voice[] voices = score.Voices ?? Array.Empty<Voice>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < voices.Length; i++)
            {
                Voice voice = voices[i];
                if (voice == null) { issues.Add("music.voice: voice " + i + " is missing"); continue; }
                if (voice.Id == null || string.IsNullOrWhiteSpace(voice.Id)) issues.Add("music.voice: voice " + i + " needs an id");
                else if (!seen.Add(voice.Id)) issues.Add("music.voice: duplicate id '" + voice.Id + "'");
            }
            ScoreNote[] notes = score.Notes ?? Array.Empty<ScoreNote>();
            long end = 0;
            for (int i = 0; i < notes.Length; i++)
            {
                ScoreNote note = notes[i];
                if (note == null) { issues.Add("music.note: note " + i + " is missing"); continue; }
                if (note.Voice < 0 || note.Voice >= voices.Length || voices[note.Voice] == null)
                    issues.Add("music.note: note " + i + " names a voice that is not in the score");
                if (note.Pitch < 0 || note.Pitch > 127)
                    issues.Add("music.note: note " + i + " pitch must be a MIDI number from 0 to 127");
                if (note.Start < 0) issues.Add("music.note: note " + i + " starts before the score");
                if (note.Duration <= 0) issues.Add("music.note: note " + i + " duration must be positive");
                if (note.Velocity < 1 || note.Velocity > 127)
                    issues.Add("music.note: note " + i + " velocity must be a MIDI velocity from 1 to 127");
                if (note.Start >= 0 && note.Duration > 0 && note.Start > long.MaxValue - note.Duration)
                    issues.Add("music.note: note " + i + " length overflows");
                else if (note.Start >= 0 && note.Duration > 0 && note.Start + note.Duration > end) end = note.Start + note.Duration;
                if (score.LengthTicks > 0 && note.Start >= 0 && note.Duration > 0
                    && note.Start <= long.MaxValue - note.Duration
                    && note.Start + note.Duration > score.LengthTicks)
                    issues.Add("music.note: note " + i + " ends after the written length");
            }
            PhraseMark[] phrases = score.Phrases ?? Array.Empty<PhraseMark>();
            for (int i = 0; i < phrases.Length; i++)
            {
                PhraseMark phrase = phrases[i];
                if (phrase == null) { issues.Add("music.phrase: phrase " + i + " is missing"); continue; }
                if (phrase.Start < 0 || phrase.End <= phrase.Start)
                    issues.Add("music.phrase: phrase " + i + " needs a positive span");
                if (phrase.DynamicFromPerMille < 0 || phrase.DynamicToPerMille < 0)
                    issues.Add("music.phrase: phrase " + i + " dynamics must be zero or positive");
                if (phrase.End > end) end = phrase.End;
            }
            TempoMark[] tempos = score.TempoMarks ?? Array.Empty<TempoMark>();
            for (int i = 0; i < tempos.Length; i++)
            {
                TempoMark mark = tempos[i];
                if (mark == null) { issues.Add("music.tempo: tempo mark " + i + " is missing"); continue; }
                if (mark.Start < 0 || mark.End <= mark.Start)
                    issues.Add("music.tempo: tempo mark " + i + " needs a positive span");
                if (mark.FromPerMille <= 0 || mark.ToPerMille <= 0)
                    issues.Add("music.tempo: tempo mark " + i + " per-mille must be positive");
                if (mark.End > end) end = mark.End;
            }
            PedalMark[] pedals = score.Pedals ?? Array.Empty<PedalMark>();
            for (int i = 0; i < pedals.Length; i++)
            {
                PedalMark pedal = pedals[i];
                if (pedal == null) { issues.Add("music.pedal: pedal " + i + " is missing"); continue; }
                if (pedal.Start < 0 || pedal.End <= pedal.Start)
                    issues.Add("music.pedal: pedal " + i + " needs a positive span");
                if (pedal.Voice < -1 || pedal.Voice >= voices.Length)
                    issues.Add("music.pedal: pedal " + i + " names a voice that is not in the score");
                else if (pedal.Voice >= 0 && (voices[pedal.Voice] == null || voices[pedal.Voice].Timbre != Timbre.Piano))
                    issues.Add("music.pedal: pedal " + i + " needs a piano voice");
                if (pedal.End > end) end = pedal.End;
            }
            if (score.LengthTicks > 0) nominal = score.LengthTicks;
            else if (end > 0) nominal = end;
            else if (score.Divisions > 0 && score.BeatsPerBar > 0) nominal = (long)score.Divisions * score.BeatsPerBar;
            if (nominal < 0) issues.Add("music.score: length overflowed");
            // The tempo map and bar map are int-indexed arrays: past this a length does not fit
            // in one array. How much memory that array takes is the caller's choice of length.
            if (nominal > int.MaxValue - 1) issues.Add("music.length: the tick count does not fit in one array");
            long barTicks = score.Divisions > 0 && score.BeatsPerBar > 0 ? (long)score.Divisions * score.BeatsPerBar : 0;
            if (barTicks > 0 && nominal / barTicks > int.MaxValue - 1)
                issues.Add("music.length: the bar count does not fit in one array");
            return issues.Count == before;
        }

        private static Realization Build(Score score, PerformancePlan plan, long nominal, IList<string> issues)
        {
            Voice[] voices = score.Voices ?? Array.Empty<Voice>();
            ScoreNote[] notes = score.Notes ?? Array.Empty<ScoreNote>();
            PhraseMark[] phrases = score.Phrases ?? Array.Empty<PhraseMark>();
            TempoMark[] tempos = score.TempoMarks ?? Array.Empty<TempoMark>();
            PedalMark[] pedals = score.Pedals ?? Array.Empty<PedalMark>();
            var work = new List<Work>();
            for (int i = 0; i < notes.Length; i++)
            {
                ScoreNote note = notes[i];
                if (voices[note.Voice].EnterAtLevel > plan.IntensityLevel) continue;
                work.Add(new Work
                {
                    Index = i,
                    Voice = note.Voice,
                    Pitch = note.Pitch,
                    Velocity = note.Velocity,
                    Start = note.Start,
                    Duration = note.Duration,
                    Timbre = voices[note.Voice].Timbre,
                });
            }
            work.Sort(delegate (Work a, Work b)
            {
                int cmp = a.Voice.CompareTo(b.Voice);
                if (cmp != 0) return cmp;
                cmp = a.Start.CompareTo(b.Start);
                if (cmp != 0) return cmp;
                cmp = a.Pitch.CompareTo(b.Pitch);
                if (cmp != 0) return cmp;
                return a.Index.CompareTo(b.Index);
            });
            for (int i = 0; i < work.Count; i++)
            {
                Work note = work[i];
                // One voice is one line: a later onset ends a legato. Notes that start together do not cut each other.
                long next = long.MaxValue;
                for (int j = i + 1; j < work.Count && work[j].Voice == note.Voice; j++)
                {
                    if (work[j].Start > note.Start) { next = work[j].Start; break; }
                }
                long duration = note.Duration;
                if (notes[note.Index].Articulation == Articulation.Staccato)
                    duration = Math.Max(1, duration / 2);
                else if (notes[note.Index].Articulation == Articulation.Legato)
                {
                    long delta = duration / 50;
                    long extended = duration > long.MaxValue - delta ? long.MaxValue : duration + delta;
                    if (next > note.Start && extended > next - note.Start) extended = next - note.Start;
                    if (extended < 1) extended = 1;
                    duration = extended;
                }
                int dynamic = DynamicAt(phrases, note.Start);
                long velocity = (long)note.Velocity * dynamic / 1000L;
                if (notes[note.Index].Articulation == Articulation.Accent) velocity = velocity * 115L / 100L;
                if (velocity > int.MaxValue) velocity = int.MaxValue;
                if (velocity < 0) velocity = 0;
                note.Duration = duration;
                note.Velocity = (int)velocity;
                work[i] = note;
            }

            // The pedal replaces the sounding end after articulation: a staccato or legato release
            // inside the window still rings. The written release decides coverage, not the halved
            // or extended one. A restrike damps later, in sample time.
            for (int i = 0; i < work.Count; i++)
            {
                Work note = work[i];
                if (note.Timbre != Timbre.Piano) continue;
                ScoreNote written = notes[note.Index];
                long release = written.Start + written.Duration;
                long ring = note.Duration > long.MaxValue - note.Start ? long.MaxValue : note.Start + note.Duration;
                for (int p = 0; p < pedals.Length; p++)
                {
                    PedalMark pedal = pedals[p];
                    if (pedal == null || pedal.Start > release || release >= pedal.End) continue;
                    if (pedal.Voice >= 0 && pedal.Voice != note.Voice) continue;
                    if (pedal.End > ring) ring = pedal.End;
                }
                if (ring > note.Start && ring - note.Start > note.Duration)
                {
                    note.Duration = ring - note.Start;
                    work[i] = note;
                }
            }

            long maxTick = nominal;
            for (int i = 0; i < work.Count; i++)
            {
                if (work[i].Start > long.MaxValue - work[i].Duration)
                {
                    issues.Add("music.length: note length overflowed");
                    return new Realization();
                }
                long end = work[i].Start + work[i].Duration;
                if (end > maxTick) maxTick = end;
            }
            if (maxTick > int.MaxValue - 1)
            {
                issues.Add("music.length: the tick count does not fit in one array");
                return new Realization();
            }

            int[] phraseOrder = PhraseOrder(phrases);
            int[] gain = new int[phrases.Length];
            var rng = new MusicRng(plan.Seed, "rubato");
            for (int i = 0; i < phraseOrder.Length; i++)
                gain[phraseOrder[i]] = HouseStyle.PhraseGainMin + rng.NextInt(HouseStyle.PhraseGainSpan);
            int response = HouseStyle.IntensityResponse(plan.IntensityLevel);

            int ticks = (int)maxTick;
            long[] tickSample = new long[ticks + 1];
            long samples = 0;
            long remainder = 0;
            long denom;
            try { denom = checked((long)score.TempoBpm * score.Divisions * 1000L); }
            catch (OverflowException)
            {
                issues.Add("music.tempo: the tempo map does not fit in 64-bit sample time");
                return new Realization();
            }
            if (denom <= 0)
            {
                issues.Add("music.tempo: the tempo map does not fit in 64-bit sample time");
                return new Realization();
            }
            try
            {
                for (int tick = 0; tick < ticks; tick++)
                {
                    tickSample[tick] = samples;
                    long stretch = StretchAt(phrases, gain, response, plan.Expression, tick);
                    int tempo = TempoPerMilleAt(tempos, tick);
                    long numer;
                    if (tempo == 1000)
                    {
                        numer = checked((long)plan.SampleRate * 60L * stretch);
                    }
                    else
                    {
                        // Divide the wide product, never the per-mille stretch: dividing stretch
                        // first would drop up to a thousandth of a tick every tick. What remains
                        // is a truncation below 1 / (bpm * divisions * 1000) samples per tick,
                        // deterministic and in the same direction every time.
                        System.Numerics.BigInteger wide = (System.Numerics.BigInteger)plan.SampleRate * 60L * stretch * 1000L / tempo;
                        if (wide > long.MaxValue)
                        {
                            issues.Add("music.tempo: the tempo map does not fit in 64-bit sample time");
                            return new Realization();
                        }
                        numer = (long)wide;
                    }
                    remainder = checked(remainder + numer);
                    samples = checked(samples + remainder / denom);
                    remainder %= denom;
                }
            }
            catch (OverflowException)
            {
                issues.Add("music.tempo: the tempo map does not fit in 64-bit sample time");
                return new Realization();
            }
            tickSample[ticks] = samples;

            long roll;
            if (!TryChordRoll(plan.Expression, plan.SampleRate, response, out roll))
            {
                issues.Add("music.tempo: the chord roll does not fit in 64-bit sample time");
                return new Realization();
            }

            work.Sort(delegate (Work a, Work b)
            {
                int cmp = a.Start.CompareTo(b.Start);
                if (cmp != 0) return cmp;
                cmp = a.Pitch.CompareTo(b.Pitch);
                if (cmp != 0) return cmp;
                cmp = a.Voice.CompareTo(b.Voice);
                if (cmp != 0) return cmp;
                return a.Index.CompareTo(b.Index);
            });

            var realized = new RealizedNote[work.Count];
            int group = 0;
            while (group < work.Count)
            {
                int groupEnd = group + 1;
                while (groupEnd < work.Count && work[groupEnd].Start == work[group].Start) groupEnd++;
                int count = groupEnd - group;
                for (int i = group; i < groupEnd; i++)
                {
                    Work note = work[i];
                    long delay = count <= 1 ? 0 : (long)((System.Numerics.BigInteger)roll * (i - group) / (count - 1));
                    long startTick = note.Start;
                    long endTick = note.Start + note.Duration;
                    if (endTick > maxTick) endTick = maxTick;
                    if (endTick < startTick) endTick = startTick;
                    if (startTick < 0 || endTick < 0 || startTick > ticks || endTick > ticks)
                    {
                        issues.Add("music.note: note time does not fit the tempo map");
                        return new Realization();
                    }
                    long startSample;
                    long endSample;
                    long decayEndSample;
                    try
                    {
                        startSample = checked(tickSample[(int)startTick] + delay);
                        endSample = checked(tickSample[(int)endTick] + delay);
                        decayEndSample = endSample;
                        if (endSample <= startSample) endSample = checked(startSample + 1);
                    }
                    catch (OverflowException)
                    {
                        issues.Add("music.tempo: note sample time does not fit in 64-bit sample time");
                        return new Realization();
                    }
                    realized[i] = new RealizedNote
                    {
                        Index = note.Index,
                        Voice = note.Voice,
                        Pitch = note.Pitch,
                        Velocity = note.Velocity,
                        Timbre = note.Timbre,
                        Tick = note.Start,
                        StartSample = startSample,
                        EndSample = endSample,
                        DecayEndSample = decayEndSample,
                    };
                }
                group = groupEnd;
            }

            // A restrike damps the previous piano note of the same pitch: the sounding end moves
            // to the new attack while the decay curve keeps its pedaled length.
            for (int i = 0; i < realized.Length; i++)
            {
                if (realized[i].Timbre != Timbre.Piano) continue;
                long next = long.MaxValue;
                for (int j = 0; j < realized.Length; j++)
                {
                    if (j == i || realized[j].Timbre != Timbre.Piano || realized[j].Pitch != realized[i].Pitch) continue;
                    if (realized[j].StartSample > realized[i].StartSample && realized[j].StartSample < next)
                        next = realized[j].StartSample;
                }
                if (next < realized[i].EndSample) realized[i].EndSample = next;
            }

            long barTicks = (long)score.BeatsPerBar * score.Divisions;
            int bars = (int)(nominal / barTicks) + 1;
            var barSamples = new long[bars];
            for (int i = 0; i < bars; i++)
            {
                long tick = i * barTicks;
                if (tick > maxTick) tick = maxTick;
                barSamples[i] = tickSample[(int)tick];
            }
            long lengthAt = nominal <= maxTick ? nominal : maxTick;
            long length = tickSample[(int)lengthAt];
            for (int i = 0; i < realized.Length; i++)
                if (realized[i].EndSample > length) length = realized[i].EndSample;
            return new Realization { Notes = realized, BarSamples = barSamples, LengthSamples = length };
        }

        private static int FindWinningPhrase(PhraseMark[] phrases, long tick)
        {
            int winner = -1;
            for (int i = 0; i < phrases.Length; i++)
            {
                PhraseMark phrase = phrases[i];
                if (phrase == null || tick < phrase.Start || tick >= phrase.End) continue;
                if (winner < 0 || phrase.Start > phrases[winner].Start ||
                    (phrase.Start == phrases[winner].Start && phrase.End > phrases[winner].End))
                    winner = i;
            }
            return winner;
        }

        private static int FindWinningTempo(TempoMark[] tempos, long tick)
        {
            int winner = -1;
            for (int i = 0; i < tempos.Length; i++)
            {
                TempoMark mark = tempos[i];
                if (mark == null || tick < mark.Start || tick >= mark.End) continue;
                if (winner < 0 || mark.Start > tempos[winner].Start ||
                    (mark.Start == tempos[winner].Start && mark.End > tempos[winner].End))
                    winner = i;
            }
            return winner;
        }

        private static int TempoPerMilleAt(TempoMark[] tempos, long tick)
        {
            int winner = FindWinningTempo(tempos, tick);
            if (winner < 0) return 1000;
            TempoMark mark = tempos[winner];
            long span = mark.End - mark.Start;
            if (span < 1) span = 1;
            // Both ends are validated positive, so the ramp stays between them and fits an int.
            long value = mark.FromPerMille + checked((mark.ToPerMille - (long)mark.FromPerMille) * (tick - mark.Start) / span);
            return (int)value;
        }

        private static int DynamicAt(PhraseMark[] phrases, long tick)
        {
            int winner = FindWinningPhrase(phrases, tick);
            if (winner < 0) return 1000;
            PhraseMark mark = phrases[winner];
            long span = mark.End - mark.Start;
            if (span < 1) span = 1;
            long value = mark.DynamicFromPerMille + (mark.DynamicToPerMille - (long)mark.DynamicFromPerMille) * (tick - mark.Start) / span;
            if (value < 0) return 0;
            if (value > int.MaxValue) return int.MaxValue;
            return (int)value;
        }

        private static int[] PhraseOrder(PhraseMark[] phrases)
        {
            var order = new int[phrases.Length];
            for (int i = 0; i < order.Length; i++) order[i] = i;
            Array.Sort(order, delegate (int a, int b)
            {
                PhraseMark? pa = phrases[a], pb = phrases[b];
                if (pa == null && pb == null) return a.CompareTo(b);
                if (pa == null) return -1;
                if (pb == null) return 1;
                int cmp = pa.Start.CompareTo(pb.Start);
                if (cmp != 0) return cmp;
                cmp = pa.End.CompareTo(pb.End);
                if (cmp != 0) return cmp;
                return a.CompareTo(b);
            });
            return order;
        }

        private static long StretchAt(PhraseMark[] phrases, int[] gain, int response, int expression, long tick)
        {
            int winner = FindWinningPhrase(phrases, tick);
            if (winner < 0 || expression == 0) return 1000;
            PhraseMark mark = phrases[winner];
            long span = mark.End - mark.Start;
            if (span < 1) span = 1;
            long u = (tick - mark.Start) * 1000L / span;
            long rubato = (long)expression * HouseStyle.RubatoPerMilleAtExpression100 * gain[winner] / 100L / 1000L;
            rubato = rubato * response / 1000L;
            long delta = 0;
            if (u >= 800) delta = rubato * (u - 800) / 200L;
            else if (u >= 150 && u < 550)
            {
                long hump = u < 350 ? u - 150 : 550 - u;
                delta = -rubato * hump / 200L;
            }
            long stretch = 1000 + delta;
            // A tick still moves forward. Stretch below 1 would run musical time backwards.
            if (stretch < 1) stretch = 1;
            if (stretch > int.MaxValue) stretch = int.MaxValue;
            return stretch;
        }

        private static bool TryChordRoll(int expression, int sampleRate, int response, out long roll)
        {
            roll = 0;
            if (expression == 0 || sampleRate <= 0 || response <= 0) return true;
            // Divide through a wide product so a large expression does not wrap before the division.
            System.Numerics.BigInteger value = (System.Numerics.BigInteger)expression * sampleRate;
            value *= HouseStyle.ChordRollMsAtExpression100;
            value /= 100;
            value /= 1000;
            value *= response;
            value /= 1000;
            if (value < 0 || value > long.MaxValue) return false;
            roll = (long)value;
            return true;
        }
    }
}
