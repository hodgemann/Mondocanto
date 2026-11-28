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

    /// <summary>One voice. It stays silent until the performance intensity reaches <see cref="EnterAtLevel"/>.</summary>
    public sealed class Voice
    {
        public string Id;
        public Timbre Timbre;
        public int EnterAtLevel;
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
    /// A phrase mark. Dynamics are parts per thousand of the written velocity (1000 leaves the note as written).
    /// There is no upper bound: 2000 is twice as loud as written.
    /// </summary>
    public sealed class PhraseMark
    {
        public long Start;
        public long End;
        public int DynamicFromPerMille = 1000;
        public int DynamicToPerMille = 1000;
    }

    /// <summary>
    /// A score in integer musical time. <see cref="Divisions"/> is ticks per quarter note.
    /// <see cref="LengthTicks"/> is the written length; 0 means "through the last note or phrase".
    /// </summary>
    public sealed class Score
    {
        public string Id;
        public string Title;
        public int Divisions;
        public int BeatsPerBar = 4;
        public int TempoBpm;
        public long LengthTicks;
        public Voice[] Voices = Array.Empty<Voice>();
        public ScoreNote[] Notes = Array.Empty<ScoreNote>();
        public PhraseMark[] Phrases = Array.Empty<PhraseMark>();
    }
}
