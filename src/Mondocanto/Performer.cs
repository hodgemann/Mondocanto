// Copyright 2026 🪿 MAXIMUM GOOSE LABORATORY
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;

namespace Mondocanto
{
    /// <summary>
    /// Which house gestures a performance applies. Written marks (tempo, pedal, phrase dynamics,
    /// articulation) are the page and always apply; these are the interpretive gestures that
    /// expression scales. The default is All. Isolating one gesture is for listening comparisons.
    /// </summary>
    [Flags]
    public enum HouseGestures
    {
        None = 0,
        Rubato = 1,
        Roll = 2,
        Lead = 4,
        Voicing = 8,
        Tenuto = 16,
        Agogic = 32,
        /// <summary>
        /// Orchestral breath: a strings or horn voice lifts before each new phrase and its first
        /// onset there speaks with a bow bite or breath bloom. Struck timbres do not breathe.
        /// </summary>
        Breath = 64,
        /// <summary>
        /// The pianist's hands: a chord one hand cannot reach rolls upward, a leap the hand
        /// cannot travel in time arrives late (and the lateness carries), and the hand leaves its
        /// keys early to make a leap. The pedal keeps a pedaled note ringing.
        /// </summary>
        Hands = 128,
        /// <summary>
        /// The string section's bow: a bow change the page asks faster than the bow can stroke and
        /// reverse arrives late, and the lateness carries. Slurred notes share a bow; a passage the
        /// bow can manage is left as written.
        /// </summary>
        Bowing = 256,
        /// <summary>
        /// One bow's carry (opt-in, not in <see cref="All"/>): a bow that sounds longer than
        /// <see cref="HouseStyle.BowCarryMs"/> changes — mid-note as a brief dip and re-grip, or at
        /// the note boundary with the reversal wait when it runs out before an attack. The shipped
        /// gesture set never sees it, so the shipped renders are unchanged.
        /// </summary>
        BowCarry = 512,
        /// <summary>
        /// The performer's own phrasing where the page writes none: every stretch of the score
        /// that no phrase mark covers is read into phrases from its notes (rests, long notes,
        /// arrivals, bar groupings), so rubato, roll and breath have spans there. An inferred
        /// phrase swells and tapers, and a voice of flat written velocity takes a metric accent
        /// inside it. Written phrase marks always win where they are. See <see cref="PhraseInference"/>.
        /// </summary>
        Phrasing = 1024,
        All = Rubato | Roll | Lead | Voicing | Tenuto | Agogic | Breath | Hands | Bowing | Phrasing,
    }

    /// <summary>How to read a score. Expression 0 is the page. Intensity chooses which voices enter.</summary>
    public sealed class PerformancePlan
    {
        public int Seed;
        public int IntensityLevel;
        public int Expression;
        public int SampleRate;
        /// <summary>Which interpretive gestures apply. Part of the determinism key.</summary>
        public HouseGestures Gestures = HouseGestures.All;
        /// <summary>Which sound renders the notes. House is the shipped default; Rich is the opt-in richer tone. Part of the determinism key.</summary>
        public Sound Sound = Sound.House;
        /// <summary>
        /// A global tempo scale in parts per thousand of the written tempo and its marks. 1000 is
        /// the page; 500 is half speed, 2000 twice as fast. A reactive input the host may change
        /// while playing; the conductor lands it on a bar line. Part of the determinism key.
        /// </summary>
        public int TempoPerMille = 1000;
        /// <summary>
        /// A global register shift in semitones applied to every note. 0 is the page; negative is
        /// darker and heavier, positive brighter and higher. A reactive input the host may change
        /// while playing; the conductor lands it on a bar line and a note already ringing keeps its
        /// pitch until it releases. A transposed pitch is held to the MIDI range 0–127 the
        /// instruments can sound. Part of the determinism key.
        /// </summary>
        public int RegisterSemitones;
        /// <summary>
        /// A global articulation scale in parts per thousand of the sounding note length. 1000 is
        /// the page; below 1000 detaches the notes (shorter, more agitated), above 1000 flows them
        /// into one another (longer, more legato). A reactive input the host may change while
        /// playing; the conductor lands it on a bar line. Part of the determinism key.
        /// </summary>
        public int ArticulationPerMille = 1000;
        /// <summary>
        /// A global tone-brightness tilt in parts per thousand. 1000 is the page; above 1000 leans
        /// the tone toward its upper partials (brighter, edgier), below 1000 toward the fundamental
        /// (darker, warmer). It shapes the spectrum, not the loudness. The conductor applies it as a
        /// smooth tilt on the mix bus, on every sound. Part of the determinism key.
        /// </summary>
        public int BrightnessPerMille = 1000;
        // A transient one-bar tempo ramp the conductor sets for a single bar-line re-reading so a
        // speed change eases in rather than jumping. TempoRampFrom 0 means no ramp: the scale is
        // TempoPerMille at every tick. Not part of the plan a host reads or copies.
        internal int TempoRampFrom;
        internal long TempoRampStart;
        internal long TempoRampEnd;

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
        /// <summary>The written articulation, carried to the renderer.</summary>
        public Articulation Articulation;
        public long Tick;
        public long StartSample;
        public long EndSample;
        /// <summary>Where the decay curve ends. A damped note keeps its pedaled decay past EndSample.</summary>
        public long DecayEndSample;
        /// <summary>
        /// Phrase-start shaping for a strings or horn note, in parts per thousand of the house
        /// breath at expression 100. 0 is the page.
        /// </summary>
        public long BreathPerMille;
        /// <summary>The sounding end before a restrike of the same piano key damped it.</summary>
        public long UndampedEndSample;
        /// <summary>
        /// The sounding end as the bow read it, before the agogic tail lengthens it. The bow reverses
        /// at this end, not at the tail the finger holds past it.
        /// </summary>
        public long BowEndSample;
        /// <summary>
        /// Mid-note bow changes (the opt-in BowCarry gesture): the sample positions where the bow
        /// runs out inside this note and changes with a dip and re-grip. Null when the bow carries
        /// the whole note.
        /// </summary>
        public long[]? BowChanges;
    }

    /// <summary>One performance of a score, in sample indexes measured from the start of the piece.</summary>
    public sealed class Realization
    {
        public RealizedNote[] Notes = Array.Empty<RealizedNote>();
        public long[] BarSamples = Array.Empty<long>();
        public long LengthSamples;
        // Bar lines that begin a bar: a bar line on the written end closes the piece instead.
        internal int BarStarts;
        // The phrases this reading shaped: the written marks, then the inferred ones. A bar-line
        // join breathes against the same spans.
        internal PhraseMark[] Phrases = Array.Empty<PhraseMark>();
    }

    /// <summary>
    /// Turns a score and a plan into note times. The same score, seed, expression, intensity, sample rate
    /// and gesture set always produce the same samples. Content problems are reported in <paramref name="issues"/>
    /// and produce an empty realization. They are not thrown.
    /// </summary>
    public static class Performer
    {
        /// <summary>
        /// The most elements one array holds: Array.MaxLength on 64-bit .NET 6 and later, for every
        /// element type (Array.MaxLength itself is not in netstandard2.1). The tick and bar maps
        /// each hold one element past their last index, so the last index is one less.
        /// </summary>
        internal const int MaxArrayLength = 0x7FFFFFC7;

        private struct Work
        {
            public int Index;
            public int Voice;
            public int Pitch;
            public int Velocity;
            public long Start;
            public long Duration;
            public Timbre Timbre;
            public bool Pedaled;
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

        internal static bool Validate(Score? score, PerformancePlan? plan, IList<string> issues, out long nominal)
        {
            int before = issues.Count;
            nominal = 0;
            if (score == null) { issues.Add("music.score: missing score"); return false; }
            if (plan == null) { issues.Add("music.plan: missing plan"); return false; }
            if (plan.SampleRate <= 0) issues.Add("music.rate: sample rate must be a positive number of samples per second");
            if (plan.Expression < 0) issues.Add("music.expression: expression must be zero or positive");
            if (plan.TempoPerMille <= 0) issues.Add("music.tempo: the tempo scale must be a positive number of parts per thousand");
            if (plan.ArticulationPerMille <= 0) issues.Add("music.articulation: the articulation scale must be a positive number of parts per thousand");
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
                if (voice.Hand < PianoHand.Auto || voice.Hand > PianoHand.Right)
                    issues.Add("music.voice: voice " + i + " hand must be Auto, Left or Right");
                else if (voice.Hand != PianoHand.Auto && voice.Timbre != Timbre.Piano)
                    issues.Add("music.voice: voice " + i + " names a hand but is not a piano voice");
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
            // The tempo map and bar map are arrays of one more element than their last index: past
            // this a length does not fit in one array. How much memory that array takes is the
            // caller's choice of length.
            if (nominal > MaxArrayLength - 1) issues.Add("music.length: the tick count does not fit in one array");
            long barTicks = score.Divisions > 0 && score.BeatsPerBar > 0 ? (long)score.Divisions * score.BeatsPerBar : 0;
            if (barTicks > 0 && nominal / barTicks > MaxArrayLength - 1)
                issues.Add("music.length: the bar count does not fit in one array");
            return issues.Count == before;
        }

        private static Realization Build(Score score, PerformancePlan plan, long nominal, IList<string> issues)
        {
            Voice[] voices = score.Voices ?? Array.Empty<Voice>();
            ScoreNote[] notes = score.Notes ?? Array.Empty<ScoreNote>();
            PhraseMark[] writtenPhrases = score.Phrases ?? Array.Empty<PhraseMark>();
            // The performer's own phrasing fills what the page leaves open. The written marks keep
            // their indexes and draws; the inferred ones follow them.
            PhraseMark[] inferred = (plan.Gestures & HouseGestures.Phrasing) != 0
                ? PhraseInference.Infer(score) : Array.Empty<PhraseMark>();
            int writtenCount = writtenPhrases.Length;
            PhraseMark[] phrases = writtenPhrases;
            if (inferred.Length > 0)
            {
                phrases = new PhraseMark[writtenCount + inferred.Length];
                Array.Copy(writtenPhrases, phrases, writtenCount);
                Array.Copy(inferred, 0, phrases, writtenCount, inferred.Length);
            }
            TempoMark[] tempos = score.TempoMarks ?? Array.Empty<TempoMark>();
            PedalMark[] pedals = score.Pedals ?? Array.Empty<PedalMark>();
            int response = HouseStyle.IntensityResponse(plan.IntensityLevel);
            // The inferred shape (arch and metric accent) scales like the other gestures.
            long shapeAmount = inferred.Length > 0 && plan.Expression > 0
                ? (long)((System.Numerics.BigInteger)plan.Expression * response / 100) : 0;
            bool[] flatVoices = shapeAmount > 0 ? PhraseInference.FlatVoices(score) : Array.Empty<bool>();
            long shapeDiv = score.Divisions;
            long shapeBar = (long)score.Divisions * score.BeatsPerBar;
            var work = new List<Work>();
            for (int i = 0; i < notes.Length; i++)
            {
                ScoreNote note = notes[i];
                if (voices[note.Voice].EnterAtLevel > plan.IntensityLevel) continue;
                int pitch = note.Pitch + plan.RegisterSemitones;
                if (pitch < 0) pitch = 0;
                else if (pitch > 127) pitch = 127;
                work.Add(new Work
                {
                    Index = i,
                    Voice = note.Voice,
                    Pitch = pitch,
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
                long duration = note.Duration;
                if (notes[note.Index].Articulation == Articulation.Staccato)
                    duration = Math.Max(1, duration / 2);
                if (plan.ArticulationPerMille != 1000)
                    duration = Math.Max(1, (long)((System.Numerics.BigInteger)duration * plan.ArticulationPerMille / 1000L));
                int dynamic = DynamicAt(phrases, note.Start);
                long velocity = (long)note.Velocity * dynamic / 1000L;
                if (shapeAmount > 0)
                {
                    int shaped = FindWinningPhrase(phrases, note.Start);
                    if (shaped >= writtenCount)
                    {
                        long factor = PhraseInference.ShapePerMille(phrases[shaped], note.Start,
                            flatVoices[note.Voice], shapeDiv, shapeBar, score.BeatsPerBar, shapeAmount);
                        System.Numerics.BigInteger wide = (System.Numerics.BigInteger)velocity * factor / 1000L;
                        velocity = wide > int.MaxValue ? int.MaxValue : (long)wide;
                    }
                }
                if (notes[note.Index].Articulation == Articulation.Accent) velocity = velocity * 115L / 100L;
                if (notes[note.Index].Articulation == Articulation.Tenuto && plan.Expression > 0
                    && (plan.Gestures & HouseGestures.Tenuto) != 0)
                {
                    long lift = (HouseStyle.TenutoVelocityPerMille - 1000L) * plan.Expression * response / 100L / 1000L;
                    System.Numerics.BigInteger wide = (System.Numerics.BigInteger)velocity * (1000L + lift) / 1000L;
                    velocity = wide > int.MaxValue ? int.MaxValue : (long)wide;
                }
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
                    note.Pedaled = true;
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
            if (maxTick > MaxArrayLength - 1)
            {
                issues.Add("music.length: the tick count does not fit in one array");
                return new Realization();
            }

            int[] phraseOrder = PhraseOrder(writtenPhrases);
            int[] gain = new int[phrases.Length];
            var rng = new MusicRng(plan.Seed, "rubato");
            for (int i = 0; i < phraseOrder.Length; i++)
                gain[phraseOrder[i]] = HouseStyle.PhraseGainMin + rng.NextInt(HouseStyle.PhraseGainSpan);
            // One roll share per phrase, drawn in phrase order so a voice entering at a new
            // onset cannot insert or delete a draw. Every chord in the phrase shares the width.
            int[] rollGain = new int[phrases.Length];
            var rollRng = new MusicRng(plan.Seed, "roll");
            for (int i = 0; i < phraseOrder.Length; i++)
                rollGain[phraseOrder[i]] = HouseStyle.RollGainMin + rollRng.NextInt(HouseStyle.RollGainSpan);
            // Inferred phrases draw from their own streams, in written order, so inferring never
            // moves a written phrase's draw.
            var inferredRng = new MusicRng(plan.Seed, "rubato.inferred");
            var inferredRollRng = new MusicRng(plan.Seed, "roll.inferred");
            for (int i = writtenCount; i < phrases.Length; i++)
            {
                gain[i] = HouseStyle.PhraseGainMin + inferredRng.NextInt(HouseStyle.PhraseGainSpan);
                rollGain[i] = HouseStyle.RollGainMin + inferredRollRng.NextInt(HouseStyle.RollGainSpan);
            }

            // The denominator is checked before the tick map is allocated, so a tempo that cannot
            // be read never costs a length-sized array.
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
            int ticks = (int)maxTick;
            long[] tickSample = new long[ticks + 1];
            long samples = 0;
            long remainder = 0;
            // The winning phrase changes only where a phrase starts or ends, so it is found once per
            // stretch between those edges, not once per tick against every phrase.
            bool rubato = (plan.Gestures & HouseGestures.Rubato) != 0 && plan.Expression != 0;
            long[] edges = rubato ? PhraseEdges(phrases) : Array.Empty<long>();
            int edge = 0;
            long nextEdge = 0;
            int stretchWinner = -1;
            try
            {
                for (int tick = 0; tick < ticks; tick++)
                {
                    tickSample[tick] = samples;
                    if (rubato && tick >= nextEdge)
                    {
                        stretchWinner = FindWinningPhrase(phrases, tick);
                        while (edge < edges.Length && edges[edge] <= tick) edge++;
                        nextEdge = edge < edges.Length ? edges[edge] : long.MaxValue;
                    }
                    long stretch = rubato ? StretchOf(phrases, stretchWinner, gain, response, plan.Expression, tick) : 1000;
                    int tempo = TempoPerMilleAt(tempos, tick);
                    int scale = TempoScaleAt(plan, tick);
                    long numer;
                    if (scale == 1000)
                    {
                        // The page: the shipped arithmetic, unchanged so a render with no reactive
                        // input is byte-identical.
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
                    }
                    else
                    {
                        // The global tempo scale multiplies the written tempo and its marks. Widen
                        // before dividing so the scale costs no per-tick truncation of its own.
                        System.Numerics.BigInteger wide = (System.Numerics.BigInteger)plan.SampleRate * 60L * stretch * 1000000L
                            / ((System.Numerics.BigInteger)tempo * scale);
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

            long roll = 0;
            if ((plan.Gestures & HouseGestures.Roll) != 0
                && !TryChordRoll(plan.Expression, plan.SampleRate, response, out roll))
            {
                issues.Add("music.tempo: the chord roll does not fit in 64-bit sample time");
                return new Realization();
            }
            long leadPerRank = (plan.Gestures & HouseGestures.Lead) != 0
                ? (long)((System.Numerics.BigInteger)plan.Expression * plan.SampleRate
                    * HouseStyle.MelodyLeadMsAtExpression100 / 100 / 1000 * response / 1000)
                : 0;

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
                int topPriority = int.MinValue;
                for (int i = group; i < groupEnd; i++)
                {
                    int p = voices[work[i].Voice].Priority;
                    if (p > topPriority) topPriority = p;
                }
                int rollWinner = FindWinningPhrase(phrases, work[group].Start);
                int rollScale = rollWinner < 0 ? 1000 : rollGain[rollWinner];
                System.Numerics.BigInteger wideRoll = (System.Numerics.BigInteger)roll * rollScale / 1000L;
                if (wideRoll > long.MaxValue)
                {
                    issues.Add("music.tempo: the chord roll does not fit in 64-bit sample time");
                    return new Realization();
                }
                long groupRoll = (long)wideRoll;
                for (int i = group; i < groupEnd; i++)
                {
                    Work note = work[i];
                    int priority = voices[note.Voice].Priority;
                    // Each priority tier rolls upward among its own notes; the top tier speaks
                    // at the written time and lower tiers wait leadPerRank per rank below it.
                    int tierCount = 0, tierRank = 0;
                    for (int j = group; j < groupEnd; j++)
                    {
                        if (voices[work[j].Voice].Priority != priority) continue;
                        if (j < i) tierRank++;
                        tierCount++;
                    }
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
                        long rollDelay = tierCount <= 1 ? 0 : (long)((System.Numerics.BigInteger)groupRoll * tierRank / (tierCount - 1));
                        long leadDelay = 0;
                        if (priority < topPriority)
                        {
                            // Widen before subtracting: an int rank gap can wrap negative.
                            System.Numerics.BigInteger wide = (System.Numerics.BigInteger)leadPerRank * ((long)topPriority - priority);
                            if (wide > long.MaxValue)
                            {
                                issues.Add("music.tempo: the melody lead does not fit in 64-bit sample time");
                                return new Realization();
                            }
                            leadDelay = (long)wide;
                        }
                        long delay = checked(leadDelay + rollDelay);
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
                        Articulation = notes[note.Index].Articulation,
                        Tick = note.Start,
                        StartSample = startSample,
                        EndSample = endSample,
                        DecayEndSample = decayEndSample,
                    };
                }
                // Chord voicing: rank the piano notes of this onset against each other, never
                // against other timbres. The top speaks brighter, the inner voices softer.
                int pianoCount = 0;
                for (int i = group; i < groupEnd; i++)
                    if (work[i].Timbre == Timbre.Piano) pianoCount++;
                if (pianoCount >= 2 && plan.Expression > 0 && (plan.Gestures & HouseGestures.Voicing) != 0)
                {
                    long topLift = (HouseStyle.VoicingTopPerMille - 1000L) * plan.Expression * response / 100L / 1000L;
                    long innerCut = (HouseStyle.VoicingInnerPerMille - 1000L) * plan.Expression * response / 100L / 1000L;
                    int seen = 0;
                    for (int i = group; i < groupEnd; i++)
                    {
                        if (work[i].Timbre != Timbre.Piano) continue;
                        seen++;
                        long factor = seen == pianoCount ? 1000L + topLift : seen == 1 ? 1000L : 1000L + innerCut;
                        System.Numerics.BigInteger wide = (System.Numerics.BigInteger)realized[i].Velocity * factor / 1000L;
                        // A large expression can drive the inner cut negative; clamp before the cast.
                        realized[i].Velocity = wide > int.MaxValue ? int.MaxValue : wide < 0 ? 0 : (int)wide;
                    }
                }
                group = groupEnd;
            }

            // The hands move attacks after the roll and lead, before the agogic tails measure
            // their spans. The release before a leap waits until after the tails, so a legato
            // or accent tail is cut too.
            bool hands = plan.Expression > 0 && (plan.Gestures & HouseGestures.Hands) != 0;
            long amount = (long)((System.Numerics.BigInteger)plan.Expression * response / 100);
            HandPlan? handPlan = null;
            bool[] pedaled = new bool[work.Count];
            for (int i = 0; i < work.Count; i++) pedaled[i] = work[i].Pedaled;
            int[] leapOf = Array.Empty<int>();
            List<HandPerformer.Leap> leaps = new List<HandPerformer.Leap>();
            if (hands && amount > 0)
            {
                handPlan = HandPlanner.Plan(score);
                if (!HandPerformer.Shift(realized, pedaled, handPlan, plan.SampleRate, amount, out leapOf, out leaps))
                {
                    issues.Add("music.hand: the hand timing does not fit in 64-bit sample time");
                    return new Realization();
                }
            }

            // The bow moves strings attacks after the hands and before the agogic tails measure
            // their spans, so a late bow change keeps the note's length and the tail follows it.
            bool bowing = plan.Expression > 0 && (plan.Gestures & (HouseGestures.Bowing | HouseGestures.BowCarry)) != 0;
            BowPlan? bowPlan = null;
            if (bowing && amount > 0)
            {
                bowPlan = BowPlanner.Plan(score);
                if (!BowPerformer.Shift(realized, notes, bowPlan, plan.SampleRate, amount,
                    (plan.Gestures & HouseGestures.BowCarry) != 0))
                {
                    issues.Add("music.bow: the bow timing does not fit in 64-bit sample time");
                    return new Realization();
                }
            }

            // The bow's sounding end, before the agogic tail lengthens it: a join re-spaces the bow
            // from this end, as the bow read it, not from the tail the finger holds past it.
            for (int i = 0; i < realized.Length; i++) realized[i].BowEndSample = realized[i].EndSample;

            // Legato overlap and agogic accents live in sample time: a tick-space percentage
            // truncates to nothing on short notes. The finger or bow holds past the written
            // release, so the tail overlaps the next onset; a same-pitch restrike still damps
            // below. A pedaled note is governed by its ring, not by the finger, so it is left alone.
            if (plan.Expression > 0 && (plan.Gestures & HouseGestures.Agogic) != 0)
            {
                for (int i = 0; i < realized.Length; i++)
                {
                    if (work[i].Pedaled) continue;
                    Articulation art = notes[realized[i].Index].Articulation;
                    long delta = art == Articulation.Legato ? HouseStyle.LegatoLengthPerMille - 1000L
                        : art == Articulation.Accent ? HouseStyle.AccentLengthPerMille - 1000L : 0;
                    if (delta == 0) continue;
                    long scaled = delta * plan.Expression * response / 100L / 1000L;
                    if (scaled <= 0) continue;
                    RealizedNote note = realized[i];
                    long span = note.EndSample - note.StartSample;
                    System.Numerics.BigInteger wide = (System.Numerics.BigInteger)span * scaled / 1000L;
                    if (wide > long.MaxValue - note.EndSample) wide = long.MaxValue - note.EndSample;
                    long ext = (long)wide;
                    if (ext <= 0) continue;
                    note.EndSample += ext;
                    note.DecayEndSample = note.EndSample;
                    realized[i] = note;
                }
            }

            if (handPlan != null) HandPerformer.Release(realized, pedaled, handPlan, leapOf, leaps, amount);

            if (plan.Expression > 0 && (plan.Gestures & HouseGestures.Breath) != 0)
                Breathe(realized, phrases, plan, response);

            // The breath cut tails and lifted bows: reconcile the carry dips on the final bow ends.
            if (bowPlan != null && (plan.Gestures & HouseGestures.BowCarry) != 0)
                BowPerformer.PlaceDips(realized, notes, bowPlan, plan.SampleRate);

            // The conductor re-damps a key when a bar-line change adds or drops its restrike.
            for (int i = 0; i < realized.Length; i++) realized[i].UndampedEndSample = realized[i].EndSample;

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
            // A note the breath left silent sounds nothing, so its late attack adds no trailing length.
            for (int i = 0; i < realized.Length; i++)
                if (realized[i].EndSample > realized[i].StartSample && realized[i].EndSample > length) length = realized[i].EndSample;
            int barStarts = (int)(nominal / barTicks) + (nominal % barTicks != 0 ? 1 : 0);
            if (barStarts > bars) barStarts = bars;
            return new Realization { Notes = realized, BarSamples = barSamples, LengthSamples = length, BarStarts = barStarts, Phrases = phrases };
        }

        /// <summary>
        /// Orchestral breath, in sample time after the legato and agogic tails. The first onset of
        /// a strings or horn voice inside each phrase mark is a breath onset: its notes carry the
        /// breath amount for the synth's bow bite and bloom, and the same voice's earlier notes
        /// end the lift before the onset's earliest attack, so real silence opens before the
        /// phrase. A note keeps at least one sample. Only the voice's own notes and the phrase
        /// marks decide it, so voices entering at an intensity change cannot move it.
        /// </summary>
        private static void Breathe(RealizedNote[] realized, PhraseMark[] phrases, PerformancePlan plan, int response)
        {
            // Expression is an int and response at most 1000, so the amount fits a long.
            long amount = (long)((System.Numerics.BigInteger)plan.Expression * response / 100);
            if (amount <= 0) return;
            var started = new Dictionary<int, HashSet<int>>();
            // realized is in written order (tick, then pitch), so the first onset per phrase comes first.
            int i = 0;
            while (i < realized.Length)
            {
                int end = i + 1;
                while (end < realized.Length && realized[end].Tick == realized[i].Tick) end++;
                long tick = realized[i].Tick;
                int winner = FindWinningPhrase(phrases, tick);
                if (winner >= 0)
                {
                    for (int a = i; a < end; a++)
                    {
                        Timbre timbre = realized[a].Timbre;
                        if (timbre != Timbre.Strings && timbre != Timbre.Horn) continue;
                        int voice = realized[a].Voice;
                        HashSet<int>? seen;
                        if (!started.TryGetValue(voice, out seen)) { seen = new HashSet<int>(); started[voice] = seen; }
                        if (!seen.Add(winner)) continue;
                        // A new phrase for this voice: every note of the voice at this onset breathes.
                        for (int c = i; c < end; c++)
                            if (realized[c].Voice == voice) realized[c].BreathPerMille = amount;
                        // The silence goes before the voice's earliest attack from here on: a lead
                        // delay at this onset can let a note written later speak sooner.
                        long anchor = long.MaxValue;
                        for (int c = i; c < realized.Length; c++)
                            if (realized[c].Voice == voice && realized[c].StartSample < anchor) anchor = realized[c].StartSample;
                        int liftMs = timbre == Timbre.Horn ? HouseStyle.BreathLiftMsHornAtExpression100
                            : HouseStyle.BreathLiftMsStringsAtExpression100;
                        // A lift below one sample still ends an overlapping tail at the onset.
                        System.Numerics.BigInteger lift = (System.Numerics.BigInteger)amount * plan.SampleRate * liftMs / 1000 / 1000;
                        System.Numerics.BigInteger cut = anchor - lift;
                        // Earlier notes of the voice, chosen by written tick so a rolled chord
                        // cannot cut its own first tone.
                        for (int p = 0; p < i; p++)
                        {
                            if (realized[p].Voice != voice) continue;
                            // The bow may have carried a note to the entrance or past it. It cannot
                            // stop before a phrase that has already begun, so it does not sound into
                            // it: the section has breathed, and the late note is left silent.
                            if (realized[p].StartSample >= anchor)
                            {
                                realized[p].EndSample = realized[p].StartSample;
                                realized[p].DecayEndSample = realized[p].StartSample;
                                realized[p].BowEndSample = realized[p].StartSample;
                                continue;
                            }
                            long floor = realized[p].StartSample + 1;
                            long newEnd = cut < floor ? floor : (long)cut;
                            if (newEnd >= realized[p].EndSample) continue;
                            realized[p].EndSample = newEnd;
                            realized[p].DecayEndSample = newEnd;
                            // The bow cannot reverse later than the breath cut stops the note.
                            if (realized[p].BowEndSample > newEnd) realized[p].BowEndSample = newEnd;
                        }
                    }
                }
                i = end;
            }
        }

        /// <summary>
        /// The breath lift again, against the attacks a bar-line join actually left. The join clamps
        /// pending notes to the bar and the bow re-spacing pushes them late, so the lift the fresh
        /// reading cut can be undone; this re-cuts it on the joined schedule. A phrase the voice
        /// already breathed before the bar is no new entrance, so a return to an outer phrase after an
        /// inner one is left alone. A held note keeps the end the join spliced for it: it cannot be
        /// cut below its click-free release, so the entrance waits out that release plus the lift.
        /// The whole onset re-times with the entrance so the melody still leads: the breathing voice's
        /// entrance and following notes move to keep the bow's spacing, a lower-priority breathing
        /// voice at the onset waits with its whole pending spacing, and lower-priority struck voices
        /// there move with their lead spacing preserved (the conductor re-settles piano damping after
        /// the move). Higher-priority voices and notes that already sounded never move. Returns false
        /// when the delay would push a note past the end of 64-bit time.
        /// </summary>
        internal static bool BreatheJoined(List<ScheduledNote> kept, PhraseMark[] phrases, Voice[] voices, PerformancePlan plan, int response, long barAt,
            ScheduledNote[] before, Dictionary<int, HashSet<int>>? carry = null)
        {
            long amount = (long)((System.Numerics.BigInteger)plan.Expression * response / 100);
            var order = new List<int>(kept.Count);
            for (int k = 0; k < kept.Count; k++) order.Add(k);
            // Written order (tick, pitch, voice, index), as the breath reads the page.
            order.Sort(delegate (int a, int b)
            {
                ScheduledNote na = kept[a], nb = kept[b];
                int cmp = na.Tick.CompareTo(nb.Tick);
                if (cmp != 0) return cmp;
                cmp = na.Pitch.CompareTo(nb.Pitch);
                if (cmp != 0) return cmp;
                cmp = na.Voice.CompareTo(nb.Voice);
                return cmp != 0 ? cmp : na.Index.CompareTo(nb.Index);
            });
            // The phrases each breathing voice already breathed before the bar: a return to one is no
            // new entrance. Seed from the attacks that actually sounded before the bar, not the written
            // page — an entrance the bow still held pending has not breathed yet, and the join clamps it
            // to the bar, where its lift must still open.
            // A phrase an earlier join's dropped entrance sounded is no longer in the schedule; the
            // carry remembers it so a later return to it is still no new entrance.
            var started = new Dictionary<int, HashSet<int>>();
            if (carry != null)
                foreach (KeyValuePair<int, HashSet<int>> voice in carry) started[voice.Key] = new HashSet<int>(voice.Value);
            var breathing = new Dictionary<int, bool>();
            for (int k = 0; k < kept.Count; k++)
                if (kept[k].Timbre == Timbre.Strings || kept[k].Timbre == Timbre.Horn) breathing[kept[k].Voice] = true;
            foreach (int voice in breathing.Keys)
                if (!started.ContainsKey(voice)) started[voice] = new HashSet<int>();
            for (int n = 0; n < before.Length; n++)
            {
                ScheduledNote sounded = before[n];
                if (sounded.Timbre != Timbre.Strings && sounded.Timbre != Timbre.Horn) continue;
                if (sounded.StartSample >= barAt || sounded.EndSample <= sounded.StartSample) continue;
                // Record the history even for a voice this reading excludes, so a later return to it
                // still remembers the phrases it sounded.
                if (!started.TryGetValue(sounded.Voice, out HashSet<int>? seen)) { seen = new HashSet<int>(); started[sounded.Voice] = seen; }
                int winner = FindWinningPhrase(phrases, sounded.Tick);
                if (winner >= 0) seen.Add(winner);
            }
            // Remember the sounded phrases for the next join, before the walk adds this join's onsets.
            if (carry != null)
            {
                carry.Clear();
                foreach (KeyValuePair<int, HashSet<int>> voice in started) carry[voice.Key] = new HashSet<int>(voice.Value);
            }
            // A lift rounded to zero cuts nothing, but the history above is still recorded.
            if (amount <= 0) return true;
            int i = 0;
            while (i < order.Count)
            {
                int end = i + 1;
                while (end < order.Count && kept[order[end]].Tick == kept[order[i]].Tick) end++;
                int winner = FindWinningPhrase(phrases, kept[order[i]].Tick);
                if (winner >= 0)
                {
                    // The breathing voices entering this phrase at this onset, highest priority
                    // first: the melody's entrance re-times the whole onset, lower ranks wait behind.
                    var entering = new List<int>();
                    var listed = new HashSet<int>();
                    for (int a = i; a < end; a++)
                    {
                        ScheduledNote candidate = kept[order[a]];
                        if (candidate.Timbre != Timbre.Strings && candidate.Timbre != Timbre.Horn) continue;
                        if (!listed.Add(candidate.Voice)) continue;
                        if (started.TryGetValue(candidate.Voice, out HashSet<int>? already) && already.Contains(winner)) continue;
                        entering.Add(candidate.Voice);
                    }
                    entering.Sort(delegate (int x, int y)
                    {
                        int cmp = voices[y].Priority.CompareTo(voices[x].Priority);
                        return cmp != 0 ? cmp : x.CompareTo(y);
                    });
                    foreach (int voice in entering)
                    {
                        HashSet<int>? seen;
                        if (!started.TryGetValue(voice, out seen)) { seen = new HashSet<int>(); started[voice] = seen; }
                        seen.Add(winner);
                        // The fresh reading puts the swell on the voice's first onset inside the
                        // phrase, but the join can drop that onset (a voice entering at the bar whose
                        // first written note precedes it was never in the old reading). Give the
                        // entrance its bow bite / breath bloom here, on the attacks the join left.
                        for (int a = i; a < end; a++)
                        {
                            int at = order[a];
                            if (kept[at].Voice != voice) continue;
                            ScheduledNote breathe = kept[at];
                            breathe.BreathPerMille = amount;
                            kept[at] = breathe;
                        }
                        Timbre timbre = Timbre.Strings;
                        for (int a = i; a < end; a++)
                            if (kept[order[a]].Voice == voice) { timbre = kept[order[a]].Timbre; break; }
                        long anchor = long.MaxValue;
                        for (int c = i; c < order.Count; c++)
                            if (kept[order[c]].Voice == voice && kept[order[c]].StartSample < anchor) anchor = kept[order[c]].StartSample;
                        int liftMs = timbre == Timbre.Horn ? HouseStyle.BreathLiftMsHornAtExpression100
                            : HouseStyle.BreathLiftMsStringsAtExpression100;
                        System.Numerics.BigInteger lift = (System.Numerics.BigInteger)amount * plan.SampleRate * liftMs / 1000 / 1000;
                        // A held note still releasing at the bar cannot stop before its click-free
                        // splice floor. The entrance waits out that release plus the lift, and the
                        // breathing voice's later notes move with it so the bow's spacing holds.
                        long entrance = anchor;
                        for (int p = 0; p < i; p++)
                        {
                            ScheduledNote held = kept[order[p]];
                            if (held.Voice != voice || held.StartSample >= barAt || held.EndSample <= held.StartSample) continue;
                            System.Numerics.BigInteger wait = (System.Numerics.BigInteger)held.EndSample + lift;
                            long until = wait > long.MaxValue ? long.MaxValue : (long)wait;
                            if (until > entrance) entrance = until;
                        }
                        if (entrance > anchor)
                        {
                            long delta = entrance - anchor;
                            for (int c = i; c < order.Count; c++)
                            {
                                int at = order[c];
                                ScheduledNote move = kept[at];
                                // Only the breathing voice's pending notes move; a note that already
                                // sounded keeps its attack (the lead can place it in this suffix).
                                if (move.Voice != voice || move.StartSample < barAt) continue;
                                if (!MoveBy(ref move, delta)) return false;
                                kept[at] = move;
                            }
                            // The whole onset re-times so the melody still leads: every lower-priority
                            // voice sharing this written onset waits behind the entrance. A breathing
                            // follower moves its whole pending spacing (the bow/breath holds together);
                            // a struck follower moves only this onset — the conductor re-settles piano
                            // damping at the moved attacks afterwards.
                            var followers = new List<int>();
                            var followerSeen = new HashSet<int>();
                            for (int c = i; c < end; c++)
                            {
                                ScheduledNote share = kept[order[c]];
                                if (share.Voice == voice || share.StartSample < barAt) continue;
                                if (voices[share.Voice].Priority >= voices[voice].Priority) continue;
                                if (followerSeen.Add(share.Voice)) followers.Add(share.Voice);
                            }
                            followers.Sort();
                            foreach (int follower in followers)
                            {
                                bool breathes = false;
                                for (int c = i; c < end; c++)
                                    if (kept[order[c]].Voice == follower)
                                    {
                                        Timbre t = kept[order[c]].Timbre;
                                        breathes = t == Timbre.Strings || t == Timbre.Horn;
                                        break;
                                    }
                                for (int c = i; c < order.Count; c++)
                                {
                                    int at = order[c];
                                    ScheduledNote move = kept[at];
                                    if (move.Voice != follower || move.StartSample < barAt) continue;
                                    if (!breathes && move.Tick != kept[order[i]].Tick) continue;
                                    if (!MoveBy(ref move, delta)) return false;
                                    kept[at] = move;
                                }
                            }
                            anchor = entrance;
                        }
                        System.Numerics.BigInteger cut = anchor - lift;
                        for (int p = 0; p < i; p++)
                        {
                            ScheduledNote prev = kept[order[p]];
                            if (prev.Voice != voice || prev.StartSample < barAt) continue;
                            if (prev.StartSample >= anchor)
                            {
                                prev.EndSample = prev.StartSample;
                                prev.DecayEndSample = prev.StartSample;
                                prev.UndampedEndSample = prev.StartSample;
                                prev.BowEndSample = prev.StartSample;
                                kept[order[p]] = prev;
                                continue;
                            }
                            long floor = prev.StartSample + 1;
                            long newEnd = cut < floor ? floor : (long)cut;
                            if (newEnd >= prev.EndSample) continue;
                            prev.EndSample = newEnd;
                            prev.DecayEndSample = newEnd;
                            prev.UndampedEndSample = newEnd;
                            // The bow cannot reverse later than the breath cut stops the note.
                            if (prev.BowEndSample > newEnd) prev.BowEndSample = newEnd;
                            kept[order[p]] = prev;
                        }
                    }
                }
                i = end;
            }
            return true;
        }

        /// <summary>A sum that saturates at the end of 64-bit time, like a ring tail, instead of overflowing.</summary>
        private static long Add(long a, long b)
        {
            return a > long.MaxValue - b ? long.MaxValue : a + b;
        }

        /// <summary>
        /// Moves a pending note by a breath entrance's delay, all its times together (the bow changes
        /// ride with the note). False when the move would push a time past the end of 64-bit time.
        /// </summary>
        private static bool MoveBy(ref ScheduledNote note, long delta)
        {
            if (note.EndSample > long.MaxValue - delta || note.DecayEndSample > long.MaxValue - delta
                || note.UndampedEndSample > long.MaxValue - delta)
                return false;
            note.StartSample += delta;
            note.EndSample += delta;
            note.DecayEndSample += delta;
            note.UndampedEndSample += delta;
            note.BowEndSample = Add(note.BowEndSample, delta);
            // Bow changes are not slid with the note: a breath move changes where the bow really is,
            // so the conductor recomputes them from the seeded bow clock on the final attacks.
            return true;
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

        internal static int FindWinningTempo(TempoMark[] tempos, long tick)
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

        internal static int TempoPerMilleAt(TempoMark[] tempos, long tick)
        {
            return TempoPerMilleOf(tempos, FindWinningTempo(tempos, tick), tick);
        }

        /// <summary>
        /// The global tempo scale at a tick. With no ramp it is <see cref="PerformancePlan.TempoPerMille"/>
        /// everywhere. During a conductor's one-bar ramp it holds the old scale before the landing
        /// bar, eases from old to new across that bar, and settles at the new scale after it, so a
        /// speed change accelerates or ritards rather than jumping.
        /// </summary>
        private static int TempoScaleAt(PerformancePlan plan, long tick)
        {
            if (plan.TempoRampFrom > 0)
            {
                if (tick < plan.TempoRampStart) return plan.TempoRampFrom;
                if (tick < plan.TempoRampEnd)
                {
                    long span = plan.TempoRampEnd - plan.TempoRampStart;
                    if (span < 1) span = 1;
                    long value = plan.TempoRampFrom + ((long)plan.TempoPerMille - plan.TempoRampFrom) * (tick - plan.TempoRampStart) / span;
                    return value < 1 ? 1 : (int)value;
                }
            }
            return plan.TempoPerMille;
        }

        /// <summary>The tempo at <paramref name="tick"/> under the mark that wins there (-1 for none).</summary>
        internal static int TempoPerMilleOf(TempoMark[] tempos, int winner, long tick)
        {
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

        // Every tick where a phrase starts or ends, in order, once each.
        private static long[] PhraseEdges(PhraseMark[] phrases)
        {
            var edges = new List<long>(phrases.Length * 2);
            foreach (PhraseMark p in phrases)
            {
                if (p == null) continue;
                edges.Add(p.Start);
                edges.Add(p.End);
            }
            edges.Sort();
            var distinct = new List<long>(edges.Count);
            foreach (long e in edges) if (distinct.Count == 0 || distinct[distinct.Count - 1] != e) distinct.Add(e);
            return distinct.ToArray();
        }

        private static long StretchOf(PhraseMark[] phrases, int winner, int[] gain, int response, int expression, long tick)
        {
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
