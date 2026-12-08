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
        /// <summary>The written articulation; the sampled horn uses it to pick a staccato take.</summary>
        public Articulation Articulation;
        public long Tick;
        public long StartSample;
        public long EndSample;
        public long DecayEndSample;
        /// <summary>Phrase-start shaping for a strings or horn note; 0 is the page.</summary>
        public long BreathPerMille;
        /// <summary>The sounding end before a restrike of the same piano key damped it.</summary>
        public long UndampedEndSample;
        /// <summary>
        /// The sounding end as the bow read it, before the agogic tail lengthens it. The bow reverses
        /// at this end, not at the tail the finger holds past it; 0 when the note carries no bow end.
        /// </summary>
        public long BowEndSample;
        /// <summary>
        /// Mid-note bow changes (the opt-in BowCarry gesture): sample positions where the bow runs
        /// out inside this note and changes with a dip and re-grip. Null when the bow carries it whole.
        /// </summary>
        public long[]? BowChanges;
        /// <summary>
        /// The end the note's envelope was shaped for when a bar-line join first changed its end;
        /// at or before <see cref="StartSample"/> when no join has.
        /// </summary>
        public long ShapeEndSample;
        /// <summary>The bar sample where a join last spliced the release; at or before the attack when none.</summary>
        public long JoinSample;
        /// <summary>The release level the note had at <see cref="JoinSample"/>, from 0 to 1.</summary>
        public double JoinLevel;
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
    /// A full bar-line reading: the intensity level and the reactive inputs that re-read the piece
    /// together (expression, tempo scale, register shift, articulation scale). A change to any of
    /// them lands on the next bar line through the same join, so a chord is never cut in half.
    /// Brightness is not here: it is a smooth tilt on the mix bus, not a re-reading.
    /// </summary>
    internal struct Reading : IEquatable<Reading>
    {
        public int Level;
        public int Expression;
        public int TempoPerMille;
        public int RegisterSemitones;
        public int ArticulationPerMille;

        public bool Equals(Reading other)
        {
            return Level == other.Level && Expression == other.Expression && TempoPerMille == other.TempoPerMille
                && RegisterSemitones == other.RegisterSemitones && ArticulationPerMille == other.ArticulationPerMille;
        }

        public override bool Equals(object? obj) => obj is Reading other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(Level, Expression, TempoPerMille, RegisterSemitones, ArticulationPerMille);
        public static bool operator ==(Reading a, Reading b) => a.Equals(b);
        public static bool operator !=(Reading a, Reading b) => !a.Equals(b);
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
        private Reading _pendingReading;
        private float[] _mono = Array.Empty<float>();
        // The rich and sampled sounds' hall reverb, created on first write; the house sound leaves it null.
        private HallReverb? _reverb;
        // The bow's last sounded attack per desk, carried across the joins of the current piece.
        private BowPerformer.Seed? _bowSeed;
        // The phrases each breathing voice already sounded, carried across the joins of the piece.
        private Dictionary<int, HashSet<int>>? _breathStarted;
        private Dictionary<int, HashSet<int>>? _breathStartedBeforeJoin;
        // The playback state as it stood before the last bar-line re-reading, and that bar's sample.
        private long _joinedAt = -1;
        private ScheduledNote[] _notesBeforeJoin = Array.Empty<ScheduledNote>();
        private long[] _barsBeforeJoin = Array.Empty<long>();
        private long _endBeforeJoin;
        private string[] _issuesBeforeJoin = Array.Empty<string>();
        private Reading _readingBeforeJoin;
        private int _barStartsBeforeJoin;
        private int _joinedIndex = -1;
        private int _issueLogBeforeJoin;
        // Intensity cues by bar number as played (1-based, counted across pieces), in bar order
        // and, within a bar, in the order given. Empty unless a host asked for cues.
        private readonly (long Bar, Reading Reading)[] _cues = Array.Empty<(long, Reading)>();
        private int _cueNext;
        private long _barsBegun;
        private int _barStarts;
        private int _nextBar;
        private bool _holdAtPieceEnd;
        // The latest bar line counted and the level in force when the playhead reached it, before
        // its cues: a cut that leaves its bars unbegun hands that level on with their numbers.
        private long _lineSample = -1;
        private Reading _readingAtLine;
        // Set when a cut left bars unbegun: the level the next piece reads them at, unless the host
        // changes intensity first or this piece plays on.
        private Reading _carryReading;
        private bool _hasCarry;
        // A change made on a piece's first bar after its cues, when the piece is skipped before it
        // sounds: it acts again after the next piece's first-bar cues.
        private Reading _afterFirstCuesReading;
        private bool _hasAfterFirstCues;
        // The brightness tilt on the mix bus: a target in per-mille, eased from the value it had
        // when the host last changed it. _tiltLow is the one-pole low-pass state the tilt leans on.
        // Brightness is not part of the bar-line reading: it eases on the bus, not at a bar line.
        private bool _hasBrightness;
        private int _brightnessFrom = 1000;
        private long _brightnessRampStart;
        private long _brightnessRampSamples;
        private double _tiltLow;
        // Output frames handed to the host, advanced by every Mix even when the musical playhead
        // holds at a piece end or stops on an empty rotation. The brightness ramp is anchored to
        // this, so it eases over the frames actually written, not the playhead's progress.
        private long _written;
        // With cues, every issue met while playing, since a later piece or bar clears Issues().
        private readonly List<string> _issueLog = new List<string>();

        public PerformancePlan Plan
        {
            get
            {
                lock (_gate)
                {
                    var snapshot = new PerformancePlan(_plan.Seed, _plan.IntensityLevel, _plan.Expression, _plan.SampleRate);
                    snapshot.Gestures = _plan.Gestures;
                    snapshot.Sound = _plan.Sound;
                    snapshot.TempoPerMille = _plan.TempoPerMille;
                    snapshot.RegisterSemitones = _plan.RegisterSemitones;
                    snapshot.ArticulationPerMille = _plan.ArticulationPerMille;
                    snapshot.BrightnessPerMille = _plan.BrightnessPerMille;
                    return snapshot;
                }
            }
        }

        public Conductor(Rotation rotation, PerformancePlan plan)
            : this(rotation, plan, (IList<(long Bar, Reading Reading)>?)null)
        {
        }

        /// <summary>
        /// A conductor that changes intensity at bars counted as played from the start. Each level
        /// cue carries the plan's other readings unchanged, so a level-only cue is the page's
        /// expression, tempo, register and articulation with a new intensity.
        /// </summary>
        internal Conductor(Rotation rotation, PerformancePlan plan, IList<(long Bar, int Level)>? cues)
            : this(rotation, plan, FoldLevelCues(plan, cues))
        {
        }

        /// <summary>
        /// A conductor that changes the reading at bars counted as played from the start: bar 1 is the
        /// first bar of the first piece and the count runs on through later pieces. A cue on a piece's
        /// first bar reads that piece at the new reading; any other cue lands on its bar line before a
        /// sample of the bar sounds. Cues on one bar act in the order given. Bars below 1 never come.
        /// </summary>
        internal Conductor(Rotation rotation, PerformancePlan plan, IList<(long Bar, Reading Reading)>? cues)
        {
            if (rotation == null) throw new ArgumentNullException(nameof(rotation));
            if (plan == null) throw new ArgumentNullException(nameof(plan));
            int sampleRate = plan.SampleRate <= 0 ? HouseStyle.DefaultSampleRate : plan.SampleRate;
            Score[] scores = rotation.ToArray();
            for (int i = 0; i < scores.Length; i++) _rotation.Add(CloneScore(scores[i]));
            _plan = new PerformancePlan(plan.Seed, plan.IntensityLevel, plan.Expression, sampleRate);
            _plan.Gestures = plan.Gestures;
            _plan.Sound = plan.Sound;
            _plan.TempoPerMille = plan.TempoPerMille;
            _plan.RegisterSemitones = plan.RegisterSemitones;
            _plan.ArticulationPerMille = plan.ArticulationPerMille;
            _plan.BrightnessPerMille = plan.BrightnessPerMille;
            _hasBrightness = plan.BrightnessPerMille != 1000;
            _brightnessFrom = plan.BrightnessPerMille;
            if (cues != null && cues.Count > 0)
            {
                var ordered = new List<(long Bar, Reading Reading)>(cues);
                var order = new List<int>(ordered.Count);
                for (int i = 0; i < ordered.Count; i++) order.Add(i);
                // A stable sort keeps the given order within a bar.
                order.Sort(delegate (int a, int b)
                {
                    int cmp = ordered[a].Bar.CompareTo(ordered[b].Bar);
                    return cmp != 0 ? cmp : a.CompareTo(b);
                });
                _cues = new (long, Reading)[order.Count];
                for (int i = 0; i < order.Count; i++) _cues[i] = ordered[order[i]];
                while (_cueNext < _cues.Length && _cues[_cueNext].Bar < 1) _cueNext++;
            }
            StartCurrent();
        }

        private static IList<(long Bar, Reading Reading)>? FoldLevelCues(PerformancePlan plan, IList<(long Bar, int Level)>? cues)
        {
            if (cues == null || cues.Count == 0) return null;
            Reading running = ReadingOf(plan);
            var folded = new List<(long Bar, Reading Reading)>(cues.Count);
            for (int i = 0; i < cues.Count; i++)
            {
                running.Level = cues[i].Level;
                folded.Add((cues[i].Bar, running));
            }
            return folded;
        }

        private static Reading ReadingOf(PerformancePlan plan) => new Reading
        {
            Level = plan.IntensityLevel,
            Expression = plan.Expression,
            TempoPerMille = plan.TempoPerMille,
            RegisterSemitones = plan.RegisterSemitones,
            ArticulationPerMille = plan.ArticulationPerMille,
        };

        private Reading PlanReading() => ReadingOf(_plan);

        private void SetPlanReading(Reading reading)
        {
            _plan.IntensityLevel = reading.Level;
            _plan.Expression = reading.Expression;
            _plan.TempoPerMille = reading.TempoPerMille;
            _plan.RegisterSemitones = reading.RegisterSemitones;
            _plan.ArticulationPerMille = reading.ArticulationPerMille;
        }

        /// <summary>With cues, every issue met so far, including those a later piece cleared from Issues().</summary>
        internal string[] IssuesSeen() { lock (_gate) return _issueLog.ToArray(); }

        /// <summary>The current piece's bar lines as now scheduled, in absolute samples.</summary>
        internal long[] BarLines() { lock (_gate) return (long[])_bars.Clone(); }

        /// <summary>Bars begun so far, counted as played across pieces.</summary>
        internal long BarsBegun { get { lock (_gate) return _barsBegun; } }

        /// <summary>When set, playback stops at the end of the current piece instead of moving on.</summary>
        internal bool HoldAtPieceEnd
        {
            get { lock (_gate) return _holdAtPieceEnd; }
            set { lock (_gate) _holdAtPieceEnd = value; }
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
            lock (_gate) { Reading reading = TargetReading(); reading.Level = level; SetReadingLocked(reading); }
        }

        /// <summary>
        /// Changes the interpretive expression while playing: 0 is the page, higher is a freer
        /// reading. Lands on the next bar line; a note already sounding keeps its shape.
        /// </summary>
        public void SetExpression(int expression)
        {
            if (expression < 0) throw new ArgumentOutOfRangeException(nameof(expression), "Expression must be zero or positive.");
            lock (_gate) { Reading reading = TargetReading(); reading.Expression = expression; SetReadingLocked(reading); }
        }

        /// <summary>
        /// Changes the tempo while playing, in parts per thousand of the written tempo: 500 is half
        /// speed, 2000 twice as fast. Lands on the next bar line and eases across it, so the music
        /// accelerates or ritards rather than jumping. A note already sounding keeps its attack.
        /// </summary>
        public void SetTempo(int perMille)
        {
            if (perMille <= 0) throw new ArgumentOutOfRangeException(nameof(perMille), "Tempo must be a positive number of parts per thousand.");
            lock (_gate) { Reading reading = TargetReading(); reading.TempoPerMille = perMille; SetReadingLocked(reading); }
        }

        /// <summary>
        /// Shifts the register while playing, in semitones: negative is darker, positive brighter.
        /// Lands on the next bar line; a note already ringing keeps its pitch until it releases.
        /// </summary>
        public void SetRegister(int semitones)
        {
            lock (_gate) { Reading reading = TargetReading(); reading.RegisterSemitones = semitones; SetReadingLocked(reading); }
        }

        /// <summary>
        /// Changes the articulation while playing, in parts per thousand of the sounding note length:
        /// below 1000 detaches the notes, above 1000 flows them together. Lands on the next bar line.
        /// </summary>
        public void SetArticulation(int perMille)
        {
            if (perMille <= 0) throw new ArgumentOutOfRangeException(nameof(perMille), "Articulation must be a positive number of parts per thousand.");
            lock (_gate) { Reading reading = TargetReading(); reading.ArticulationPerMille = perMille; SetReadingLocked(reading); }
        }

        /// <summary>
        /// Changes the tone brightness while playing, in parts per thousand: above 1000 is brighter
        /// and edgier, below 1000 darker and warmer. It tilts the spectrum, not the loudness, and
        /// eases smoothly on the mix bus rather than waiting for a bar line.
        /// </summary>
        public void SetBrightness(int perMille)
        {
            if (perMille < 0) throw new ArgumentOutOfRangeException(nameof(perMille), "Brightness must be zero or positive parts per thousand.");
            lock (_gate) SetBrightnessLocked(perMille);
        }

        /// <summary>
        /// The reading a new host change builds on: the pending one if a bar is waiting, else a
        /// first-bar override still waiting to sound, else the plan's. Building on the waiting
        /// override keeps its other inputs when a newer change touches only one field.
        /// </summary>
        private Reading TargetReading()
        {
            if (_pendingBar >= 0) return _pendingReading;
            if (_hasAfterFirstCues) return _afterFirstCuesReading;
            return PlanReading();
        }

        public void Skip()
        {
            lock (_gate)
            {
                // Bars already played into stay counted. A cue on a bar not yet played waits for the next piece.
                ReleaseUnheardFirstBar();
                CountPlayedBars();
                if (_pendingBar >= 0) SetPlanReading(_pendingReading);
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
                    ReleaseUnheardFirstBar();
                    CountPlayedBars();
                    // A change that was waiting for the next bar still belongs to the piece that follows.
                    if (_pendingBar >= 0) SetPlanReading(_pendingReading);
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
                long writeStart = _written;
                if (_mono.Length < frames) _mono = new float[frames];
                for (int i = 0; i < frames; i++) _mono[i] = 0f;
                int done = 0;
                int stuck = 0;
                while (done < frames)
                {
                    if (_pendingBar >= 0 && _pendingBar < _bars.Length && _cursor >= _bars[_pendingBar])
                        ApplyAtBar();
                    if (_cursor >= _end)
                    {
                        // The bars this piece played into stay counted when the next piece starts.
                        CountPlayedBars();
                        // A piece cut to nothing at its origin sounded no bar: give its first bar back,
                        // as a skip before any sound does, so the next piece takes that number.
                        if (_cursor == _origin) ReleaseUnheardFirstBar();
                        // A sampled piano's recorded damper fall rings past the musical end. Mix it
                        // before holding or advancing, so the fall is never cut at the score end.
                        long mixEnd = _end + MaxTail(_notes);
                        if (_cursor < mixEnd)
                        {
                            long tailRoom = mixEnd - _cursor;
                            int tailChunk = tailRoom > frames - done ? frames - done : (int)tailRoom;
                            if (tailChunk > 0)
                            {
                                MixChunk(_cursor, tailChunk, done);
                                _cursor += tailChunk;
                                done += tailChunk;
                                continue;
                            }
                        }
                        if (_holdAtPieceEnd)
                        {
                            done = frames;
                            break;
                        }
                        // A rotation whose pieces all cut to nothing at the origin cannot move the
                        // count on: bound the candidates started without progress, counting the ones
                        // AdvancePiece retries too, and stop before starting another unheard bar.
                        if (stuck > _rotation.Count || !AdvancePiece(ref stuck))
                        {
                            done = frames;
                            break;
                        }
                        continue;
                    }
                    if (ReachBars()) continue;
                    long room = _end - _cursor;
                    int chunk = room > frames - done ? frames - done : (int)room;
                    if (_cueNext < _cues.Length && _nextBar < _barStarts && _nextBar < _bars.Length)
                    {
                        // While a cue waits, stop on every bar line: the count must see each bar so the
                        // cued one lands before its first sample.
                        long untilCue = _bars[_nextBar] - _cursor;
                        if (untilCue > 0 && untilCue < chunk) chunk = (int)untilCue;
                    }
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
                    stuck = 0;
                    // The handed-over first bar has sounded on a real piece: its host override is
                    // spent. Fallback silence (empty bars) spends nothing.
                    if (_hasAfterFirstCues && _bars.Length > 0 && _cursor > _origin) _hasAfterFirstCues = false;
                }
                // Count the bars this buffer played into, so the count is exact between calls.
                CountPlayedBars();
                _written += frames;
                Write(interleaved, channels, frames, volume, writeStart);
            }
        }

        private void SetReadingLocked(Reading reading)
        {
            // The host's change comes after any reading a cut handed on.
            _hasCarry = false;
            // A host change on a first bar that has not sounded is an override that stays with the
            // bar until it plays, across skips and cue cuts alike. While that override is still
            // waiting, any newer host change supersedes it, even across fallback silence.
            if (_cursor == _origin || _hasAfterFirstCues)
            {
                _afterFirstCuesReading = reading;
                _hasAfterFirstCues = true;
            }
            if (reading == PlanReading())
            {
                _pendingBar = -1;
                return;
            }
            // On the line of the last join, before a sample of it plays, a change is a second
            // change to that bar, even when other bar lines share its sample.
            int here = _joinedAt == _cursor && _joinedIndex >= 0 && _joinedIndex < _bars.Length && _bars[_joinedIndex] == _cursor
                ? _joinedIndex
                : BarIndexAt(_cursor);
            if (here >= 0)
            {
                _pendingReading = reading;
                _pendingBar = here;
                ApplyAtBar();
                return;
            }
            int next = NextBarAfter(_cursor);
            _pendingReading = reading;
            _pendingBar = next < 0 ? int.MaxValue : next;
        }

        private void SetBrightnessLocked(int perMille)
        {
            // Ease from the tilt the bus has at the output frame now, so a change never steps.
            _brightnessFrom = BrightnessAt(_written);
            _plan.BrightnessPerMille = perMille;
            _brightnessRampStart = _written;
            _brightnessRampSamples = (long)HouseStyle.BrightnessRampMs * _plan.SampleRate / 1000;
            _hasBrightness = true;
        }

        /// <summary>The brightness tilt in per-mille at an absolute sample, eased across its ramp.</summary>
        private int BrightnessAt(long sample)
        {
            if (!_hasBrightness) return 1000;
            if (_brightnessRampSamples <= 0 || sample >= _brightnessRampStart + _brightnessRampSamples) return _plan.BrightnessPerMille;
            if (sample <= _brightnessRampStart) return _brightnessFrom;
            return _brightnessFrom + (int)((long)(_plan.BrightnessPerMille - _brightnessFrom) * (sample - _brightnessRampStart) / _brightnessRampSamples);
        }

        private void StartCurrent()
        {
            if (_pendingBar == int.MaxValue)
            {
                SetPlanReading(_pendingReading);
                _pendingBar = -1;
            }
            _origin = _cursor;
            _joinedAt = -1;
            _bowSeed = null;
            _breathStarted = null;
            _breathStartedBeforeJoin = null;
            _issues.Clear();
            _barStarts = 0;
            _nextBar = 0;
            Score? score = _rotation.Current;
            if (score == null)
            {
                _notes = Array.Empty<ScheduledNote>();
                _bars = Array.Empty<long>();
                _end = long.MaxValue;
                _pendingBar = -1;
                return;
            }
            // Bars a cut left unbegun are read at the reading in force when their line was reached.
            if (_hasCarry) SetPlanReading(_carryReading);
            // A cue on the first bar of this piece reads the piece at the cued reading.
            Reading readingBeforeCue = PlanReading();
            int firstCue = _cueNext;
            long firstBar = _barsBegun + 1;
            // Cues taken for bars a cut left unbegun belong to the bars that now take those numbers.
            // Every other cue taken was for a bar already counted, so it lies below firstBar.
            while (firstCue > 0 && _cues[firstCue - 1].Bar >= firstBar) firstCue--;
            while (firstCue < _cues.Length && _cues[firstCue].Bar < firstBar) firstCue++;
            while (firstCue < _cues.Length && _cues[firstCue].Bar == firstBar)
                SetPlanReading(_cues[firstCue++].Reading);
            // A change made after these cues on a skipped piece's first bar still comes after them.
            if (_hasAfterFirstCues) SetPlanReading(_afterFirstCuesReading);
            Realization made = Performer.Realize(score, _plan, _issues);
            if (_issues.Count > 0 || made.LengthSamples <= 0)
            {
                // No bar of this piece is played, so the cue waits for the next piece.
                SetPlanReading(readingBeforeCue);
                if (_cues.Length > 0) _issueLog.AddRange(_issues);
                _notes = Array.Empty<ScheduledNote>();
                _bars = Array.Empty<long>();
                _end = _origin;
                _pendingBar = -1;
                return;
            }
            if (!Fits(made, _origin))
            {
                SetPlanReading(readingBeforeCue);
                _issues.Add(TimeIssue(score, _origin));
                if (_cues.Length > 0) _issueLog.AddRange(_issues);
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
            _cueNext = firstCue;
            // The override stays until the handed-over bar sounds (Mix spends it) or a newer host
            // change supersedes it; a piece skipped again before it sounds hands it on once more.
            _hasCarry = false;
            _barStarts = made.BarStarts;
            if (_barStarts > 0 && _bars.Length > 0)
            {
                _barsBegun++;
                _nextBar = 1;
                _lineSample = _bars[0];
                // The first bar's line is reached before its cues: a cut here hands on the reading
                // the piece was read at going in, not the reading its first-bar cue chose.
                _readingAtLine = readingBeforeCue;
            }
        }

        /// <summary>
        /// A piece skipped or removed before a sample of it played has begun no bar: its first bar's
        /// number goes to the next piece, which takes that bar's cues again (StartCurrent). A host
        /// override waiting on that bar (SetIntensityLocked) stays with it; a cue cut here is the
        /// bar's own reading and never becomes an override.
        /// </summary>
        private void ReleaseUnheardFirstBar()
        {
            if (_cursor != _origin || _nextBar != 1 || _barsBegun < 1 || _bars.Length == 0 || _bars[0] != _origin) return;
            _barsBegun--;
            _nextBar = 0;
        }

        /// <summary>
        /// Counts the bars whose first sample has played. Their cues have landed already, since playback
        /// stops on every bar line while a cue waits; any left could not land and are dropped.
        /// </summary>
        private void CountPlayedBars()
        {
            while (_nextBar < _barStarts && _nextBar < _bars.Length && _bars[_nextBar] < _cursor)
            {
                _barsBegun++;
                _nextBar++;
            }
            while (_cueNext < _cues.Length && _cues[_cueNext].Bar <= _barsBegun) _cueNext++;
        }

        /// <summary>
        /// Counts the bar lines the playhead has reached, just before their first sample plays, and
        /// plays the cues of each. Returns true when
        /// a cue changed the schedule, so the caller looks again at the piece end and the next bar.
        /// </summary>
        private bool ReachBars()
        {
            bool changed = false;
            while (_nextBar < _barStarts && _nextBar < _bars.Length && _bars[_nextBar] <= _cursor)
            {
                bool onTheLine = _bars[_nextBar] == _cursor;
                if (_bars[_nextBar] != _lineSample)
                {
                    _lineSample = _bars[_nextBar];
                    _readingAtLine = PlanReading();
                }
                // The piece plays on past a cut that was undone: its bars keep their numbers here.
                _hasCarry = false;
                _barsBegun++;
                _nextBar++;
                while (_cueNext < _cues.Length && _cues[_cueNext].Bar <= _barsBegun)
                {
                    (long bar, Reading reading) = _cues[_cueNext++];
                    // A cue whose bar line slipped past without a stop cannot land on it; it is dropped.
                    if (bar == _barsBegun && onTheLine)
                    {
                        // The written bar is the one just counted, even when another bar line shares its sample.
                        if (reading == PlanReading())
                        {
                            _pendingBar = -1;
                        }
                        else
                        {
                            _pendingReading = reading;
                            _pendingBar = _nextBar - 1;
                            ApplyAtBar();
                        }
                        changed = true;
                    }
                }
                // A change that restores a failed reading can reinstate a cap that excludes the bar
                // just counted: that bar never began, so give its number and its cues back.
                bool rolledBack = false;
                if (_nextBar > _barStarts)
                {
                    _barsBegun--;
                    _nextBar--;
                    // Give the cues back only while held notes ring past the line, so the bar can
                    // take them when a later reading lifts the cap. If the piece ends here, the
                    // successor re-finds them (StartCurrent); replaying them would undo a host change.
                    if (_cursor < _end)
                        while (_cueNext > 0 && _cues[_cueNext - 1].Bar > _barsBegun) _cueNext--;
                    rolledBack = true;
                }
                if (_cursor >= _end)
                {
                    // A reading that ends the piece on this line plays no sample of any bar that
                    // starts on it: none of them is begun. The next piece plays those bar numbers,
                    // at the level in force when the line was reached, and takes their cues again
                    // (StartCurrent). The first bar stays counted here; if the piece sounded nothing
                    // at its origin, Mix gives that bar back too, and its no-progress guard keeps a
                    // rotation of such pieces from spinning inside one call.
                    bool released = rolledBack;
                    while (_nextBar > 1 && _bars[_nextBar - 1] >= _cursor)
                    {
                        _barsBegun--;
                        _nextBar--;
                        released = true;
                    }
                    if (released && _lineSample == _cursor)
                    {
                        _carryReading = _readingAtLine;
                        _hasCarry = true;
                    }
                    break;
                }
            }
            return changed;
        }

        private bool AdvancePiece(ref int stuck)
        {
            if (_rotation.Count == 0)
            {
                _end = long.MaxValue;
                return false;
            }
            // A zero-length or rejected piece yields to the next one. Stop if every piece is empty,
            // so a rotation of rests cannot spin inside one mix. Each candidate started counts toward
            // the caller's no-progress budget, so rejected entries are not retried without bound.
            int guard = _rotation.Count;
            do
            {
                _rotation.Skip();
                StartCurrent();
                stuck++;
                if (_end > _cursor) return true;
                guard--;
            }
            while (guard > 0 && stuck <= _rotation.Count);
            _end = long.MaxValue;
            return false;
        }

        private void ApplyAtBar()
        {
            int barIndex = _pendingBar;
            Reading reading = _pendingReading;
            _pendingBar = -1;
            if (barIndex < 0 || barIndex >= _bars.Length) return;
            long barAt = _bars[barIndex];
            if (_joinedAt == barAt && _joinedIndex == barIndex && _cursor == barAt)
            {
                // A second change on the same bar, before a sample of it has sounded, starts from
                // the state the first change found: changes at one bar act as one change to the
                // last reading, and a change back to the first reading leaves everything as it was.
                _notes = _notesBeforeJoin;
                _bars = _barsBeforeJoin;
                _end = _endBeforeJoin;
                _issues.Clear();
                _issues.AddRange(_issuesBeforeJoin);
                _barStarts = _barStartsBeforeJoin;
                _breathStarted = CloneBreath(_breathStartedBeforeJoin);
                // Put the reading the first change found back into the plan, so the net change ramps
                // from the tempo that was actually playing, not from the first change's tempo.
                SetPlanReading(_readingBeforeJoin);
                // The reading this change replaces never plays: its issues are not kept.
                if (_issueLog.Count > _issueLogBeforeJoin) _issueLog.RemoveRange(_issueLogBeforeJoin, _issueLog.Count - _issueLogBeforeJoin);
                if (reading == _readingBeforeJoin)
                {
                    // The join marker stays: a further change on this sample is still on this bar.
                    SetPlanReading(reading);
                    return;
                }
                if (barIndex >= _bars.Length || _bars[barIndex] != barAt) barIndex = BarIndexAt(barAt);
                if (barIndex < 0) return;
            }
            else
            {
                _joinedAt = barAt;
                _joinedIndex = barIndex;
                _issueLogBeforeJoin = _issueLog.Count;
                _notesBeforeJoin = _notes;
                _barsBeforeJoin = _bars;
                _endBeforeJoin = _end;
                _issuesBeforeJoin = _issues.ToArray();
                _readingBeforeJoin = PlanReading();
                _barStartsBeforeJoin = _barStarts;
                _breathStartedBeforeJoin = CloneBreath(_breathStarted);
            }
            ScheduledNote[] before = _notes;
            Score? score = _rotation.Current;
            if (score == null) return;
            long barTicks = score.Divisions > 0 && score.BeatsPerBar > 0 ? (long)score.Divisions * score.BeatsPerBar : 0;
            long barTick = barTicks > 0 ? barIndex * barTicks : 0;
            int oldTempo = _plan.TempoPerMille;
            SetPlanReading(reading);
            // A speed change eases across the landing bar instead of jumping: hold the old scale
            // before it, ramp old to new over it, settle at the new scale after. Cleared after the
            // re-reading so later readings use the settled scale.
            if (reading.TempoPerMille != oldTempo && barTicks > 0)
            {
                _plan.TempoRampFrom = oldTempo;
                _plan.TempoRampStart = barTick;
                _plan.TempoRampEnd = barTick + barTicks;
            }
            var fresh = new List<string>();
            Realization made = Performer.Realize(score, _plan, fresh);
            _plan.TempoRampFrom = 0;
            bool failed = fresh.Count > 0 || made.BarSamples.Length <= barIndex;
            // Both are sample times at or after zero, so the difference fits.
            long shift = failed ? 0 : barAt - made.BarSamples[barIndex];
            if (!failed && !Fits(made, shift))
            {
                fresh.Add(TimeIssue(score, barAt));
                failed = true;
            }
            _issues.Clear();
            _issues.AddRange(fresh);
            if (_cues.Length > 0) _issueLog.AddRange(fresh);
            if (failed)
            {
                var held = new List<ScheduledNote>();
                for (int i = 0; i < before.Length; i++)
                    if (before[i].StartSample < barAt && before[i].EndSample + Synth.TailSamples(before[i], _plan.SampleRate, _plan.Sound) >= barAt) held.Add(before[i]);
                _notes = held.ToArray();
                long heldEnd = barAt;
                for (int i = 0; i < _notes.Length; i++)
                    if (_notes[i].EndSample > heldEnd) heldEnd = _notes[i].EndSample;
                _end = heldEnd;
                // Only the held notes ring on: no later bar of this piece begins.
                if (_barStarts > barIndex + 1) _barStarts = barIndex + 1;
                return;
            }
            List<ScheduledNote> kept = Join(before, made, shift, barAt, barTick, _plan.SampleRate, _plan.Expression <= 0, _plan.Sound);
            // The join clamps pending notes to the bar line; re-enforce the bow interval across it
            // so a desk's separate bows keep the new reading's spacing and never overlap, and hold
            // the breath lift against the attacks the join actually left.
            bool bowFits = true;
            if (_plan.Expression > 0)
            {
                int response = HouseStyle.IntensityResponse(reading.Level);
                long amount = (long)((System.Numerics.BigInteger)_plan.Expression * response / 100);
                ScoreNote[] scoreNotes = score.Notes ?? Array.Empty<ScoreNote>();
                bool bowCarry = (_plan.Gestures & HouseGestures.BowCarry) != 0;
                BowPlan? bowPlan = null;
                // Even an amount rounded to zero by a high intensity leaves the join's clamped bows
                // piled on the bar line, so the re-spacing still runs to keep their order and gaps.
                if ((_plan.Gestures & (HouseGestures.Bowing | HouseGestures.BowCarry)) != 0)
                {
                    bowPlan = BowPlanner.Plan(score);
                    _bowSeed ??= new BowPerformer.Seed();
                    bowFits = BowPerformer.Rejoin(kept, before, made, shift, scoreNotes, bowPlan, _plan.SampleRate, amount, barAt, _bowSeed, bowCarry);
                }
                // Even an amount rounded to zero records the breath history, so a later return to a
                // phrase the voice sounded is still no new entrance.
                if (bowFits && (_plan.Gestures & HouseGestures.Breath) != 0)
                {
                    _breathStarted ??= new Dictionary<int, HashSet<int>>();
                    bowFits = Performer.BreatheJoined(kept, score.Phrases ?? Array.Empty<PhraseMark>(), score.Voices ?? Array.Empty<Voice>(), _plan, response, barAt, before, _breathStarted);
                    // The entrance may have moved lower-priority struck attacks: settle piano damping
                    // again at the attacks the breath actually left, by the join's own rules.
                    if (bowFits) ResettleDamping(kept, before, made, shift, barAt, barTick, _plan.SampleRate);
                }
                // The breath cut tails and moved bows: reconcile the carry dips on the final schedule.
                if (bowFits && bowCarry && bowPlan != null)
                    BowPerformer.PlaceDipsJoined(kept, scoreNotes, bowPlan, _plan.SampleRate, barAt, _bowSeed);
            }
            if (!bowFits)
            {
                // A bow the join cannot represent in 64-bit time is a timing issue: only the held
                // notes ring on, as for a reading that does not fit.
                string timeIssue = TimeIssue(score, barAt);
                _issues.Add(timeIssue);
                if (_cues.Length > 0) _issueLog.Add(timeIssue);
                var held = new List<ScheduledNote>();
                for (int i = 0; i < before.Length; i++)
                    if (before[i].StartSample < barAt && before[i].EndSample + Synth.TailSamples(before[i], _plan.SampleRate, _plan.Sound) >= barAt) held.Add(before[i]);
                _notes = held.ToArray();
                long heldEnd = barAt;
                for (int i = 0; i < _notes.Length; i++)
                    if (_notes[i].EndSample > heldEnd) heldEnd = _notes[i].EndSample;
                _end = heldEnd;
                if (_barStarts > barIndex + 1) _barStarts = barIndex + 1;
                return;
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
            if (_barStarts < barIndex)
            {
                // An earlier reading failed and only its held notes rang over the bar lines from its
                // cap to this bar: those bars never began and take no number. Count the bars only;
                // cue advancement stays with ReachBars, so a later cue on this bar is not swallowed.
                while (_nextBar < _barStarts && _nextBar < _bars.Length && _bars[_nextBar] < _cursor)
                {
                    _barsBegun++;
                    _nextBar++;
                }
                if (_nextBar >= _barStarts && _nextBar < barIndex) _nextBar = barIndex;
            }
            // The reading's own bars begin again, after any cap an earlier failed reading set.
            _barStarts = made.BarStarts;
            long endSample = shift + made.LengthSamples;
            // A note the breath left silent sounds nothing, so its late attack adds no trailing length.
            for (int i = 0; i < _notes.Length; i++)
                if (_notes[i].EndSample > _notes[i].StartSample && _notes[i].EndSample > endSample) endSample = _notes[i].EndSample;
            _end = endSample;
        }

        /// <summary>
        /// The notes after a bar-line re-reading: notes already sounding keep their attack, notes
        /// from the bar on follow the new reading. <paramref name="made"/> fits after
        /// <paramref name="shift"/>.
        /// </summary>
        internal static List<ScheduledNote> Join(ScheduledNote[] before, Realization made, long shift, long barAt, long barTick,
            int sampleRate, bool page, Sound sound = Sound.House)
        {
            var kept = new List<ScheduledNote>();
            // For each kept note: where it came from, and the end it wants before piano damping.
            var held = new List<int>();
            var heldOld = new List<ScheduledNote>();
            var heldNewEnd = new List<long>();
            var heldUndamped = new List<long>();
            var newByIndex = new Dictionary<int, int>();
            for (int n = 0; n < made.Notes.Length; n++)
                if (!newByIndex.ContainsKey(made.Notes[n].Index)) newByIndex[made.Notes[n].Index] = n;
            for (int i = 0; i < before.Length; i++)
            {
                ScheduledNote old = before[i];
                if (old.Tick >= barTick) continue;
                int n;
                bool found = newByIndex.TryGetValue(old.Index, out n);
                if (old.StartSample < barAt)
                {
                    // A note that sounded up to the bar is still held. It keeps its attack; its end
                    // follows the new reading when its voice still plays, and is settled below.
                    if (old.EndSample >= barAt)
                    {
                        long newEnd = old.EndSample;
                        long undamped = old.UndampedEndSample > old.StartSample ? old.UndampedEndSample : old.EndSample;
                        if (found)
                        {
                            // The new reading's ends hold even when they fall before the kept attack.
                            newEnd = made.Notes[n].EndSample + shift;
                            long again = AddRing(made.Notes[n].UndampedEndSample, shift);
                            // A note whose own end has passed (a fired damper, or a cut an earlier
                            // join made) is only finishing its release: no reading revives it.
                            if (undamped < barAt)
                            {
                                if (again > undamped) again = undamped;
                                if (newEnd > undamped) newEnd = undamped;
                            }
                            undamped = again;
                        }
                        held.Add(kept.Count);
                        heldOld.Add(old);
                        heldNewEnd.Add(newEnd);
                        heldUndamped.Add(undamped);
                        kept.Add(old);
                    }
                    else if (old.EndSample + Synth.TailSamples(old, sampleRate, sound) > barAt)
                    {
                        // The note has released, but its recorded damper fall still rings past the
                        // bar. Keep it unchanged (it is not held: its end is already settled) so the
                        // join does not cut the fall at the bar line.
                        kept.Add(old);
                    }
                    continue;
                }
                // Written before the bar, but the old reading has not sounded it yet.
                RealizedNote replay = found ? made.Notes[n] : default;
                if (found && replay.EndSample > replay.StartSample)
                {
                    long replayStart = replay.StartSample + shift;
                    if (replayStart >= barAt)
                    {
                        kept.Add(FromRealization(replay, shift));
                        continue;
                    }
                    // The new reading wanted it before the bar: it sounds at the bar line, the
                    // soonest it still can, with the new reading's length. Keeping the old,
                    // later attack would let a note written after it sound first. The move is less
                    // than a bar, and its ends saturate like a ring tail.
                    // Both are sample times at or after zero, so the difference fits.
                    long moveBy = barAt - replay.StartSample;
                    ScheduledNote atBar = FromRealization(replay, shift);
                    atBar.StartSample = barAt;
                    atBar.EndSample = AddRing(replay.EndSample, moveBy);
                    atBar.DecayEndSample = AddRing(replay.DecayEndSample, moveBy);
                    atBar.UndampedEndSample = AddRing(replay.UndampedEndSample, moveBy);
                    atBar.BowEndSample = AddRing(replay.BowEndSample, moveBy);
                    atBar.BowChanges = ShiftChanges(atBar.BowChanges, moveBy);
                    kept.Add(atBar);
                    continue;
                }
                // Not in the new reading: its voice does not play at the new level, or the new
                // reading leaves it no sound. It has not sounded, so it is dropped.
            }
            for (int i = 0; i < made.Notes.Length; i++)
            {
                RealizedNote note = made.Notes[i];
                if (note.Tick < barTick) continue;
                long start = note.StartSample + shift;
                if (start < barAt || note.EndSample + shift <= start) continue;
                kept.Add(FromRealization(note, shift));
            }

            // Piano damping, settled once every attack is final: a key sounds to its undamped end
            // or to the next attack of the same key, whichever is first, as the performer does.
            // An attack that already sounded before the bar still counts; one the join dropped or
            // moved no longer does. Notes from the bar on keep the new reading's own damping
            // unless a join attack changes it.
            var pianoAttacks = new Dictionary<int, List<long>>();
            for (int i = 0; i < before.Length; i++)
                if (before[i].Timbre == Timbre.Piano && before[i].StartSample < barAt) AddAttack(pianoAttacks, before[i]);
            for (int i = 0; i < kept.Count; i++)
                if (kept[i].Timbre == Timbre.Piano && kept[i].StartSample >= barAt) AddAttack(pianoAttacks, kept[i]);
            // A soundless key from the bar on still damps, as it does in the performer.
            for (int i = 0; i < made.Notes.Length; i++)
            {
                RealizedNote note = made.Notes[i];
                if (note.Timbre != Timbre.Piano || note.Tick < barTick) continue;
                long start = note.StartSample + shift;
                if (start >= barAt && note.EndSample + shift <= start)
                    AddAttack(pianoAttacks, FromRealization(note, shift));
            }
            var undampedOf = new long[kept.Count];
            for (int i = 0; i < kept.Count; i++)
                undampedOf[i] = kept[i].UndampedEndSample > kept[i].StartSample ? kept[i].UndampedEndSample : kept[i].EndSample;
            for (int h = 0; h < held.Count; h++) undampedOf[held[h]] = heldUndamped[h];
            var damped = new long[kept.Count];
            for (int i = 0; i < kept.Count; i++)
            {
                damped[i] = kept[i].EndSample;
                if (kept[i].Timbre != Timbre.Piano) continue;
                long next = NextAttack(pianoAttacks, kept[i].Pitch, kept[i].StartSample, long.MaxValue);
                damped[i] = next < undampedOf[i] ? next : undampedOf[i];
            }
            for (int i = 0; i < kept.Count; i++)
            {
                if (kept[i].StartSample < barAt || kept[i].Timbre != Timbre.Piano) continue;
                ScheduledNote note = kept[i];
                note.EndSample = damped[i];
                kept[i] = note;
            }

            // A held note: the new end, never before the bar (the new reading may have ended it
            // already). Its envelope continues from the level it has at the bar: a cut releases at
            // the timbre's own slope, an extension rises back from where the release stood. The
            // page (expression 0) keeps exact ends instead.
            for (int h = 0; h < held.Count; h++)
            {
                int k = held[h];
                ScheduledNote old = heldOld[h];
                long target = old.Timbre == Timbre.Piano ? damped[k] : heldNewEnd[h];
                if (target < barAt) target = barAt;
                long end = target;
                double level = Synth.ReleaseAt(old, sampleRate, barAt);
                if (!page && target != old.EndSample)
                {
                    long shapeEnd = Synth.IsJoined(old) ? old.ShapeEndSample : old.EndSample;
                    double fade = Synth.FadeSamples(old.Timbre, old.StartSample, shapeEnd, sampleRate);
                    double tail = Math.Ceiling(fade * level);
                    // At the end of 64-bit time the tail saturates, like a ring tail.
                    long floor = tail >= long.MaxValue - barAt ? long.MaxValue : barAt + (long)tail;
                    if (end < floor) end = floor;
                    // A shorter end never outlasts the release already under way.
                    if (target <= old.EndSample && end > old.EndSample) end = old.EndSample;
                }
                ScheduledNote joined = kept[k];
                // A damper that has already fired stays down: the note remembers it, so a later
                // join cannot lift it after the restrike itself has left the schedule.
                long remembered = heldUndamped[h];
                if (old.Timbre == Timbre.Piano)
                {
                    long fired = NextAttack(pianoAttacks, old.Pitch, old.StartSample, barAt);
                    if (fired < remembered) remembered = fired;
                }
                joined.UndampedEndSample = remembered < barAt ? barAt : remembered;
                if (end != old.EndSample)
                {
                    // The shape is the one the note was attacked with; the decay curve is the strike's.
                    if (!Synth.IsJoined(old)) joined.ShapeEndSample = old.EndSample;
                    joined.JoinSample = barAt;
                    joined.JoinLevel = level;
                    joined.EndSample = end;
                }
                // The bow cannot reverse later than the join's spliced release ends the note.
                if (joined.BowEndSample > end) joined.BowEndSample = end;
                kept[k] = joined;
            }
            return kept;
        }

        /// <summary>The first attack of <paramref name="pitch"/> after <paramref name="after"/> and before <paramref name="before"/>, else long.MaxValue.</summary>
        private static long NextAttack(Dictionary<int, List<long>> attacks, int pitch, long after, long before)
        {
            long next = long.MaxValue;
            List<long>? list;
            if (attacks.TryGetValue(pitch, out list))
                for (int a = 0; a < list.Count; a++)
                    if (list[a] > after && list[a] < before && list[a] < next) next = list[a];
            return next;
        }

        private static void AddAttack(Dictionary<int, List<long>> attacks, ScheduledNote note)
        {
            List<long>? list;
            if (!attacks.TryGetValue(note.Pitch, out list)) { list = new List<long>(); attacks[note.Pitch] = list; }
            list.Add(note.StartSample);
        }

        /// <summary>
        /// Piano damping settled again after the breath re-timed an onset, by the join's own rules:
        /// a key sounds to its undamped end or to the next attack of the same key, whichever is
        /// first. A pending note takes the settled end exactly; a held note only extends — a restrike
        /// the entrance moved later damps later, and the key rings on to it (its click-free splice
        /// floor already holds, and an extension rises back from the release the join left). With no
        /// attack moved this is the join's own settlement, unchanged.
        /// </summary>
        internal static void ResettleDamping(List<ScheduledNote> kept, ScheduledNote[] before, Realization made, long shift, long barAt, long barTick, int sampleRate)
        {
            var pianoAttacks = new Dictionary<int, List<long>>();
            for (int i = 0; i < before.Length; i++)
                if (before[i].Timbre == Timbre.Piano && before[i].StartSample < barAt) AddAttack(pianoAttacks, before[i]);
            for (int i = 0; i < kept.Count; i++)
                if (kept[i].Timbre == Timbre.Piano && kept[i].StartSample >= barAt) AddAttack(pianoAttacks, kept[i]);
            // A soundless key from the bar on still damps, as it does in the join.
            for (int i = 0; i < made.Notes.Length; i++)
            {
                RealizedNote note = made.Notes[i];
                if (note.Timbre != Timbre.Piano || note.Tick < barTick) continue;
                long start = note.StartSample + shift;
                if (start >= barAt && note.EndSample + shift <= start)
                    AddAttack(pianoAttacks, FromRealization(note, shift));
            }
            for (int i = 0; i < kept.Count; i++)
            {
                if (kept[i].Timbre != Timbre.Piano) continue;
                ScheduledNote note = kept[i];
                long undamped = note.UndampedEndSample > note.StartSample ? note.UndampedEndSample : note.EndSample;
                long next = NextAttack(pianoAttacks, note.Pitch, note.StartSample, long.MaxValue);
                long target = next < undamped ? next : undamped;
                if (note.StartSample >= barAt)
                {
                    note.EndSample = target;
                }
                else if (target > note.EndSample)
                {
                    // A restrike the entrance moved later damps later: the held key rings on to it.
                    // If the join never spliced this note (its end was unchanged there), splice it
                    // now so the extension continues the release the already-mixed pre-bar samples
                    // had, instead of recomputing the envelope over the longer end and stepping back
                    // toward full. An already-joined note continues from its splice as it is.
                    if (!Synth.IsJoined(note))
                    {
                        double level = Synth.ReleaseAt(note, sampleRate, barAt);
                        note.ShapeEndSample = note.EndSample;
                        note.JoinSample = barAt;
                        note.JoinLevel = level;
                    }
                    note.EndSample = target;
                }
                kept[i] = note;
            }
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
                if (note.StartSample >= to) continue;
                if (note.EndSample > cursor)
                {
                    Synth.Add(note, _plan.SampleRate, cursor, chunk, _mono, offset, _plan.Sound);
                    continue;
                }
                // The note has ended; only a sampled piano's recorded damper fall can still ring.
                // Look up the tail only here, so a sounding note costs no tail scan (house: zero).
                long tail = Synth.TailSamples(note, _plan.SampleRate, _plan.Sound);
                if (note.EndSample <= cursor - tail) continue;
                Synth.Add(note, _plan.SampleRate, cursor, chunk, _mono, offset, _plan.Sound);
            }
        }

        /// <summary>The longest damper tail among the notes, for the sampled sound; zero otherwise.</summary>
        private long MaxTail(ScheduledNote[] notes)
        {
            if (_plan.Sound != Sound.Sampled) return 0;
            long max = 0;
            for (int i = 0; i < notes.Length; i++)
            {
                long t = Synth.TailSamples(notes[i], _plan.SampleRate, _plan.Sound);
                if (t > max) max = t;
            }
            return max;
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

        private void Write(float[] interleaved, int channels, int frames, float volume, long start)
        {
            bool hall = _plan.Sound == Sound.Rich || _plan.Sound == Sound.Sampled;
            if (hall && _reverb == null) _reverb = new HallReverb(_plan.SampleRate);
            if (!_hasBrightness)
            {
                // The page: the shipped bus, unchanged so a render with no reactive input is
                // byte-identical.
                for (int i = 0; i < frames; i++)
                {
                    double bus = hall ? _reverb!.Process(_mono[i]) : _mono[i];
                    float sample = (float)Math.Tanh(bus) * volume;
                    int at = i * channels;
                    for (int c = 0; c < channels; c++) interleaved[at + c] = sample;
                }
                return;
            }
            // A spectral tilt on the bus: lean toward the upper partials (brighter) or the
            // fundamental (darker) without a volume fader. The one-pole low-pass state carries
            // across buffers, so the tilt is the same however the host chunks its mix.
            double alpha = 1.0 - Math.Exp(-2.0 * Math.PI * HouseStyle.BrightnessHingeHz / _plan.SampleRate);
            for (int i = 0; i < frames; i++)
            {
                double bus = hall ? _reverb!.Process(_mono[i]) : _mono[i];
                double k = (BrightnessAt(start + i) - 1000) / 1000.0;
                _tiltLow += alpha * (bus - _tiltLow);
                double tilted = bus + k * (bus - _tiltLow);
                float sample = (float)Math.Tanh(tilted) * volume;
                int at = i * channels;
                for (int c = 0; c < channels; c++) interleaved[at + c] = sample;
            }
        }

        /// <summary>
        /// True when every attack, sounding end, bar line and the length of a realization, moved
        /// by <paramref name="shift"/> samples, fits in 64-bit sample time. Ring tails saturate instead.
        /// </summary>
        private static bool Fits(Realization made, long shift)
        {
            long sum;
            if (!TryAdd(made.LengthSamples, shift, out sum)) return false;
            for (int i = 0; i < made.BarSamples.Length; i++)
                if (!TryAdd(made.BarSamples[i], shift, out sum)) return false;
            for (int i = 0; i < made.Notes.Length; i++)
            {
                if (!TryAdd(made.Notes[i].StartSample, shift, out sum)) return false;
                if (!TryAdd(made.Notes[i].EndSample, shift, out sum)) return false;
            }
            return true;
        }

        private static bool TryAdd(long value, long shift, out long sum)
        {
            sum = 0;
            if (shift > 0 ? value > long.MaxValue - shift : value < long.MinValue - shift) return false;
            sum = value + shift;
            return true;
        }

        /// <summary>A ring tail moved by <paramref name="shift"/>, saturating at the ends of 64-bit time.</summary>
        private static long AddRing(long value, long shift)
        {
            long sum;
            if (TryAdd(value, shift, out sum)) return sum;
            return shift > 0 ? long.MaxValue : long.MinValue;
        }

        private static string TimeIssue(Score score, long at)
        {
            return "conductor.time: " + (score.Id ?? "") + " does not fit in 64-bit sample time from sample "
                + at.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>A deep copy of the breath history, so a same-bar rollback can restore it.</summary>
        private static Dictionary<int, HashSet<int>>? CloneBreath(Dictionary<int, HashSet<int>>? source)
        {
            if (source == null) return null;
            var copy = new Dictionary<int, HashSet<int>>();
            foreach (KeyValuePair<int, HashSet<int>> voice in source) copy[voice.Key] = new HashSet<int>(voice.Value);
            return copy;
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
            // A ring tail past 64-bit time saturates: a wrapped decay end would read as Synth's
            // "use the sounding end" sentinel and silently drop the ring. Attacks and sounding
            // ends were checked by Fits.
            long decayEnd = AddRing(note.DecayEndSample, shift);
            return new ScheduledNote
            {
                Index = note.Index,
                Voice = note.Voice,
                Pitch = note.Pitch,
                Velocity = note.Velocity,
                Timbre = note.Timbre,
                Articulation = note.Articulation,
                Tick = note.Tick,
                StartSample = note.StartSample + shift,
                EndSample = note.EndSample + shift,
                DecayEndSample = decayEnd,
                BreathPerMille = note.BreathPerMille,
                UndampedEndSample = AddRing(note.UndampedEndSample, shift),
                BowEndSample = AddRing(note.BowEndSample, shift),
                BowChanges = ShiftChanges(note.BowChanges, shift),
            };
        }

        /// <summary>Mid-note bow changes moved with their note; a ring past 64-bit time saturates.</summary>
        private static long[]? ShiftChanges(long[]? changes, long shift)
        {
            if (changes == null || shift == 0) return changes;
            var moved = new long[changes.Length];
            for (int i = 0; i < changes.Length; i++) moved[i] = AddRing(changes[i], shift);
            return moved;
        }
    }
}
