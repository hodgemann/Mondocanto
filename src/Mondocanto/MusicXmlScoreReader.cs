// Copyright 2026 🪿 MAXIMUM GOOSE LABORATORY
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Mondocanto
{
    /// <summary>
    /// Reads a MusicXML score (uncompressed .musicxml/.xml or compressed .mxl) onto a score. The
    /// XML layer (<see cref="MusicXmlParser"/>) and the mapping are separate, and the conventions
    /// every format shares live in <see cref="ScoreMapping"/>, so MusicXML and MIDI read the same
    /// page the same way.
    ///
    /// Each part's divisions are normalized to one ticks-per-quarter for the whole score (the least
    /// common multiple, so every duration converts exactly). One voice per part, or one per
    /// part-and-voice where a part splits; the timbre comes from the part's midi-instrument through
    /// the General MIDI map (piano without one), the percussion channel reads as bells, and every
    /// voice enters at level 0 with priority 0 and an automatic hand. Notes map pitch, duration and
    /// velocity; ties merge into one note, chords share an onset, grace and unpitched notes are
    /// skipped with a diagnostic. Articulations read staccato, accent, tenuto and legato; a note
    /// under a slur is legato. Slurs become phrase marks — the breath and rubato MIDI could not
    /// carry — and dynamics and wedges become phrase dynamics. Pedal maps through the shared
    /// windows, tempo through the shared per-mille spans, and the first time signature is the meter
    /// in quarters per bar (6/8 bars at three). A transposing part sounds at concert pitch.
    /// Malformed input is reported, never thrown; a damaged part keeps what it read.
    /// </summary>
    public sealed class MusicXmlScoreReader : IScoreReader
    {
        public Score Read(Stream input, IList<string> issues)
        {
            if (input == null) throw new ArgumentNullException(nameof(input));
            if (issues == null) throw new ArgumentNullException(nameof(issues));
            byte[] bytes;
            using (var buffer = new MemoryStream())
            {
                input.CopyTo(buffer);
                bytes = buffer.ToArray();
            }
            MusicXmlFileData file = MusicXmlParser.Parse(bytes, issues);
            return Map(file, issues);
        }

        private sealed class VoiceBuild
        {
            public string Label = "1";
            public string? InstrumentId;
            public List<ScoreNote> Notes = new List<ScoreNote>();
            public List<PhraseMark> Slurs = new List<PhraseMark>();
            public List<(long Tick, int PerMille)> Dynamics = new List<(long Tick, int PerMille)>();
            public List<(long Tick, string Type, string Number)> Wedges = new List<(long Tick, string Type, string Number)>();
            public List<(long Tick, bool Down)> Pedal = new List<(long Tick, bool Down)>();
            public Dictionary<int, ScoreNote> OpenTies = new Dictionary<int, ScoreNote>();
            public Dictionary<string, long> SlurStart = new Dictionary<string, long>(StringComparer.Ordinal);
            public HashSet<string> OpenSlurs = new HashSet<string>(StringComparer.Ordinal);
            public long End;
        }

        private sealed class PartBuild
        {
            public string Id = "";
            public MusicXmlPartInfo? Info;
            public Dictionary<string, VoiceBuild> Voices = new Dictionary<string, VoiceBuild>(StringComparer.Ordinal);
            public List<(long Tick, MusicXmlDirectionEvent Dir)> Directions = new List<(long Tick, MusicXmlDirectionEvent Dir)>();
            public List<(long Tick, MusicXmlHarmonyEvent Harmony)> Harmonies = new List<(long Tick, MusicXmlHarmonyEvent Harmony)>();
            /// <summary>The part's written end: its last measure's bar line, rest-only tail included.</summary>
            public long End;
        }

        private static Score Map(MusicXmlFileData file, IList<string> issues)
        {
            var score = new Score { Id = "musicxml", BeatsPerBar = 4, TempoBpm = 120, Title = file.Title };
            int target = TargetDivisions(file, issues);
            var tempoEvents = new List<(long Tick, int Part, int Index, int Bpm)>();
            bool meterFound = false;
            var parts = new List<PartBuild>();

            for (int p = 0; p < file.Parts.Count; p++)
            {
                MusicXmlPartData part = file.Parts[p];
                var build = new PartBuild
                {
                    Id = string.IsNullOrWhiteSpace(part.Id) ? "P" + (p + 1) : part.Id,
                    Info = file.PartInfos.FirstOrDefault(i => i.Id == part.Id),
                };
                parts.Add(build);
                WalkPart(part, build, target, tempoEvents, p, ref meterFound, score, issues);
            }

            // One voice per part-and-voice that carries notes, in part order then voice number.
            var voices = new List<Voice>();
            var noteList = new List<ScoreNote>();
            var ordered = new List<(PartBuild Part, VoiceBuild Voice)>();
            long lengthTicks = 0;
            var usedIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (PartBuild part in parts)
            {
                bool single = part.Voices.Values.Count(v => v.Notes.Count > 0) == 1;
                foreach (VoiceBuild vb in part.Voices.Values.OrderBy(v => v.Label, VoiceLabelOrder.Instance))
                {
                    if (vb.Notes.Count == 0) continue;
                    int index = voices.Count;
                    string id = single ? part.Id : part.Id + "-v" + vb.Label;
                    string uniqueId = id;
                    for (int suffix = 2; usedIds.Contains(uniqueId); suffix++) uniqueId = id + "-" + suffix;
                    usedIds.Add(uniqueId);
                    voices.Add(new Voice { Id = uniqueId, Timbre = TimbreOf(part.Info, vb), EnterAtLevel = 0, Priority = 0, Hand = PianoHand.Auto });
                    ordered.Add((part, vb));
                    vb.Notes.Sort(delegate (ScoreNote a, ScoreNote b)
                    {
                        int cmp = a.Start.CompareTo(b.Start);
                        return cmp != 0 ? cmp : a.Pitch.CompareTo(b.Pitch);
                    });
                    foreach (ScoreNote note in vb.Notes)
                    {
                        note.Voice = index;
                        noteList.Add(note);
                        if (note.Start + note.Duration > lengthTicks) lengthTicks = note.Start + note.Duration;
                    }
                }
            }

            // Distribute each part's dynamics, wedges and pedal to the voices they name (all when none).
            foreach ((PartBuild part, VoiceBuild vb) in ordered)
            {
                foreach ((long tick, MusicXmlDirectionEvent dir) in part.Directions)
                {
                    if (dir.Voice != null && dir.Voice != vb.Label) continue;
                    foreach (MusicXmlDirectionType type in dir.Types)
                    {
                        if (type.Kind == "dynamics")
                        {
                            if (DynamicPerMille(type.Name, out int perMille)) vb.Dynamics.Add((tick, perMille));
                            else if (IsAccentDynamic(type.Name)) ApplyAccent(vb, tick);
                        }
                        else if (type.Kind == "wedge") vb.Wedges.Add((tick, type.Name, type.Number));
                        else if (type.Kind == "pedal")
                        {
                            if (type.Name == "start") vb.Pedal.Add((tick, true));
                            else if (type.Name == "stop") vb.Pedal.Add((tick, false));
                            else if (type.Name == "change") { vb.Pedal.Add((tick, false)); vb.Pedal.Add((tick, true)); }
                        }
                    }
                }
            }

            // Phrase marks: the dynamics contour and the slur spans merged into one partition per
            // voice, so a slur never erases the level written under it.
            var phrases = new List<PhraseMark>();
            foreach ((PartBuild part, VoiceBuild vb) in ordered)
                AddVoicePhrases(part.Id, vb, phrases, issues);

            // Pedal windows for each piano voice; sustain on a non-piano voice is reported.
            var pedals = new List<PedalMark>();
            for (int v = 0; v < ordered.Count; v++)
            {
                VoiceBuild vb = ordered[v].Voice;
                if (vb.Pedal.Count == 0) continue;
                if (voices[v].Timbre == Timbre.Piano)
                    pedals.AddRange(ScoreMapping.PedalWindows(vb.Pedal.OrderBy(p => p.Tick).ToList(), v, lengthTicks));
                else
                    issues.Add("musicxml: pedal on voice '" + voices[v].Id + "' is not read: only piano voices pedal");
            }

            // Tempo across every part in tick order, the last at a shared tick winning.
            tempoEvents.Sort(delegate ((long Tick, int Part, int Index, int Bpm) a, (long Tick, int Part, int Index, int Bpm) b)
            {
                int cmp = a.Tick.CompareTo(b.Tick);
                if (cmp != 0) return cmp;
                cmp = a.Part.CompareTo(b.Part);
                if (cmp != 0) return cmp;
                return a.Index.CompareTo(b.Index);
            });
            var tempos = new List<(long Tick, int Bpm)>();
            foreach ((long tick, int _, int _, int bpm) in tempoEvents)
            {
                if (tempos.Count > 0 && tempos[tempos.Count - 1].Tick == tick) tempos[tempos.Count - 1] = (tick, bpm);
                else tempos.Add((tick, bpm));
            }
            if (tempos.Count > 0) score.TempoBpm = tempos[0].Bpm;

            // Chord symbols become an accompaniment when the page writes none of its own. It can
            // extend the written length into a rest-only tail, so the tempo marks are settled after
            // it and cover that tail too.
            score.Divisions = target;
            AddHarmonyAccompaniment(parts, ordered, voices, noteList, usedIds, score, ref lengthTicks, issues);

            long soundingEnd = lengthTicks;
            foreach (PedalMark pedal in pedals)
                if (pedal.End > soundingEnd) soundingEnd = pedal.End;
            score.TempoMarks = ScoreMapping.TempoMarks(tempos, soundingEnd, issues);

            score.Voices = voices.ToArray();
            score.Notes = noteList.ToArray();
            score.Phrases = phrases.ToArray();
            score.Pedals = pedals.ToArray();
            score.LengthTicks = lengthTicks;
            if (noteList.Count == 0) issues.Add("musicxml: no notes found in the score");
            return score;
        }

        // The tempo at or above which the accompaniment comps — bass and chord on the beats — rather
        // than holding sustained block chords. A lively score articulates the harmony; a slow one
        // blends it. The meter shapes the comping (bass on the downbeat and the half-bar of an even
        // meter of four or more quarters, chord on the other beats).
        private const int CompingTempoBpm = 100;

        /// <summary>
        /// Reads the chord symbols as an accompaniment voice when the page writes no accompaniment of
        /// its own. A part writing chords already realizes the harmony, so generating over it would
        /// double; the written notes carry it instead. Each symbol sounds from its onset to the next
        /// symbol (or the written end), voiced from its kind, root-alter, degrees, bass and inversion.
        /// A kind that cannot be voiced is reported, never dropped silently. The voice sits below the
        /// melody's priority so the tune still leads, and the performer's roll, voicing and hands take
        /// it as any voice.
        /// </summary>
        private static void AddHarmonyAccompaniment(List<PartBuild> parts, List<(PartBuild Part, VoiceBuild Voice)> ordered,
            List<Voice> voices, List<ScoreNote> noteList, HashSet<string> usedIds, Score score, ref long lengthTicks, IList<string> issues)
        {
            // The written measure end across the parts, rest-only tails included: a chord past it is
            // malformed, and the last chord fills up to it rather than being cut to the last note.
            long measureEnd = lengthTicks;
            foreach (PartBuild part in parts) if (part.End > measureEnd) measureEnd = part.End;

            var harmonies = new List<(long Tick, int PartIndex, MusicXmlHarmonyEvent H, PartBuild Part)>();
            for (int p = 0; p < parts.Count; p++)
                foreach ((long tick, MusicXmlHarmonyEvent h) in parts[p].Harmonies)
                {
                    if (tick > measureEnd)
                    {
                        issues.Add("musicxml: chord at tick " + tick + " is past the written end; it is not voiced");
                        continue;
                    }
                    harmonies.Add((tick, p, h, parts[p]));
                }
            if (harmonies.Count == 0) return;
            // Stable order by tick then part, one chord per tick: two parts carrying the same symbol
            // are one harmony, not a doubled block on top of itself.
            var unique = new List<(long Tick, int PartIndex, MusicXmlHarmonyEvent H, PartBuild Part)>();
            foreach (var x in harmonies.OrderBy(x => x.Tick).ThenBy(x => x.PartIndex))
            {
                if (unique.Count > 0 && unique[unique.Count - 1].Tick == x.Tick)
                {
                    issues.Add("musicxml: chord symbols at tick " + x.Tick + " in several parts; read once");
                    continue;
                }
                unique.Add(x);
            }
            harmonies = unique;

            // A written accompaniment: any voice writing simultaneous notes (a chord). It already
            // realizes the harmony, so the symbols are not voiced over it.
            foreach ((PartBuild part, VoiceBuild vb) in ordered)
            {
                var onsets = new HashSet<long>();
                foreach (ScoreNote n in vb.Notes)
                    if (!onsets.Add(n.Start))
                    {
                        issues.Add("musicxml: chord symbols not realized as an accompaniment: the score writes its own");
                        return;
                    }
            }

            int divisions = score.Divisions;
            int beatsPerBar = score.BeatsPerBar;
            long barTicks = (long)divisions * beatsPerBar;
            bool comping = score.TempoBpm >= CompingTempoBpm;
            long eighth = Math.Max(1, divisions / 2);
            int voiceIndex = voices.Count;
            var generated = new List<ScoreNote>();
            int voiced = 0;
            long endMost = lengthTicks;

            void Add(int pitch, long start, long dur, int velocity)
            {
                if (dur < 1) dur = 1;
                if (pitch < 0 || pitch > 127) return;
                generated.Add(new ScoreNote { Voice = voiceIndex, Pitch = pitch, Start = start, Duration = dur, Velocity = velocity });
                if (start + dur > endMost) endMost = start + dur;
            }

            for (int i = 0; i < harmonies.Count; i++)
            {
                long start = harmonies[i].Tick;
                long end = i + 1 < harmonies.Count ? harmonies[i + 1].Tick : measureEnd;
                if (end <= start) end = start + divisions;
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
                // The Neapolitan sixth sounds in first inversion (its third in the bass) unless the
                // notation writes its own bass or inversion.
                int inversion = h.Inversion;
                if (!h.HasInversion && !h.HasBass && h.Kind == "Neapolitan") inversion = 1;
                int bassPc = rootPc;
                if (h.HasBass && HarmonyVoicing.StepSemitone(h.BassStep) >= 0)
                    bassPc = Mod12(HarmonyVoicing.StepSemitone(h.BassStep) + h.BassAlter);
                else if (inversion > 0)
                {
                    // An inversion counts chord tones (third, fifth, seventh…), not sorted intervals.
                    if (inversion >= chordTones.Length)
                        issues.Add("musicxml: inversion " + inversion + " at tick " + start + " is past the chord's tones; read as root position");
                    else
                        bassPc = Mod12(rootPc + chordTones[inversion]);
                }
                int bassMidi = 36 + bassPc;
                int rootMidi = 48 + rootPc;
                var chord = new List<int>(intervals.Length);
                foreach (int iv in intervals)
                {
                    int pitch = rootMidi + iv;
                    if (pitch < 0 || pitch > 127)
                    {
                        issues.Add("musicxml: chord tone " + pitch + " at tick " + start + " is outside the MIDI range; it is skipped");
                        continue;
                    }
                    chord.Add(pitch);
                }
                voiced++;

                // A slow score blends; a symbol shorter than two beats is one block at any tempo,
                // so a brief change is not thinned to a lone bass strike.
                if (!comping || end - start < 2 * divisions)
                {
                    long dur = end - start;
                    Add(bassMidi, start, dur, 80);
                    foreach (int p in chord) Add(p, start, dur, 80);
                    continue;
                }
                // A pickup off the beat grid still sounds its chord at the onset.
                if (start % divisions != 0)
                    foreach (int p in chord) Add(p, start, Math.Min(eighth, end - start), 75);
                long firstBar = start / barTicks * barTicks;
                for (long bar = firstBar; bar < end; bar += barTicks)
                {
                    for (int k = 0; k < beatsPerBar; k++)
                    {
                        long tick = bar + (long)k * divisions;
                        if (tick < start || tick >= end) continue;
                        bool bassBeat = k == 0 || (beatsPerBar >= 4 && beatsPerBar % 2 == 0 && k == beatsPerBar / 2);
                        long dur = Math.Min(eighth, end - tick);
                        if (bassBeat) Add(bassMidi, tick, dur, 80);
                        else foreach (int p in chord) Add(p, tick, dur, 75);
                    }
                }
            }

            if (voiced == 0) return;
            string id = "harmony";
            string uniqueId = id;
            for (int suffix = 2; usedIds.Contains(uniqueId); suffix++) uniqueId = id + "-" + suffix;
            usedIds.Add(uniqueId);
            voices.Add(new Voice { Id = uniqueId, Timbre = TimbreOf(harmonies[0].Part.Info, new VoiceBuild()), EnterAtLevel = 0, Priority = -1, Hand = PianoHand.Auto });
            generated.Sort(delegate (ScoreNote a, ScoreNote b)
            {
                int cmp = a.Start.CompareTo(b.Start);
                return cmp != 0 ? cmp : a.Pitch.CompareTo(b.Pitch);
            });
            noteList.AddRange(generated);
            if (endMost > lengthTicks) lengthTicks = endMost;
            issues.Add("musicxml: read " + voiced + " chord symbols as a " + (comping ? "comping" : "sustained") + " accompaniment");
        }

        private static int Mod12(int semitones)
        {
            int m = semitones % 12;
            return m < 0 ? m + 12 : m;
        }

        private static void WalkPart(MusicXmlPartData part, PartBuild build, int target,
            List<(long Tick, int Part, int Index, int Bpm)> tempoEvents, int partIndex,
            ref bool meterFound, Score score, IList<string> issues)
        {
            int currentDiv = 0;
            bool declaredDivisions = false;
            long cursor = 0;
            long chordOnset = 0;
            int eventIndex = 0;
            int currentBeats = 4, currentBeatType = 4;
            long currentTranspose = 0;
            long measureStart = 0;
            bool inMeasure = false;

            // Durations are decimal in MusicXML; convert to whole ticks, rounding when the part's
            // divisions do not divide the score's exactly.
            long Convert(double raw, int partDiv)
            {
                if (raw == 0) return 0;
                if (partDiv <= 0) partDiv = 1;
                double scaled = target % partDiv == 0 ? raw * (target / partDiv) : raw * target / partDiv;
                double rounded = Math.Round(scaled, MidpointRounding.AwayFromZero);
                if (rounded > long.MaxValue || rounded < long.MinValue)
                {
                    issues.Add("musicxml: part '" + build.Id + "' has a duration that overflows 64-bit ticks");
                    return 0;
                }
                return (long)rounded;
            }

            long MeasureWidth()
            {
                if (currentDiv <= 0 || currentBeatType <= 0 || currentBeats <= 0) return 0;
                // The cursor is in normalized ticks, so the bar width is quarters times the score's
                // ticks-per-quarter, not the part's local divisions (which may differ mid-part).
                return (long)target * 4 * currentBeats / currentBeatType;
            }

            foreach (MusicXmlEvent ev in part.Events)
            {
                int index = eventIndex++;
                switch (ev)
                {
                    case MusicXmlDivisionsEvent d:
                        if (d.Value > 0) { currentDiv = d.Value; declaredDivisions = true; }
                        else
                        {
                            issues.Add("musicxml: part '" + build.Id + "' declares divisions " + d.Value + "; it must be positive");
                            if (currentDiv == 0) currentDiv = 1;
                        }
                        break;
                    case MusicXmlTimeEvent t:
                        if (t.Beats > 0 && t.BeatType > 0) { currentBeats = t.Beats; currentBeatType = t.BeatType; }
                        if (!meterFound)
                        {
                            meterFound = true;
                            if (t.Beats > 0)
                            {
                                // The bar grid is quarters per bar: 6/8 bars at three quarters, not six.
                                score.BeatsPerBar = QuartersPerBar(t.Beats, t.BeatType, out bool exact);
                                if (!exact)
                                    issues.Add("musicxml: part '" + build.Id + "' has a " + t.Beats + "/" + t.BeatType
                                        + " meter that is not a whole number of quarters; bar lines rounded to " + score.BeatsPerBar);
                            }
                            else issues.Add("musicxml: part '" + build.Id + "' declares a time signature with a zero numerator");
                        }
                        break;
                    case MusicXmlTransposeEvent tr:
                        currentTranspose = tr.Semitones;
                        break;
                    case MusicXmlMeasureEvent _:
                        // A measure's last voice may leave the cursor short of the bar line; the
                        // next measure begins on the downbeat, not on the leftover cursor.
                        if (inMeasure) cursor = Math.Max(cursor, SatAdd(measureStart, MeasureWidth()));
                        measureStart = cursor;
                        inMeasure = true;
                        break;
                    case MusicXmlBackupEvent b:
                        cursor -= Convert(b.Duration, currentDiv);
                        if (cursor < 0) { issues.Add("musicxml: part '" + build.Id + "' backups before the start"); cursor = 0; }
                        break;
                    case MusicXmlForwardEvent f:
                        cursor = SatAdd(cursor, Convert(f.Duration, currentDiv));
                        break;
                    case MusicXmlDirectionEvent dir:
                        long tick = SatAdd(cursor, dir.HasOffset ? Convert(dir.Offset, currentDiv) : 0);
                        if (tick < 0) tick = 0;
                        if (dir.HasSoundTempo) AddTempo(tempoEvents, tick, partIndex, index, dir.SoundTempo, build.Id, issues);
                        bool hasMark = false;
                        foreach (MusicXmlDirectionType type in dir.Types)
                        {
                            // An explicit playback tempo wins over a metronome written beside it.
                            if (type.Kind == "metronome" && !dir.HasSoundTempo)
                            {
                                if (type.MetricModulation)
                                    issues.Add("musicxml: part '" + build.Id + "' has a metric-modulation metronome; it is not read");
                                else if (type.HasPerMinute)
                                {
                                    double quarters = NoteTypeQuarters(type.BeatUnit) * DotFactor(type.BeatUnitDots);
                                    if (quarters > 0) AddTempo(tempoEvents, tick, partIndex, index, type.PerMinute * quarters, build.Id, issues);
                                    else issues.Add("musicxml: part '" + build.Id + "' has a metronome with an unknown beat unit '" + type.BeatUnit + "'");
                                }
                            }
                            else if (type.Kind == "dynamics" || type.Kind == "wedge" || type.Kind == "pedal") hasMark = true;
                        }
                        if (hasMark) build.Directions.Add((tick, dir));
                        break;
                    case MusicXmlNoteEvent n:
                        WalkNote(n, build, target, currentDiv, currentTranspose, ref cursor, ref chordOnset, Convert, issues);
                        break;
                    case MusicXmlHarmonyEvent h:
                        long htick = SatAdd(cursor, h.HasOffset ? Convert(h.Offset, currentDiv) : 0);
                        if (htick < 0) htick = 0;
                        build.Harmonies.Add((htick, h));
                        break;
                }
            }
            // The last measure has no successor to snap it, so close it here: the part's written end
            // is its final bar line, including a rest-only tail the notes alone would not reach.
            if (inMeasure) cursor = Math.Max(cursor, SatAdd(measureStart, MeasureWidth()));
            build.End = cursor;
            if (!declaredDivisions && build.Voices.Values.Any(v => v.Notes.Count > 0))
                issues.Add("musicxml: part '" + build.Id + "' declares no divisions; reading its durations as quarters");
        }

        private static void WalkNote(MusicXmlNoteEvent n, PartBuild build, int target, int currentDiv,
            long transpose, ref long cursor, ref long chordOnset, Func<double, int, long> convert, IList<string> issues)
        {
            if (n.Grace)
            {
                issues.Add("musicxml: part '" + build.Id + "' has a grace note; it is skipped");
                return;
            }
            long ticks;
            if (n.HasDuration && n.Duration > 0) ticks = convert(n.Duration, currentDiv);
            else if (n.Type != null)
            {
                double quarters = NoteTypeQuarters(n.Type) * DotFactor(n.Dots);
                ticks = quarters > 0 ? (long)Math.Round(quarters * target, MidpointRounding.AwayFromZero) : 0;
            }
            else ticks = 0;

            if (n.Rest) { cursor = SatAdd(cursor, ticks); return; }
            if (n.Unpitched)
            {
                issues.Add("musicxml: part '" + build.Id + "' has an unpitched note; it is skipped");
                cursor = SatAdd(cursor, ticks);
                return;
            }
            if (n.Pitch < 0) { cursor = SatAdd(cursor, ticks); return; }
            // A transposing part sounds at concert pitch: written plus the chromatic/octave shift.
            long sounding = n.Pitch + transpose;
            if (sounding < 0 || sounding > 127)
            {
                issues.Add("musicxml: part '" + build.Id + "' has pitch " + sounding + " outside the MIDI range; it is skipped");
                cursor = SatAdd(cursor, ticks);
                return;
            }
            int pitch = (int)sounding;
            if (ticks <= 0)
            {
                issues.Add("musicxml: part '" + build.Id + "' has a note with no duration; it is skipped");
                return;
            }

            string label = string.IsNullOrWhiteSpace(n.Voice) ? "1" : n.Voice;
            if (!build.Voices.TryGetValue(label, out VoiceBuild? vb))
            {
                vb = new VoiceBuild { Label = label };
                build.Voices[label] = vb;
            }
            if (vb.InstrumentId == null && n.InstrumentId != null) vb.InstrumentId = n.InstrumentId;

            long onset;
            if (n.Chord) onset = chordOnset;
            else { onset = cursor; chordOnset = cursor; cursor = SatAdd(cursor, ticks); }
            long end = SatAdd(onset, ticks);

            bool tieStop = n.Ties.Contains("stop");
            bool tieStart = n.Ties.Contains("start");
            ScoreNote emitted = null!;
            // A tie continues only the note it is adjacent to; a rest between breaks it.
            bool merged = false;
            if (tieStop && vb.OpenTies.TryGetValue(pitch, out ScoreNote? open))
            {
                if (onset == SatAdd(open.Start, open.Duration))
                {
                    open.Duration = SatAdd(open.Duration, ticks);
                    end = SatAdd(open.Start, open.Duration);
                    emitted = open;
                    if (tieStart) vb.OpenTies[pitch] = open;
                    else vb.OpenTies.Remove(pitch);
                    merged = true;
                }
                else
                {
                    vb.OpenTies.Remove(pitch);
                }
            }
            if (!merged)
            {
                if (tieStop) issues.Add("musicxml: part '" + build.Id + "' has a tie stop that does not continue a sounding note");
                int velocity = n.Velocity >= 0 ? Math.Max(1, Math.Min(127, n.Velocity))
                    : n.Dynamics >= 0 ? Math.Max(1, Math.Min(127, n.Dynamics))
                    : 80;
                emitted = new ScoreNote
                {
                    Pitch = pitch,
                    Start = onset,
                    Duration = ticks,
                    Velocity = velocity,
                    Articulation = ExplicitArticulation(n.Articulations),
                };
                vb.Notes.Add(emitted);
                if (tieStart) vb.OpenTies[pitch] = emitted;
            }

            bool underSlur = vb.OpenSlurs.Count > 0;
            foreach (MusicXmlSlur slur in n.Slurs)
            {
                if (slur.Type == "start")
                {
                    vb.SlurStart[slur.Number] = onset;
                    vb.OpenSlurs.Add(slur.Number);
                    underSlur = true;
                }
                else if (slur.Type == "stop")
                {
                    if (vb.SlurStart.TryGetValue(slur.Number, out long start))
                    {
                        if (end > start) vb.Slurs.Add(new PhraseMark { Start = start, End = end });
                        vb.SlurStart.Remove(slur.Number);
                    }
                    else issues.Add("musicxml: part '" + build.Id + "' has a slur stop without a start");
                    vb.OpenSlurs.Remove(slur.Number);
                    underSlur = true;
                }
                else if (slur.Type == "continue") underSlur = true;
            }
            if (emitted.Articulation == Articulation.Sustain && underSlur) emitted.Articulation = Articulation.Legato;
            if (end > vb.End) vb.End = end;
        }

        private static void AddTempo(List<(long Tick, int Part, int Index, int Bpm)> tempoEvents,
            long tick, int part, int index, double quartersPerMinute, string partId, IList<string> issues)
        {
            int bpm = (int)Math.Round(quartersPerMinute, MidpointRounding.AwayFromZero);
            if (bpm <= 0)
            {
                issues.Add("musicxml: part '" + partId + "' declares a tempo of " + quartersPerMinute.ToString(CultureInfo.InvariantCulture) + "; it must be positive");
                return;
            }
            tempoEvents.Add((tick, part, index, bpm));
        }

        private static Timbre TimbreOf(MusicXmlPartInfo? info, VoiceBuild vb)
        {
            if (info == null) return Timbre.Piano;
            MusicXmlInstrumentInfo? inst = null;
            if (vb.InstrumentId != null) inst = info.Instruments.FirstOrDefault(i => i.Id == vb.InstrumentId);
            inst ??= info.Instruments.FirstOrDefault();
            if (inst == null) return Timbre.Piano;
            if (ScoreMapping.IsPercussionChannel(inst.Channel)) return Timbre.Bell;
            return inst.Program >= 0 ? ScoreMapping.TimbreForProgram(inst.Program) : Timbre.Piano;
        }

        private static Articulation ExplicitArticulation(List<string> articulations)
        {
            foreach (string a in articulations)
                if (a == "staccato" || a == "staccatissimo" || a == "spiccato") return Articulation.Staccato;
            foreach (string a in articulations)
                if (a == "accent" || a == "strong-accent" || a == "soft-accent") return Articulation.Accent;
            foreach (string a in articulations)
                if (a == "tenuto") return Articulation.Tenuto;
            foreach (string a in articulations)
                if (a == "detached-legato") return Articulation.Legato;
            return Articulation.Sustain;
        }

        private static bool DynamicPerMille(string name, out int perMille)
        {
            switch (name)
            {
                case "ppp": perMille = 200; return true;
                case "pp": perMille = 400; return true;
                case "p": perMille = 600; return true;
                case "mp": perMille = 800; return true;
                case "mf": perMille = 1000; return true;
                case "f": perMille = 1200; return true;
                case "ff": perMille = 1400; return true;
                case "fff": perMille = 1600; return true;
                case "n": perMille = 0; return true;
                default: perMille = 1000; return false;
            }
        }

        private static bool IsAccentDynamic(string name) =>
            name == "sf" || name == "sfz" || name == "fz" || name == "rf" || name == "rfz" || name == "sffz" || name == "fp";

        private static void ApplyAccent(VoiceBuild vb, long tick)
        {
            foreach (ScoreNote note in vb.Notes)
                if (note.Start == tick && (note.Articulation == Articulation.Sustain || note.Articulation == Articulation.Legato))
                    note.Articulation = Articulation.Accent;
        }

        /// <summary>
        /// The voice's phrase marks: the dynamics contour and the slur spans merged into one
        /// non-overlapping partition of the voice's timeline. Each piece carries the dynamics the
        /// contour writes over it, so a slur can never erase a level written under it; a piece is a
        /// phrase when a slur covers it (the span rubato and breath shape) or its dynamics are not
        /// the identity. A wedge ramps between the written levels, split at any level inside it.
        /// </summary>
        private static void AddVoicePhrases(string partId, VoiceBuild vb, List<PhraseMark> dst, IList<string> issues)
        {
            if (vb.End <= 0) return;

            var wedges = new List<(long Start, long End)>();
            // One open slot per wedge number, so simultaneous hairpins pair with their own stops.
            var openWedges = new Dictionary<string, long>(StringComparer.Ordinal);
            foreach ((long tick, string type, string number) in vb.Wedges.OrderBy(w => w.Tick))
            {
                if (type == "crescendo" || type == "diminuendo")
                {
                    if (openWedges.TryGetValue(number, out long prev)) wedges.Add((prev, tick));
                    openWedges[number] = tick;
                }
                else if (type == "stop")
                {
                    if (openWedges.TryGetValue(number, out long start)) { wedges.Add((start, tick)); openWedges.Remove(number); }
                    else issues.Add("musicxml: a wedge stop without a start");
                }
            }
            foreach (KeyValuePair<string, long> open in openWedges)
            {
                wedges.Add((open.Value, vb.End));
                issues.Add("musicxml: a wedge is never stopped; held to the end");
            }

            var marks = vb.Dynamics.ToList();
            // A hairpin reaches the next written level even when that level is written after its
            // stop (the common notation): hold the target from the stop until the mark arrives.
            foreach ((long s, long e) in wedges)
            {
                int target = -1;
                long targetTick = long.MaxValue;
                foreach ((long mt, int mv) in vb.Dynamics)
                    if (mt >= e && mt < targetTick) { targetTick = mt; target = mv; }
                if (target >= 0 && targetTick > e) marks.Add((e, target));
            }
            marks = marks.OrderBy(d => d.Tick).ToList();
            int BaseLevel(long t)
            {
                int level = 1000;
                foreach ((long tick, int perMille) in marks)
                {
                    if (tick <= t) level = perMille;
                    else break;
                }
                return level;
            }

            // The dynamic contour as flat/ramp segments between written levels and wedge ends.
            var contour = new List<(long Start, long End, int From, int To)>();
            var dynBounds = new SortedSet<long>();
            foreach ((long tick, int _) in marks) if (tick <= vb.End) dynBounds.Add(tick);
            foreach ((long s, long e) in wedges)
            {
                if (s <= vb.End) dynBounds.Add(s);
                dynBounds.Add(Math.Min(e, vb.End));
            }
            if (dynBounds.Count > 0)
            {
                dynBounds.Add(vb.End);
                List<long> db = dynBounds.ToList();
                for (int i = 0; i + 1 < db.Count; i++)
                {
                    long b0 = db[i], b1 = db[i + 1];
                    if (b1 <= b0) continue;
                    int from = BaseLevel(b0);
                    bool inWedge = wedges.Any(w => w.Start <= b0 && b1 <= w.End);
                    contour.Add((b0, b1, from, inWedge ? BaseLevel(b1) : from));
                }
            }

            // The slur spans, closing any unclosed slur at the end.
            var slurs = new List<(long Start, long End)>();
            foreach (PhraseMark slur in vb.Slurs) slurs.Add((slur.Start, slur.End));
            foreach (KeyValuePair<string, long> openSlur in vb.SlurStart)
            {
                if (vb.End > openSlur.Value)
                {
                    slurs.Add((openSlur.Value, vb.End));
                    issues.Add("musicxml: voice '" + partId + "' has a slur that is never stopped; held to the end");
                }
            }
            if (contour.Count == 0 && slurs.Count == 0) return;

            var breaks = new SortedSet<long> { vb.End };
            foreach ((long s, long e, int _, int _) in contour) { breaks.Add(s); breaks.Add(e); }
            foreach ((long s, long e) in slurs)
            {
                if (s <= vb.End) breaks.Add(s);
                if (e <= vb.End) breaks.Add(e);
            }
            List<long> B = breaks.ToList();
            for (int i = 0; i + 1 < B.Count; i++)
            {
                long a = B[i], b = B[i + 1];
                if (b <= a) continue;
                bool inSlur = slurs.Any(s => s.Start <= a && b <= s.End);
                int from = 1000, to = 1000;
                foreach ((long s, long e, int cf, int ct) in contour)
                {
                    if (s <= a && b <= e)
                    {
                        long span = e - s;
                        if (span < 1) span = 1;
                        from = (int)(cf + (long)(ct - cf) * (a - s) / span);
                        to = (int)(cf + (long)(ct - cf) * (b - s) / span);
                        break;
                    }
                }
                if (inSlur || from != 1000 || to != 1000)
                    dst.Add(new PhraseMark { Start = a, End = b, DynamicFromPerMille = from, DynamicToPerMille = to });
            }
        }

        private static double NoteTypeQuarters(string type)
        {
            switch (type)
            {
                case "maxima": return 32;
                case "long": return 16;
                case "breve": return 8;
                case "whole": return 4;
                case "half": return 2;
                case "quarter": return 1;
                case "eighth": return 0.5;
                case "16th": return 0.25;
                case "32nd": return 0.125;
                case "64th": return 0.0625;
                case "128th": return 0.03125;
                case "256th": return 0.015625;
                case "512th": return 0.0078125;
                case "1024th": return 0.00390625;
                default: return 0;
            }
        }

        private static double DotFactor(int dots)
        {
            double factor = 1, add = 0.5;
            for (int i = 0; i < dots; i++) { factor += add; add /= 2; }
            return factor;
        }

        private static int TargetDivisions(MusicXmlFileData file, IList<string> issues)
        {
            var values = new HashSet<int>();
            foreach (MusicXmlPartData part in file.Parts)
                foreach (MusicXmlEvent ev in part.Events)
                    if (ev is MusicXmlDivisionsEvent d && d.Value > 0) values.Add(d.Value);
            if (values.Count == 0)
            {
                issues.Add("musicxml: no divisions declared; reading durations as quarters");
                return 1;
            }
            long lcm = 1;
            bool overflow = false;
            foreach (int v in values)
            {
                try { lcm = checked(lcm / Gcd(lcm, v) * v); }
                catch (OverflowException) { overflow = true; break; }
                if (lcm > int.MaxValue) { overflow = true; break; }
            }
            if (overflow)
            {
                int max = values.Max();
                issues.Add("musicxml: the parts' divisions do not fit one ticks-per-quarter; rounding to " + max);
                return max;
            }
            return (int)lcm;
        }

        /// <summary>
        /// A time signature as the bar's length in quarter notes — the engine's bar grid. 6/8 bars
        /// at three quarters, not six. A meter that is not a whole number of quarters (5/8) rounds
        /// to the nearest quarter and reports exact=false so the caller can say so.
        /// </summary>
        private static int QuartersPerBar(int beats, int beatType, out bool exact)
        {
            if (beatType <= 0) { exact = false; return beats < 1 ? 1 : beats; }
            long quarters = (long)beats * 4;
            exact = quarters % beatType == 0;
            int result = (int)Math.Round((double)quarters / beatType, MidpointRounding.AwayFromZero);
            return result < 1 ? 1 : result;
        }

        /// <summary>
        /// Orders voice labels: integer labels numerically (1, 2, 10), then named labels ordinally,
        /// so a part's voices keep a stable, readable order whatever they are called.
        /// </summary>
        private sealed class VoiceLabelOrder : IComparer<string>
        {
            public static readonly VoiceLabelOrder Instance = new VoiceLabelOrder();
            public int Compare(string? x, string? y)
            {
                x ??= ""; y ??= "";
                bool xn = int.TryParse(x, NumberStyles.Integer, CultureInfo.InvariantCulture, out int xi);
                bool yn = int.TryParse(y, NumberStyles.Integer, CultureInfo.InvariantCulture, out int yi);
                if (xn && yn) return xi.CompareTo(yi);
                if (xn) return -1;
                if (yn) return 1;
                return string.CompareOrdinal(x, y);
            }
        }

        private static long Gcd(long a, long b)
        {
            while (b != 0) { long t = a % b; a = b; b = t; }
            return a;
        }

        private static long SatAdd(long a, long b)
        {
            if (b > 0 && a > long.MaxValue - b) return long.MaxValue;
            if (b < 0 && a < long.MinValue - b) return long.MinValue;
            return a + b;
        }
    }
}