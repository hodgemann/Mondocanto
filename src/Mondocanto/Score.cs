// Copyright 2026 🪿 MAXIMUM GOOSE LABORATORY
// SPDX-License-Identifier: Apache-2.0

using System;

namespace Mondocanto
{
    public enum Timbre
    {
        Piano = 0,
        Strings = 1,
        Horn = 2,
        Bell = 3,
    }

    public enum Articulation
    {
        Sustain = 0,
        Legato = 1,
        Tenuto = 2,
        Staccato = 3,
        Accent = 4,
    }

    /// <summary>
    /// Which hand of the one pianist plays a piano voice. Auto lets the hand planner split each
    /// onset by pitch: the left hand takes the low keys and the right hand the high ones.
    /// </summary>
    public enum PianoHand
    {
        Auto = 0,
        Left = 1,
        Right = 2,
    }

    /// <summary>One voice. It stays silent until the performance intensity reaches <see cref="EnterAtLevel"/>.</summary>
    public sealed class Voice
    {
        public string? Id;
        public Timbre Timbre;
        public int EnterAtLevel;
        /// <summary>Onset priority. At a shared attack the highest rank speaks first; 0 is the page.</summary>
        public int Priority;
        /// <summary>
        /// The hand that plays a piano voice. Every piano voice of a score belongs to one pianist
        /// with two hands. Only piano voices may name a hand.
        /// </summary>
        public PianoHand Hand;
    }

    /// <summary>A written note. Pitch and velocity use the MIDI ranges. Time is in score ticks.</summary>
    public sealed class ScoreNote
    {
        public int Voice;
        public int Pitch;
        public long Start;
        public long Duration;
        public int Velocity = 80;
        public Articulation Articulation;
    }

    /// <summary>
    /// A phrase mark. Dynamics are parts per thousand of the written velocity. 1000 leaves the note as written.
    /// 2000 is twice as loud as written.
    /// </summary>
    public sealed class PhraseMark
    {
        public long Start;
        public long End;
        public int DynamicFromPerMille = 1000;
        public int DynamicToPerMille = 1000;
    }

    /// <summary>
    /// A sustain pedal for piano voices. A piano note whose written release falls inside the
    /// window rings until the pedal's End (the latest End of any covering pedal); a note that
    /// ended before the pedal stays silent. A restrike of the same pitch damps the previous
    /// note at the new attack. <see cref="Voice"/> is a voice index, or -1 for every piano voice.
    /// End may pass the written length: the ring is part of the performance.
    /// </summary>
    public sealed class PedalMark
    {
        public long Start;
        public long End;
        public int Voice = -1;
    }

    /// <summary>
    /// A written tempo change, in parts per thousand of the written tempo. 1000 is as written,
    /// 500 is half speed, 2000 is twice as fast. It ramps linearly from Start to End. It is part
    /// of the page, so it applies at every expression, including 0. Overlapping marks follow the
    /// phrase winner: the later start wins, and the longer span breaks a tie.
    /// </summary>
    public sealed class TempoMark
    {
        public long Start;
        public long End;
        public int FromPerMille = 1000;
        public int ToPerMille = 1000;
    }

    /// <summary>
    /// A score in integer musical time. <see cref="Divisions"/> is ticks per quarter note.
    /// <see cref="LengthTicks"/> is the written length; 0 means "through the last note, phrase or tempo mark".
    /// </summary>
    public sealed class Score
    {
        public string? Id;
        public string? Title;
        public int Divisions;
        public int BeatsPerBar = 4;
        public int TempoBpm;
        public long LengthTicks;
        public Voice[] Voices = Array.Empty<Voice>();
        public ScoreNote[] Notes = Array.Empty<ScoreNote>();
        public PhraseMark[] Phrases = Array.Empty<PhraseMark>();
        public TempoMark[] TempoMarks = Array.Empty<TempoMark>();
        public PedalMark[] Pedals = Array.Empty<PedalMark>();
    }
}
