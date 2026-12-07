// Copyright 2026 🪿 MAXIMUM GOOSE LABORATORY
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using System.IO;

namespace Mondocanto
{
    /// <summary>
    /// Reads a Standard MIDI File onto a score. The byte layer (<see cref="MidiParser"/>) and the
    /// mapping are separate: the mapping's conventions live in <see cref="ScoreMapping"/> so the
    /// next format reads the same page the same way.
    ///
    /// Format 0 gives one voice per channel that carries notes; format 1 (and 2) one voice per
    /// track that carries notes, so a tempo-map track gets no voice. Format 2's independent
    /// patterns are read on one shared timeline and reported. The first program change on the
    /// channel the notes sound on names the timbre through the General MIDI map; channel 9 is
    /// the percussion kit and reads as bells; without a program change the voice is piano. Every
    /// voice enters at level 0 with priority 0 and an automatic hand.
    ///
    /// Notes pair each note-on with the oldest unreleased note-on of the same channel and pitch;
    /// a note-on with velocity 0 is a release. MIDI carries no notation, so every note is Sustain
    /// as written. An unreleased note is held to the end of its track and reported. The first
    /// tempo event is the written tempo (120 without one) and later changes become flat per-mille
    /// spans holding to the next change or the sounding end, so a pedal ring keeps the last tempo;
    /// the first complete time signature is the meter in quarters per bar (6/8 bars at three; 4
    /// without one). CC64 is channel
    /// state: it sustains every piano voice sounding on that channel, wherever the controller is
    /// written. MIDI carries no phrase marks, so the score has none. The written length is the
    /// last note's end. Malformed input is reported, never thrown.
    /// </summary>
    public sealed class MidiScoreReader : IScoreReader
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
            MidiFileData file = MidiParser.Parse(bytes, issues);
            return Map(file, issues);
        }

        private static Score Map(MidiFileData file, IList<string> issues)
        {
            var score = new Score { Id = "midi", BeatsPerBar = 4, TempoBpm = 120 };
            if ((file.Division & 0x8000) != 0)
                issues.Add("midi: SMPTE division is not supported; the score needs ticks per quarter");
            else if (file.Division == 0)
                issues.Add("midi: the header declares zero ticks per quarter");
            else
                score.Divisions = file.Division;
            if (file.Format == 2)
                issues.Add("midi: format 2 patterns are independent; reading them on one shared timeline");

            // One group per voice: a channel in format 0, a track otherwise.
            var groups = new List<Group>();
            if (file.Format == 0)
            {
                for (int channel = 0; channel < 16; channel++)
                {
                    var group = new Group { Id = "ch" + (channel + 1), Channel = channel };
                    for (int t = 0; t < file.Tracks.Count; t++)
                    {
                        List<MidiEvent> events = file.Tracks[t].Events;
                        bool contributed = false;
                        for (int i = 0; i < events.Count; i++)
                        {
                            MidiEvent ev = events[i];
                            if (ev.Status < 0x80 || ev.Status >= 0xF0 || (ev.Status & 0x0F) != channel) continue;
                            group.Events.Add((t, i, ev));
                            contributed = true;
                        }
                        if (contributed && file.Tracks[t].EndTick > group.EndTick) group.EndTick = file.Tracks[t].EndTick;
                    }
                    group.Events.Sort(delegate ((int Track, int Index, MidiEvent Ev) a, (int Track, int Index, MidiEvent Ev) b)
                    {
                        int cmp = a.Ev.Tick.CompareTo(b.Ev.Tick);
                        if (cmp != 0) return cmp;
                        cmp = a.Track.CompareTo(b.Track);
                        if (cmp != 0) return cmp;
                        return a.Index.CompareTo(b.Index);
                    });
                    if (group.Events.Count > 0) groups.Add(group);
                }
            }
            else
            {
                for (int t = 0; t < file.Tracks.Count; t++)
                {
                    var group = new Group { Id = "track" + (t + 1), Channel = -1, EndTick = file.Tracks[t].EndTick };
                    List<MidiEvent> events = file.Tracks[t].Events;
                    for (int i = 0; i < events.Count; i++)
                    {
                        MidiEvent ev = events[i];
                        if (ev.Status < 0x80 || ev.Status >= 0xF0) continue;
                        group.Events.Add((t, i, ev));
                        if (group.Channel < 0) group.Channel = ev.Status & 0x0F;
                    }
                    if (group.Events.Count > 0) groups.Add(group);
                }
            }

            // Sustain is channel state, gathered across every track: a controller-only track
            // still pedals the staves of its channel, and one track's channels stay apart.
            var sustainEvents = new List<(long Tick, int Track, int Index, int Channel, bool Down)>();
            for (int t = 0; t < file.Tracks.Count; t++)
            {
                List<MidiEvent> events = file.Tracks[t].Events;
                for (int i = 0; i < events.Count; i++)
                {
                    MidiEvent ev = events[i];
                    if ((ev.Status & 0xF0) == 0xB0 && ev.Data1 == 64)
                        sustainEvents.Add((ev.Tick, t, i, ev.Status & 0x0F, ev.Data2 >= 64));
                }
            }
            sustainEvents.Sort(delegate ((long Tick, int Track, int Index, int Channel, bool Down) a, (long Tick, int Track, int Index, int Channel, bool Down) b)
            {
                int cmp = a.Tick.CompareTo(b.Tick);
                if (cmp != 0) return cmp;
                cmp = a.Track.CompareTo(b.Track);
                if (cmp != 0) return cmp;
                return a.Index.CompareTo(b.Index);
            });
            var sustainByChannel = new Dictionary<int, List<(long Tick, bool Down)>>();
            foreach ((long tick, int _, int _, int channel, bool down) in sustainEvents)
            {
                if (!sustainByChannel.TryGetValue(channel, out List<(long Tick, bool Down)>? list))
                {
                    list = new List<(long Tick, bool Down)>();
                    sustainByChannel[channel] = list;
                }
                list.Add((tick, down));
            }

            // Pair notes and name each voice's timbre. A group that sounds nothing gets no voice.
            var voices = new List<Voice>();
            var notes = new List<ScoreNote>();
            var voiceChannels = new List<SortedSet<int>>();
            long lengthTicks = 0;
            foreach (Group group in groups)
            {
                int noteChannel = -1;
                foreach ((int _, int _, MidiEvent ev) in group.Events)
                {
                    if ((ev.Status & 0xF0) == 0x90 && ev.Data2 > 0) { noteChannel = ev.Status & 0x0F; break; }
                }
                if (noteChannel < 0) noteChannel = group.Channel;
                int program = -1;
                int anyProgram = -1;
                foreach ((int _, int _, MidiEvent ev) in group.Events)
                {
                    if ((ev.Status & 0xF0) != 0xC0) continue;
                    if (anyProgram < 0) anyProgram = ev.Data1;
                    if (program < 0 && (ev.Status & 0x0F) == noteChannel) program = ev.Data1;
                }
                if (program < 0) program = anyProgram;
                Timbre timbre = ScoreMapping.IsPercussionChannel(noteChannel) ? Timbre.Bell
                    : program >= 0 ? ScoreMapping.TimbreForProgram(program) : Timbre.Piano;

                var pending = new Dictionary<(int Channel, int Pitch), Queue<(long Start, int Velocity)>>();
                var groupNotes = new List<(ScoreNote Note, int Channel)>();
                foreach ((int _, int _, MidiEvent ev) in group.Events)
                {
                    int kind = ev.Status & 0xF0;
                    int channel = ev.Status & 0x0F;
                    if (kind == 0x90 && ev.Data2 > 0)
                    {
                        (int, int) key = (channel, ev.Data1);
                        if (!pending.TryGetValue(key, out Queue<(long Start, int Velocity)>? queue))
                        {
                            queue = new Queue<(long Start, int Velocity)>();
                            pending[key] = queue;
                        }
                        queue.Enqueue((ev.Tick, ev.Data2));
                    }
                    else if (kind == 0x80 || (kind == 0x90 && ev.Data2 == 0))
                    {
                        if (pending.TryGetValue((channel, ev.Data1), out Queue<(long Start, int Velocity)>? queue) && queue.Count > 0)
                        {
                            (long start, int velocity) = queue.Dequeue();
                            if (ev.Tick > start)
                                groupNotes.Add((new ScoreNote { Pitch = ev.Data1, Start = start, Duration = ev.Tick - start, Velocity = velocity }, channel));
                            else
                                issues.Add("midi: voice '" + group.Id + "' pitch " + ev.Data1 + " is released on its own attack; dropped");
                        }
                    }
                }
                foreach (KeyValuePair<(int Channel, int Pitch), Queue<(long Start, int Velocity)>> entry in pending)
                {
                    while (entry.Value.Count > 0)
                    {
                        (long start, int velocity) = entry.Value.Dequeue();
                        if (group.EndTick > start)
                        {
                            groupNotes.Add((new ScoreNote { Pitch = entry.Key.Pitch, Start = start, Duration = group.EndTick - start, Velocity = velocity }, entry.Key.Channel));
                            issues.Add("midi: voice '" + group.Id + "' pitch " + entry.Key.Pitch + " never released; held to the end of the track");
                        }
                        else
                        {
                            issues.Add("midi: voice '" + group.Id + "' pitch " + entry.Key.Pitch + " never released and has no time to sound; dropped");
                        }
                    }
                }
                if (groupNotes.Count == 0) continue;
                groupNotes.Sort(delegate ((ScoreNote Note, int Channel) a, (ScoreNote Note, int Channel) b)
                {
                    int cmp = a.Note.Start.CompareTo(b.Note.Start);
                    if (cmp != 0) return cmp;
                    cmp = a.Note.Pitch.CompareTo(b.Note.Pitch);
                    if (cmp != 0) return cmp;
                    return a.Channel.CompareTo(b.Channel);
                });

                int voiceIndex = voices.Count;
                voices.Add(new Voice { Id = group.Id, Timbre = timbre, EnterAtLevel = 0, Priority = 0, Hand = PianoHand.Auto });
                var channels = new SortedSet<int>();
                foreach ((ScoreNote note, int channel) in groupNotes)
                {
                    note.Voice = voiceIndex;
                    notes.Add(note);
                    channels.Add(channel);
                    if (note.Start + note.Duration > lengthTicks) lengthTicks = note.Start + note.Duration;
                }
                voiceChannels.Add(channels);
            }

            // Pedal windows for each piano voice, from the sustain of every channel it sounds on.
            var pedals = new List<PedalMark>();
            for (int v = 0; v < voices.Count; v++)
            {
                bool sustained = false;
                foreach (int channel in voiceChannels[v])
                {
                    if (!sustainByChannel.TryGetValue(channel, out List<(long Tick, bool Down)>? events)) continue;
                    sustained = true;
                    if (voices[v].Timbre == Timbre.Piano)
                        pedals.AddRange(ScoreMapping.PedalWindows(events, v, lengthTicks));
                }
                if (sustained && voices[v].Timbre != Timbre.Piano)
                    issues.Add("midi: sustain on voice '" + voices[v].Id + "' is not read: only piano voices pedal");
            }

            // Tempo: every track's tempo events in tick order, the last at a shared tick winning.
            var tempoEvents = new List<(long Tick, int Track, int Index, int Bpm)>();
            for (int t = 0; t < file.Tracks.Count; t++)
            {
                List<MidiEvent> events = file.Tracks[t].Events;
                for (int i = 0; i < events.Count; i++)
                {
                    MidiEvent ev = events[i];
                    if (ev.Status != 0xFF || ev.Data1 != 0x51) continue;
                    if (ev.Payload == null || ev.Payload.Length != 3)
                    {
                        issues.Add("midi: track " + (t + 1) + " tempo event declares " + (ev.Payload?.Length ?? 0) + " bytes, not 3");
                        continue;
                    }
                    int us = (ev.Payload[0] << 16) | (ev.Payload[1] << 8) | ev.Payload[2];
                    if (us <= 0)
                    {
                        issues.Add("midi: track " + (t + 1) + " declares a tempo of zero microseconds per quarter");
                        continue;
                    }
                    tempoEvents.Add((ev.Tick, t, i, ScoreMapping.BpmForMicroseconds(us)));
                }
            }
            tempoEvents.Sort(delegate ((long Tick, int Track, int Index, int Bpm) a, (long Tick, int Track, int Index, int Bpm) b)
            {
                int cmp = a.Tick.CompareTo(b.Tick);
                if (cmp != 0) return cmp;
                cmp = a.Track.CompareTo(b.Track);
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
            // The last span covers the pedal ring: a pedaled tail keeps the tempo it was held at.
            long soundingEnd = lengthTicks;
            foreach (PedalMark pedal in pedals)
                if (pedal.End > soundingEnd) soundingEnd = pedal.End;
            score.TempoMarks = ScoreMapping.TempoMarks(tempos, soundingEnd, issues);

            // Meter: the first complete time signature as quarters per bar. The page holds one meter.
            bool meterFound = false;
            for (int t = 0; t < file.Tracks.Count && !meterFound; t++)
            {
                foreach (MidiEvent ev in file.Tracks[t].Events)
                {
                    if (ev.Status != 0xFF || ev.Data1 != 0x58) continue;
                    if (ev.Payload == null || ev.Payload.Length < 4)
                    {
                        issues.Add("midi: track " + (t + 1) + " time signature declares " + (ev.Payload?.Length ?? 0) + " bytes, not 4");
                        continue;
                    }
                    meterFound = true;
                    if (ev.Payload[0] == 0)
                        issues.Add("midi: track " + (t + 1) + " declares a time signature with a zero numerator");
                    else
                    {
                        // The bar grid is quarters per bar (6/8 -> 3), matching the MusicXML reader.
                        // The denominator byte is a power of two: 2 means a quarter, 3 an eighth.
                        int denominator = ev.Payload[1] <= 30 ? 1 << ev.Payload[1] : 0;
                        long quarters = (long)ev.Payload[0] * 4;
                        bool exact = denominator > 0 && quarters % denominator == 0;
                        int perBar = denominator > 0
                            ? (int)Math.Round((double)quarters / denominator, MidpointRounding.AwayFromZero)
                            : ev.Payload[0];
                        score.BeatsPerBar = perBar < 1 ? 1 : perBar;
                        if (!exact)
                            issues.Add("midi: track " + (t + 1) + " has a " + ev.Payload[0] + "/" + denominator
                                + " meter that is not a whole number of quarters; bar lines rounded to " + score.BeatsPerBar);
                    }
                    break;
                }
            }

            score.Voices = voices.ToArray();
            score.Notes = notes.ToArray();
            score.Pedals = pedals.ToArray();
            score.LengthTicks = lengthTicks;
            if (notes.Count == 0) issues.Add("midi: no notes found in the file");
            return score;
        }

        private sealed class Group
        {
            public string Id = "";
            public int Channel;
            public long EndTick;
            public List<(int Track, int Index, MidiEvent Ev)> Events = new List<(int Track, int Index, MidiEvent Ev)>();
        }
    }
}
