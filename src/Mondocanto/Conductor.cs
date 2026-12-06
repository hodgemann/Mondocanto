// Copyright 2026 🪿 MAXIMUM GOOSE LABORATORY
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;

namespace Mondocanto
{
    public struct ScheduledNote
    {
        public int Index;
        public int Voice;
        public int Pitch;
        public int Velocity;
        public Timbre Timbre;
        public long Tick;
        public long StartSample;
        public long EndSample;
        public long DecayEndSample;
        /// <summary>Phrase-start shaping for a strings or horn note; 0 is the page.</summary>
        public long BreathPerMille;
    }

    /// <summary>The pieces in playback order. Removing an id drops every copy of it. Skip wraps.</summary>
    public sealed class Rotation
    {
        private readonly List<Score> _scores = new List<Score>();
        private int _index;

        public int Count => _scores.Count;

        public Score? Current => _scores.Count == 0 ? null : _scores[_index];

        public void Add(Score score)
        {
            if (score == null) throw new ArgumentNullException(nameof(score));
            _scores.Add(score);
        }

        public string[] Ids()
        {
            var ids = new string[_scores.Count];
            for (int i = 0; i < ids.Length; i++) ids[i] = _scores[i].Id ?? "";
            return ids;
        }

        public Score[] ToArray()
        {
            var copy = new Score[_scores.Count];
            for (int i = 0; i < copy.Length; i++) copy[i] = _scores[i];
            return copy;
        }

        public void Skip()
        {
            if (_scores.Count == 0) return;
            _index = (_index + 1) % _scores.Count;
        }

        /// <summary>Removes every entry with this id. Returns how many were removed.</summary>
        public int Remove(string? id)
        {
            int removed = 0;
            int i = 0;
            while (i < _scores.Count)
            {
                if (string.Equals(_scores[i].Id, id, StringComparison.Ordinal))
                {
                    _scores.RemoveAt(i);
                    removed++;
                    if (i < _index) _index--;
                }
                else i++;
            }
            if (_scores.Count == 0 || _index < 0) _index = 0;
            else if (_index >= _scores.Count) _index = 0;
            return removed;
        }
    }

    /// <summary>
    /// Plays a rotation. Intensity changes take effect on the next bar line so a chord is not cut in half.
    /// Skip and a removed current piece start the next piece at once. An empty rotation is silence.
    /// The conductor copies the rotation it is given. Skip and remove on this object are what playback follows.
    /// </summary>
    public sealed class Conductor
    {
        private readonly object _gate = new object();
        private readonly Rotation _rotation = new Rotation();
        private readonly PerformancePlan _plan;
        private readonly List<string> _issues = new List<string>();
        private ScheduledNote[] _notes = Array.Empty<ScheduledNote>();
        private long[] _bars = Array.Empty<long>();
        private long _cursor;
        private long _origin;
        private long _end = long.MaxValue;
        private int _pendingBar = -1;
        private int _pendingLevel;
        private float[] _mono = Array.Empty<float>();

        public PerformancePlan Plan
        {
            get
            {
                lock (_gate)
                {
                    var snapshot = new PerformancePlan(_plan.Seed, _plan.IntensityLevel, _plan.Expression, _plan.SampleRate);
                    snapshot.Gestures = _plan.Gestures;
                    return snapshot;
                }
            }
        }

        public Conductor(Rotation rotation, PerformancePlan plan)
        {
            if (rotation == null) throw new ArgumentNullException(nameof(rotation));
            if (plan == null) throw new ArgumentNullException(nameof(plan));
            int sampleRate = plan.SampleRate <= 0 ? HouseStyle.DefaultSampleRate : plan.SampleRate;
            Score[] scores = rotation.ToArray();
            for (int i = 0; i < scores.Length; i++) _rotation.Add(CloneScore(scores[i]));
            _plan = new PerformancePlan(plan.Seed, plan.IntensityLevel, plan.Expression, sampleRate);
            _plan.Gestures = plan.Gestures;
            StartCurrent();
        }

        public long Position { get { lock (_gate) return _cursor; } }

        public string? CurrentId { get { lock (_gate) return _rotation.Current == null ? null : _rotation.Current.Id; } }

        public string[] Issues()
        {
            lock (_gate) return _issues.ToArray();
        }

        public ScheduledNote[] Scheduled()
        {
            lock (_gate)
            {
                var copy = new ScheduledNote[_notes.Length];
                Array.Copy(_notes, copy, _notes.Length);
                return copy;
            }
        }

        public void SetIntensity(int level)
        {
            lock (_gate) SetIntensityLocked(level);
        }

        public void Skip()
        {
            lock (_gate)
            {
                if (_pendingBar >= 0) _plan.IntensityLevel = _pendingLevel;
                _pendingBar = -1;
                _rotation.Skip();
                StartCurrent();
            }
        }

        public int Remove(string? id)
        {
            lock (_gate)
            {
                bool current = _rotation.Current != null && string.Equals(_rotation.Current.Id, id, StringComparison.Ordinal);
                int removed = _rotation.Remove(id);
                if (removed > 0 && current)
                {
                    // A change that was waiting for the next bar still belongs to the piece that follows.
                    if (_pendingBar >= 0) _plan.IntensityLevel = _pendingLevel;
                    _pendingBar = -1;
                    StartCurrent();
                }
                return removed;
            }
        }

        /// <summary>Mixes the next frames into an interleaved buffer and advances the playhead.</summary>
        public void Mix(float[]? interleaved, int channels, float volume)
        {
            if (float.IsNaN(volume) || float.IsInfinity(volume))
                throw new ArgumentOutOfRangeException(nameof(volume), "Volume must be a finite number.");
            if (channels < 1)
                throw new ArgumentOutOfRangeException(nameof(channels), "Channel count must be at least 1.");
            if (interleaved == null || interleaved.Length == 0) return;
            if (interleaved.Length % channels != 0)
                throw new ArgumentException("Interleaved buffer length must be a multiple of channels.", nameof(interleaved));
            int frames = interleaved.Length / channels;
            if (frames <= 0) return;
            lock (_gate)
            {
                if (_mono.Length < frames) _mono = new float[frames];
                for (int i = 0; i < frames; i++) _mono[i] = 0f;
                int done = 0;
                while (done < frames)
                {
                    if (_pendingBar >= 0 && _pendingBar < _bars.Length && _cursor >= _bars[_pendingBar])
                        ApplyAtBar();
                    if (_cursor >= _end)
                    {
                        if (!AdvancePiece())
                        {
                            done = frames;
                            break;
                        }
                        continue;
                    }
                    long room = _end - _cursor;
                    int chunk = room > frames - done ? frames - done : (int)room;
                    if (_pendingBar >= 0 && _pendingBar < _bars.Length)
                    {
                        long until = _bars[_pendingBar] - _cursor;
                        if (until <= 0)
                        {
                            ApplyAtBar();
                            continue;
                        }
                        if (until < chunk) chunk = (int)until;
                    }
                    if (chunk <= 0) break;
                    MixChunk(_cursor, chunk, done);
                    _cursor += chunk;
                    done += chunk;
                }
                Write(interleaved, channels, frames, volume);
            }
        }

        private void SetIntensityLocked(int level)
        {
            if (level == _plan.IntensityLevel)
            {
                _pendingBar = -1;
                return;
            }
            int here = BarIndexAt(_cursor);
            if (here >= 0)
            {
                _pendingLevel = level;
                _pendingBar = here;
                ApplyAtBar();
                return;
            }
            int next = NextBarAfter(_cursor);
            _pendingLevel = level;
            _pendingBar = next < 0 ? int.MaxValue : next;
        }

        private void StartCurrent()
        {
            if (_pendingBar == int.MaxValue)
            {
                _plan.IntensityLevel = _pendingLevel;
                _pendingBar = -1;
            }
            _origin = _cursor;
            _issues.Clear();
            Score? score = _rotation.Current;
            if (score == null)
            {
                _notes = Array.Empty<ScheduledNote>();
                _bars = Array.Empty<long>();
                _end = long.MaxValue;
                _pendingBar = -1;
                return;
            }
            Realization made = Performer.Realize(score, _plan, _issues);
            if (_issues.Count > 0 || made.LengthSamples <= 0)
            {
                _notes = Array.Empty<ScheduledNote>();
                _bars = Array.Empty<long>();
                _end = _origin;
                _pendingBar = -1;
                return;
            }
            _notes = ToAbsolute(made.Notes, _origin);
            _bars = new long[made.BarSamples.Length];
            for (int i = 0; i < _bars.Length; i++) _bars[i] = made.BarSamples[i] + _origin;
            _end = _origin + made.LengthSamples;
            _pendingBar = -1;
        }

        private bool AdvancePiece()
        {
            if (_rotation.Count == 0)
            {
                _end = long.MaxValue;
                return false;
            }
            // A zero-length or rejected piece yields to the next one. Stop if every piece is empty,
            // so a rotation of rests cannot spin inside one mix.
            int guard = _rotation.Count;
            do
            {
                _rotation.Skip();
                StartCurrent();
                if (_end > _cursor) return true;
                guard--;
            }
            while (guard > 0);
            _end = long.MaxValue;
            return false;
        }

        private void ApplyAtBar()
        {
            int barIndex = _pendingBar;
            int level = _pendingLevel;
            _pendingBar = -1;
            if (barIndex < 0 || barIndex >= _bars.Length) return;
            long barAt = _bars[barIndex];
            _plan.IntensityLevel = level;
            Score? score = _rotation.Current;
            if (score == null) return;
            long barTicks = score.Divisions > 0 && score.BeatsPerBar > 0 ? (long)score.Divisions * score.BeatsPerBar : 0;
            long barTick = barTicks > 0 ? barIndex * barTicks : 0;
            var fresh = new List<string>();
            Realization made = Performer.Realize(score, _plan, fresh);
            _issues.Clear();
            _issues.AddRange(fresh);
            if (fresh.Count > 0 || made.BarSamples.Length <= barIndex)
            {
                var held = new List<ScheduledNote>();
                for (int i = 0; i < _notes.Length; i++)
                    if (_notes[i].StartSample < barAt && _notes[i].EndSample > barAt) held.Add(_notes[i]);
                _notes = held.ToArray();
                long heldEnd = barAt;
                for (int i = 0; i < _notes.Length; i++)
                    if (_notes[i].EndSample > heldEnd) heldEnd = _notes[i].EndSample;
                _end = heldEnd;
                return;
            }
            long shift = barAt - made.BarSamples[barIndex];
            var kept = new List<ScheduledNote>();
            for (int i = 0; i < _notes.Length; i++)
            {
                ScheduledNote old = _notes[i];
                if (old.Tick >= barTick) continue;
                if (old.StartSample < barAt)
                {
                    if (old.EndSample > barAt)
                    {
                        // A note already sounding keeps its attack, but its end follows the new
                        // reading: a damped pedal note must meet its restrike on the new tempo map.
                        ScheduledNote joined = old;
                        for (int n = 0; n < made.Notes.Length; n++)
                        {
                            if (made.Notes[n].Index != old.Index) continue;
                            long newEnd = made.Notes[n].EndSample + shift;
                            long newDecay = made.Notes[n].DecayEndSample + shift;
                            // An end exactly on the bar is "stop now", not a retroactive cut.
                            if (newEnd >= barAt) joined.EndSample = newEnd;
                            if (newDecay >= barAt) joined.DecayEndSample = newDecay;
                            break;
                        }
                        kept.Add(joined);
                    }
                    continue;
                }
                // Written before the bar, but the old roll has not sounded it yet.
                RealizedNote replay = default;
                bool found = false;
                for (int n = 0; n < made.Notes.Length; n++)
                    if (made.Notes[n].Index == old.Index) { replay = made.Notes[n]; found = true; break; }
                if (found)
                {
                    long replayStart = replay.StartSample + shift;
                    if (replayStart >= barAt && replay.EndSample + shift > replayStart)
                    {
                        kept.Add(FromRealization(replay, shift));
                        continue;
                    }
                }
                if (old.EndSample > barAt) kept.Add(old);
            }
            for (int i = 0; i < made.Notes.Length; i++)
            {
                RealizedNote note = made.Notes[i];
                if (note.Tick < barTick) continue;
                long start = note.StartSample + shift;
                if (start < barAt || note.EndSample + shift <= start) continue;
                kept.Add(FromRealization(note, shift));
            }
            kept.Sort(delegate (ScheduledNote a, ScheduledNote b)
            {
                int cmp = a.StartSample.CompareTo(b.StartSample);
                if (cmp != 0) return cmp;
                cmp = a.Pitch.CompareTo(b.Pitch);
                if (cmp != 0) return cmp;
                cmp = a.Voice.CompareTo(b.Voice);
                if (cmp != 0) return cmp;
                return a.Index.CompareTo(b.Index);
            });
            _notes = kept.ToArray();
            var bars = new long[made.BarSamples.Length];
            for (int i = 0; i < bars.Length; i++)
                bars[i] = i < barIndex && i < _bars.Length ? _bars[i] : made.BarSamples[i] + shift;
            _bars = bars;
            long endSample = shift + made.LengthSamples;
            for (int i = 0; i < _notes.Length; i++)
                if (_notes[i].EndSample > endSample) endSample = _notes[i].EndSample;
            _end = endSample;
        }

        private int BarIndexAt(long cursor)
        {
            for (int i = 0; i < _bars.Length; i++)
                if (_bars[i] == cursor) return i;
            return -1;
        }

        private int NextBarAfter(long cursor)
        {
            for (int i = 0; i < _bars.Length; i++)
                if (_bars[i] > cursor) return i;
            return -1;
        }

        private void MixChunk(long cursor, int chunk, int offset)
        {
            long to = cursor + chunk;
            for (int i = 0; i < _notes.Length; i++)
            {
                ScheduledNote note = _notes[i];
                // Written order is not start-sample order: a rolled chord tone can be
                // scheduled after a note on a later tick. Skip this note and keep going.
                if (note.StartSample >= to || note.EndSample <= cursor) continue;
                Synth.Add(note.Timbre, note.Pitch, note.Velocity, note.StartSample, note.EndSample,
                    _plan.SampleRate, cursor, chunk, _mono, offset, note.DecayEndSample, note.BreathPerMille);
            }
        }

        private static Score CloneScore(Score source)
        {
            Voice[] sourceVoices = source.Voices ?? Array.Empty<Voice>();
            var voices = new Voice[sourceVoices.Length];
            for (int i = 0; i < sourceVoices.Length; i++)
            {
                Voice v = sourceVoices[i];
                if (v != null)
                    voices[i] = new Voice { Id = v.Id, Timbre = v.Timbre, EnterAtLevel = v.EnterAtLevel, Priority = v.Priority, Hand = v.Hand };
            }
            ScoreNote[] sourceNotes = source.Notes ?? Array.Empty<ScoreNote>();
            var notes = new ScoreNote[sourceNotes.Length];
            for (int i = 0; i < sourceNotes.Length; i++)
            {
                ScoreNote n = sourceNotes[i];
                if (n != null)
                    notes[i] = new ScoreNote
                    {
                        Voice = n.Voice,
                        Pitch = n.Pitch,
                        Start = n.Start,
                        Duration = n.Duration,
                        Velocity = n.Velocity,
                        Articulation = n.Articulation,
                    };
            }
            PhraseMark[] sourcePhrases = source.Phrases ?? Array.Empty<PhraseMark>();
            var phrases = new PhraseMark[sourcePhrases.Length];
            for (int i = 0; i < sourcePhrases.Length; i++)
            {
                PhraseMark p = sourcePhrases[i];
                if (p != null)
                    phrases[i] = new PhraseMark
                    {
                        Start = p.Start,
                        End = p.End,
                        DynamicFromPerMille = p.DynamicFromPerMille,
                        DynamicToPerMille = p.DynamicToPerMille,
                    };
            }
            TempoMark[] sourceTempos = source.TempoMarks ?? Array.Empty<TempoMark>();
            var tempos = new TempoMark[sourceTempos.Length];
            for (int i = 0; i < sourceTempos.Length; i++)
            {
                TempoMark t = sourceTempos[i];
                if (t != null)
                    tempos[i] = new TempoMark
                    {
                        Start = t.Start,
                        End = t.End,
                        FromPerMille = t.FromPerMille,
                        ToPerMille = t.ToPerMille,
                    };
            }
            PedalMark[] sourcePedals = source.Pedals ?? Array.Empty<PedalMark>();
            var pedals = new PedalMark[sourcePedals.Length];
            for (int i = 0; i < sourcePedals.Length; i++)
            {
                PedalMark p = sourcePedals[i];
                if (p != null)
                    pedals[i] = new PedalMark { Start = p.Start, End = p.End, Voice = p.Voice };
            }
            return new Score
            {
                Id = source.Id,
                Title = source.Title,
                Divisions = source.Divisions,
                BeatsPerBar = source.BeatsPerBar,
                TempoBpm = source.TempoBpm,
                LengthTicks = source.LengthTicks,
                Voices = voices,
                Notes = notes,
                Phrases = phrases,
                TempoMarks = tempos,
                Pedals = pedals,
            };
        }

        private void Write(float[] interleaved, int channels, int frames, float volume)
        {
            for (int i = 0; i < frames; i++)
            {
                float sample = (float)Math.Tanh(_mono[i]) * volume;
                int at = i * channels;
                for (int c = 0; c < channels; c++) interleaved[at + c] = sample;
            }
        }

        private static ScheduledNote[] ToAbsolute(RealizedNote[] notes, long origin)
        {
            var scheduled = new ScheduledNote[notes.Length];
            for (int i = 0; i < notes.Length; i++)
            {
                RealizedNote note = notes[i];
                scheduled[i] = FromRealization(note, origin);
            }
            return scheduled;
        }

        private static ScheduledNote FromRealization(RealizedNote note, long shift)
        {
            // A wrapped decay end would read as Synth's "use the sounding end" sentinel and
            // silently drop the ring; keep it positive.
            long decayEnd = note.DecayEndSample + shift;
            if (decayEnd < 0) decayEnd = long.MaxValue;
            return new ScheduledNote
            {
                Index = note.Index,
                Voice = note.Voice,
                Pitch = note.Pitch,
                Velocity = note.Velocity,
                Timbre = note.Timbre,
                Tick = note.Tick,
                StartSample = note.StartSample + shift,
                EndSample = note.EndSample + shift,
                DecayEndSample = decayEnd,
                BreathPerMille = note.BreathPerMille,
            };
        }
    }
}
