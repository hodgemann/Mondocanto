// Copyright 2026 🪿 MAXIMUM GOOSE LABORATORY
// SPDX-License-Identifier: Apache-2.0

using Mondocanto;

namespace Mondocanto.Tests;

public class PitchTests
{
    [TestCase("C4", 60)]
    [TestCase("A4", 69)]
    [TestCase("F#3", 54)]
    [TestCase("Bb2", 46)]
    [TestCase("C-1", 0)]
    public void Names_RoundTrip(string name, int midi)
    {
        Assert.That(Pitch.TryParse(name, out int parsed), Is.True);
        Assert.That(parsed, Is.EqualTo(midi));
        Assert.That(Pitch.TryParse(Pitch.Name(midi), out int again), Is.True);
        Assert.That(again, Is.EqualTo(midi));
    }

    [Test]
    public void Rejects_Pitches_Outside_Midi()
    {
        Assert.That(Pitch.TryParse("C10", out _), Is.False);
        Assert.That(Pitch.TryParse("H4", out _), Is.False);
    }
}

public class PerformerTests
{
    [Test]
    public void ExpressionZero_IsMetronomic_And_BlockChords()
    {
        Realization a = Play(Meter(), Plan(0, seed: 1));
        Realization b = Play(Meter(), Plan(0, seed: 99));
        Assert.That(a.Notes.Length, Is.EqualTo(3));
        Assert.That(Starts(a, 60), Is.EqualTo(Starts(b, 60)));
        // 60 bpm, so one quarter (4 ticks) is one second, which is `rate` samples.
        Assert.That(Starts(a, 64) - Starts(a, 60), Is.EqualTo(1000));
        Assert.That(Starts(a, 67), Is.EqualTo(Starts(a, 60)));
    }

    [Test]
    public void ChordRoll_Scales_With_Expression_And_Rises_With_Pitch()
    {
        Realization full = Play(Meter(), Plan(100, rate: 10000));
        Realization more = Play(Meter(), Plan(200, rate: 10000));
        long low = Starts(full, 60);
        long high = Starts(full, 67);
        Assert.That(high - low, Is.EqualTo(400));
        Assert.That(Starts(more, 67) - Starts(more, 60), Is.EqualTo(800));
    }

    [Test]
    public void Seeds_Change_The_Phrase_But_Not_The_Pitches()
    {
        var score = Meter();
        score.Phrases = new[] { new PhraseMark { Start = 0, End = 16, DynamicFromPerMille = 1000, DynamicToPerMille = 1000 } };
        Realization one = Play(score, Plan(100, seed: 1, rate: 8000));
        Realization two = Play(score, Plan(100, seed: 2, rate: 8000));
        Assert.That(Pitches(one), Is.EqualTo(Pitches(two)));
        Assert.That(Starts(one, 64), Is.Not.EqualTo(Starts(two, 64)));
    }

    [Test]
    public void Written_Tempo_Mark_Applies_At_Expression_Zero()
    {
        var score = Meter();
        score.LengthTicks = 8;
        score.TempoMarks = new[] { new TempoMark { Start = 0, End = 8, FromPerMille = 500, ToPerMille = 500 } };
        Realization made = Play(score, Plan(0));
        // 60 bpm, 4 divisions, rate 1000: one tick is 250 samples as written, 500 at half speed.
        Assert.That(Starts(made, 64), Is.EqualTo(2000));
    }

    [Test]
    public void A_Tempo_Ramp_Moves_Later_Attacks()
    {
        var score = Meter();
        var notes = new List<ScoreNote>(score.Notes);
        notes.Add(new ScoreNote { Voice = 0, Pitch = 72, Start = 8, Duration = 4, Velocity = 80 });
        score.Notes = notes.ToArray();
        Realization plain = Play(score, Plan(0));
        score.TempoMarks = new[] { new TempoMark { Start = 4, End = 16, FromPerMille = 1000, ToPerMille = 500 } };
        Realization slowed = Play(score, Plan(0));
        Assert.That(Starts(slowed, 64), Is.EqualTo(Starts(plain, 64)));
        Assert.That(Starts(slowed, 72), Is.GreaterThan(Starts(plain, 72)));
    }

    [Test]
    public void A_Tempo_Ramp_Carries_The_Remainder()
    {
        var score = Meter();
        var notes = new List<ScoreNote>(score.Notes);
        notes.Add(new ScoreNote { Voice = 0, Pitch = 72, Start = 2, Duration = 4, Velocity = 80 });
        score.Notes = notes.ToArray();
        score.TempoMarks = new[] { new TempoMark { Start = 0, End = 2, FromPerMille = 300, ToPerMille = 1100 } };
        Realization made = Play(score, Plan(0));
        // Tick 0 at 300 per-mille, tick 1 at 700: numerators 200000000 and 85714285 against
        // denominator 240000, so the attack at tick 2 is floor(285714285 / 240000) = 1190.
        Assert.That(Starts(made, 72), Is.EqualTo(1190));
    }

    [Test]
    public void Overlapping_Tempo_Marks_Use_The_Later_Start()
    {
        var score = Meter();
        score.LengthTicks = 8;
        score.TempoMarks = new[]
        {
            new TempoMark { Start = 0, End = 8, FromPerMille = 2000, ToPerMille = 2000 },
            new TempoMark { Start = 2, End = 6, FromPerMille = 500, ToPerMille = 500 },
        };
        Realization made = Play(score, Plan(0));
        // Ticks 0-1 at double speed (125 samples), ticks 2-3 at half speed (500).
        Assert.That(Starts(made, 64), Is.EqualTo(2 * 125 + 2 * 500));
    }

    [Test]
    public void Rubato_And_Written_Tempo_Multiply()
    {
        var score = Meter();
        score.Phrases = new[] { new PhraseMark { Start = 0, End = 16 } };
        score.TempoMarks = new[] { new TempoMark { Start = 0, End = 16, FromPerMille = 500, ToPerMille = 500 } };
        Realization tempoOnly = Play(score, Plan(0));
        Realization both = Play(score, Plan(100));
        // The mid-phrase push rides on top of the written half-speed.
        Assert.That(Starts(both, 64), Is.LessThan(Starts(tempoOnly, 64)));
    }

    [Test]
    public void Bad_Tempo_Marks_Are_Diagnostics()
    {
        var issues = new List<string>();
        var score = Meter();
        score.TempoMarks = new[] { new TempoMark { Start = 0, End = 8, FromPerMille = 0, ToPerMille = 1000 } };
        Realization made = Performer.Realize(score, Plan(0), issues);
        Assert.That(string.Join("\n", issues), Does.Contain("music.tempo"));
        Assert.That(made.Notes, Is.Empty);

        issues.Clear();
        score = Meter();
        score.TempoMarks = new[] { new TempoMark { Start = 4, End = 4, FromPerMille = 1000, ToPerMille = 1000 } };
        made = Performer.Realize(score, Plan(0), issues);
        Assert.That(string.Join("\n", issues), Does.Contain("music.tempo"));
        Assert.That(made.Notes, Is.Empty);
    }

    [Test]
    public void Huge_Tempo_Overflow_Is_A_Diagnostic()
    {
        var score = Meter();
        score.Phrases = new[] { new PhraseMark { Start = 0, End = 16 } };
        score.TempoMarks = new[] { new TempoMark { Start = 0, End = 16, FromPerMille = 1, ToPerMille = 1 } };
        var issues = new List<string>();
        Realization made = Performer.Realize(score, Plan(int.MaxValue, rate: int.MaxValue), issues);
        Assert.That(string.Join("\n", issues), Does.Contain("music.tempo"));
        Assert.That(made.Notes, Is.Empty);
    }

    [Test]
    public void Pedal_Extends_Piano_Ring_At_Expression_Zero()
    {
        var score = Meter();
        score.LengthTicks = 8;
        score.Pedals = new[] { new PedalMark { Start = 0, End = 8 } };
        Realization made = Play(score, Plan(0));
        RealizedNote first = Note(made, 60);
        Assert.That(first.EndSample, Is.EqualTo(2000));
        Assert.That(first.DecayEndSample, Is.EqualTo(2000));
    }

    [Test]
    public void Pedal_Voice_Scope_Leaves_Other_Voices_Dry()
    {
        var score = new Score
        {
            Id = "scope",
            Divisions = 4,
            BeatsPerBar = 4,
            TempoBpm = 60,
            LengthTicks = 8,
            Voices = new[]
            {
                new Voice { Id = "bass", Timbre = Timbre.Piano },
                new Voice { Id = "melody", Timbre = Timbre.Piano },
                new Voice { Id = "strings", Timbre = Timbre.Strings },
            },
            Notes = new[]
            {
                new ScoreNote { Voice = 0, Pitch = 38, Start = 0, Duration = 4, Velocity = 80 },
                new ScoreNote { Voice = 1, Pitch = 62, Start = 0, Duration = 4, Velocity = 80 },
                new ScoreNote { Voice = 2, Pitch = 50, Start = 0, Duration = 4, Velocity = 80 },
            },
            Pedals = new[] { new PedalMark { Start = 0, End = 8, Voice = 0 } },
        };
        Realization made = Play(score, Plan(0));
        Assert.That(Note(made, 38).EndSample, Is.EqualTo(2000));
        Assert.That(Note(made, 62).EndSample, Is.EqualTo(1000));
        Assert.That(Note(made, 50).EndSample, Is.EqualTo(1000));
    }

    [Test]
    public void Restrike_Damps_The_Previous_Piano_Note()
    {
        var score = Meter();
        score.LengthTicks = 8;
        score.Notes = new[]
        {
            new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 4, Velocity = 80 },
            new ScoreNote { Voice = 0, Pitch = 60, Start = 4, Duration = 4, Velocity = 80 },
        };
        score.Pedals = new[] { new PedalMark { Start = 0, End = 8 } };
        Realization made = Play(score, Plan(0));
        RealizedNote first = made.Notes[0];
        RealizedNote second = made.Notes[1];
        Assert.That(first.EndSample, Is.EqualTo(second.StartSample));
        Assert.That(first.DecayEndSample, Is.EqualTo(2000));
        Assert.That(second.EndSample, Is.EqualTo(2000));
    }

    [Test]
    public void Staccato_Under_Pedal_Still_Rings()
    {
        var score = Meter();
        score.LengthTicks = 8;
        score.Notes = new[]
        {
            new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 4, Velocity = 80, Articulation = Articulation.Staccato },
        };
        score.Pedals = new[] { new PedalMark { Start = 0, End = 8 } };
        Realization made = Play(score, Plan(0));
        Assert.That(Note(made, 60).EndSample, Is.EqualTo(2000));
    }

    [Test]
    public void Pedal_Ring_May_Pass_The_Written_Length()
    {
        var score = Meter();
        score.LengthTicks = 4;
        score.Notes = new[]
        {
            new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 4, Velocity = 80 },
        };
        score.Pedals = new[] { new PedalMark { Start = 0, End = 8 } };
        Realization made = Play(score, Plan(0));
        Assert.That(Note(made, 60).EndSample, Is.EqualTo(2000));
        Assert.That(made.LengthSamples, Is.EqualTo(2000));
    }

    [Test]
    public void Staccato_Coverage_Uses_The_Written_Release()
    {
        var score = Meter();
        score.LengthTicks = 12;
        score.Notes = new[]
        {
            new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 8, Velocity = 80, Articulation = Articulation.Staccato },
        };
        // The halved release (tick 4) is outside the window; the written release (tick 8) is inside.
        score.Pedals = new[] { new PedalMark { Start = 6, End = 12 } };
        Realization made = Play(score, Plan(0));
        Assert.That(Note(made, 60).EndSample, Is.EqualTo(3000));
    }

    [Test]
    public void Legato_Under_Pedal_Rings_Past_The_Next_Onset()
    {
        var score = Meter();
        score.LengthTicks = 8;
        score.Notes = new[]
        {
            new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 4, Velocity = 80, Articulation = Articulation.Legato },
            new ScoreNote { Voice = 0, Pitch = 64, Start = 4, Duration = 4, Velocity = 80 },
        };
        score.Pedals = new[] { new PedalMark { Start = 0, End = 8 } };
        Assert.That(Note(Play(score, Plan(0)), 60).EndSample, Is.EqualTo(2000));
        // At expression 100 the ring still governs: the lengths pass leaves a pedaled note alone.
        Assert.That(Note(Play(score, Plan(100)), 60).EndSample, Is.EqualTo(2000));
    }

    [Test]
    public void A_Dry_Same_Pitch_Overlap_Is_Damped()
    {
        var score = Meter();
        score.LengthTicks = 8;
        score.Notes = new[]
        {
            new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 8, Velocity = 80 },
            new ScoreNote { Voice = 0, Pitch = 60, Start = 4, Duration = 4, Velocity = 80 },
        };
        Realization made = Play(score, Plan(0));
        Assert.That(made.Notes[0].EndSample, Is.EqualTo(made.Notes[1].StartSample));
        Assert.That(made.Notes[0].DecayEndSample, Is.EqualTo(2000));
    }

    [Test]
    public void An_Equal_Start_Unison_Is_Not_Damped()
    {
        var score = new Score
        {
            Id = "unison",
            Divisions = 4,
            BeatsPerBar = 4,
            TempoBpm = 60,
            LengthTicks = 8,
            Voices = new[]
            {
                new Voice { Id = "a", Timbre = Timbre.Piano },
                new Voice { Id = "b", Timbre = Timbre.Piano },
            },
            Notes = new[]
            {
                new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 4, Velocity = 80 },
                new ScoreNote { Voice = 1, Pitch = 60, Start = 0, Duration = 4, Velocity = 80 },
            },
            Pedals = new[] { new PedalMark { Start = 0, End = 8 } },
        };
        Realization made = Play(score, Plan(0));
        Assert.That(made.Notes[0].EndSample, Is.EqualTo(2000));
        Assert.That(made.Notes[1].EndSample, Is.EqualTo(2000));
    }

    [Test]
    public void Pedal_Coverage_Is_Half_Open()
    {
        var score = Meter();
        score.LengthTicks = 12;
        score.Notes = new[]
        {
            // Written release 4 sits on the downbeat: caught, rings to 8.
            new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 4, Velocity = 80 },
            // Written release 8 sits on the up: dry. Staccato makes the difference observable.
            new ScoreNote { Voice = 0, Pitch = 64, Start = 0, Duration = 8, Velocity = 80, Articulation = Articulation.Staccato },
        };
        score.Pedals = new[] { new PedalMark { Start = 4, End = 8 } };
        Realization made = Play(score, Plan(0));
        Assert.That(Note(made, 60).EndSample, Is.EqualTo(2000));
        Assert.That(Note(made, 64).EndSample, Is.EqualTo(1000));
    }

    [Test]
    public void Bad_Pedals_Are_Diagnostics()
    {
        var issues = new List<string>();
        var score = Meter();
        score.Pedals = new[] { new PedalMark { Start = 0, End = 8, Voice = 5 } };
        Realization made = Performer.Realize(score, Plan(0), issues);
        Assert.That(string.Join("\n", issues), Does.Contain("music.pedal"));
        Assert.That(made.Notes, Is.Empty);

        issues.Clear();
        score = Meter();
        score.Pedals = new[] { new PedalMark { Start = 4, End = 4 } };
        made = Performer.Realize(score, Plan(0), issues);
        Assert.That(string.Join("\n", issues), Does.Contain("music.pedal"));
        Assert.That(made.Notes, Is.Empty);

        issues.Clear();
        score = Meter();
        score.Voices = new[] { new Voice { Id = "s", Timbre = Timbre.Strings } };
        score.Notes = new[] { new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 4, Velocity = 80 } };
        score.Pedals = new[] { new PedalMark { Start = 0, End = 8, Voice = 0 } };
        made = Performer.Realize(score, Plan(0), issues);
        Assert.That(string.Join("\n", issues), Does.Contain("music.pedal"));
        Assert.That(made.Notes, Is.Empty);
    }

    [Test]
    public void Tenuto_Lifts_Velocity_With_Expression()
    {
        var score = Meter();
        score.Notes[0].Articulation = Articulation.Tenuto;
        score.Notes[0].Velocity = 80;
        Assert.That(Note(Play(score, Plan(100)), 60).Velocity, Is.EqualTo(84));
        Assert.That(Note(Play(score, Plan(0)), 60).Velocity, Is.EqualTo(80));
        // Level 1 plays closer to the page: response 847 scales the lift to 42, so 80 -> 83.
        Assert.That(Note(Play(score, Plan(100, level: 1)), 60).Velocity, Is.EqualTo(83));
    }

    [Test]
    public void Voicing_Boosts_Top_And_Cuts_Inner()
    {
        var score = new Score
        {
            Id = "chord",
            Divisions = 4,
            BeatsPerBar = 4,
            TempoBpm = 60,
            LengthTicks = 4,
            Voices = new[] { new Voice { Id = "p", Timbre = Timbre.Piano } },
            Notes = new[]
            {
                new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 4, Velocity = 80 },
                new ScoreNote { Voice = 0, Pitch = 64, Start = 0, Duration = 4, Velocity = 80 },
                new ScoreNote { Voice = 0, Pitch = 67, Start = 0, Duration = 4, Velocity = 80 },
            },
        };
        Realization full = Play(score, Plan(100));
        Assert.That(Note(full, 60).Velocity, Is.EqualTo(80));
        Assert.That(Note(full, 64).Velocity, Is.EqualTo(75));
        Assert.That(Note(full, 67).Velocity, Is.EqualTo(89));
        Realization page = Play(score, Plan(0));
        Assert.That(Note(page, 60).Velocity, Is.EqualTo(80));
        Assert.That(Note(page, 64).Velocity, Is.EqualTo(80));
        Assert.That(Note(page, 67).Velocity, Is.EqualTo(80));
    }

    [Test]
    public void Voicing_Ranks_Piano_Only()
    {
        var score = new Score
        {
            Id = "mixed",
            Divisions = 4,
            BeatsPerBar = 4,
            TempoBpm = 60,
            LengthTicks = 4,
            Voices = new[]
            {
                new Voice { Id = "p", Timbre = Timbre.Piano },
                new Voice { Id = "b", Timbre = Timbre.Bell },
            },
            Notes = new[]
            {
                new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 4, Velocity = 80 },
                new ScoreNote { Voice = 0, Pitch = 64, Start = 0, Duration = 4, Velocity = 80 },
                // The bell is the highest pitch but must not take the top boost from the piano.
                new ScoreNote { Voice = 1, Pitch = 84, Start = 0, Duration = 4, Velocity = 80 },
            },
        };
        Realization made = Play(score, Plan(100));
        Assert.That(Note(made, 60).Velocity, Is.EqualTo(80));
        Assert.That(Note(made, 64).Velocity, Is.EqualTo(89));
        Assert.That(Note(made, 84).Velocity, Is.EqualTo(80));
    }

    [Test]
    public void Huge_Expression_Voicing_Clamps_Instead_Of_Throwing()
    {
        var score = new Score
        {
            Id = "huge-voicing",
            Divisions = 4,
            BeatsPerBar = 4,
            TempoBpm = 60,
            LengthTicks = 4,
            Voices = new[] { new Voice { Id = "p", Timbre = Timbre.Piano } },
            Notes = new[]
            {
                new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 4, Velocity = 127 },
                new ScoreNote { Voice = 0, Pitch = 64, Start = 0, Duration = 4, Velocity = 127 },
                new ScoreNote { Voice = 0, Pitch = 67, Start = 0, Duration = 4, Velocity = 127 },
            },
            Phrases = new[] { new PhraseMark { Start = 0, End = 4, DynamicFromPerMille = 2000000, DynamicToPerMille = 2000000 } },
        };
        var issues = new List<string>();
        Realization made = Performer.Realize(score, Plan(int.MaxValue), issues);
        Assert.That(issues, Is.Empty, string.Join("; ", issues));
        foreach (RealizedNote note in made.Notes)
            Assert.That(note.Velocity, Is.InRange(0, int.MaxValue));
    }

    [Test]
    public void Agogic_Accent_Lengthens_In_Samples()
    {
        var score = Meter();
        score.LengthTicks = 4;
        score.Notes = new[]
        {
            new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 4, Velocity = 80, Articulation = Articulation.Accent },
        };
        Realization made = Play(score, Plan(100));
        // 1000 sounding samples, +6% at expression 100.
        Assert.That(Note(made, 60).EndSample, Is.EqualTo(1060));
        Assert.That(Note(made, 60).DecayEndSample, Is.EqualTo(1060));
        Assert.That(Note(Play(score, Plan(0)), 60).EndSample, Is.EqualTo(1000));
    }

    [Test]
    public void Legato_Extension_Works_On_Short_Notes()
    {
        var score = Meter();
        score.LengthTicks = 8;
        score.Notes = new[]
        {
            new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 2, Velocity = 80, Articulation = Articulation.Legato },
            new ScoreNote { Voice = 0, Pitch = 64, Start = 4, Duration = 4, Velocity = 80 },
        };
        Realization made = Play(score, Plan(100));
        // 500 sounding samples, +2% = 10, under the next onset at 1000.
        Assert.That(Note(made, 60).EndSample, Is.EqualTo(510));
        Assert.That(Note(Play(score, Plan(0)), 60).EndSample, Is.EqualTo(500));
    }

    [Test]
    public void Legato_Extension_Overlaps_The_Next_Onset()
    {
        var score = Meter();
        score.LengthTicks = 8;
        score.Notes = new[]
        {
            new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 4, Velocity = 80, Articulation = Articulation.Legato },
            new ScoreNote { Voice = 0, Pitch = 64, Start = 4, Duration = 4, Velocity = 80 },
        };
        Realization made = Play(score, Plan(100));
        // The finger holds 2% past the written release, overlapping the next attack at 1000.
        Assert.That(Note(made, 60).EndSample, Is.EqualTo(1020));
    }

    [Test]
    public void Melody_Lead_Delays_Lower_Priority()
    {
        var score = new Score
        {
            Id = "lead",
            Divisions = 4,
            BeatsPerBar = 4,
            TempoBpm = 60,
            LengthTicks = 4,
            Voices = new[]
            {
                new Voice { Id = "bass", Timbre = Timbre.Piano, Priority = 0 },
                new Voice { Id = "mid", Timbre = Timbre.Strings, Priority = 1 },
                new Voice { Id = "top", Timbre = Timbre.Piano, Priority = 2 },
            },
            Notes = new[]
            {
                new ScoreNote { Voice = 0, Pitch = 38, Start = 0, Duration = 4, Velocity = 80 },
                new ScoreNote { Voice = 1, Pitch = 50, Start = 0, Duration = 4, Velocity = 80 },
                new ScoreNote { Voice = 2, Pitch = 62, Start = 0, Duration = 4, Velocity = 80 },
            },
        };
        Realization made = Play(score, Plan(100, rate: 10000));
        // 20 ms per rank at rate 10000 is 200 samples.
        Assert.That(Note(made, 62).StartSample, Is.EqualTo(0));
        Assert.That(Note(made, 50).StartSample, Is.EqualTo(200));
        Assert.That(Note(made, 38).StartSample, Is.EqualTo(400));
        Realization page = Play(score, Plan(0, rate: 10000));
        Assert.That(Note(page, 62).StartSample, Is.EqualTo(0));
        Assert.That(Note(page, 50).StartSample, Is.EqualTo(0));
        Assert.That(Note(page, 38).StartSample, Is.EqualTo(0));
    }

    [Test]
    public void The_Top_Tier_Rolls_Together()
    {
        var score = new Score
        {
            Id = "top-roll",
            Divisions = 4,
            BeatsPerBar = 4,
            TempoBpm = 60,
            LengthTicks = 4,
            Voices = new[]
            {
                new Voice { Id = "bass", Timbre = Timbre.Piano, Priority = 0 },
                new Voice { Id = "top", Timbre = Timbre.Piano, Priority = 2 },
            },
            Notes = new[]
            {
                new ScoreNote { Voice = 0, Pitch = 38, Start = 0, Duration = 4, Velocity = 80 },
                new ScoreNote { Voice = 1, Pitch = 62, Start = 0, Duration = 4, Velocity = 80 },
                new ScoreNote { Voice = 1, Pitch = 69, Start = 0, Duration = 4, Velocity = 80 },
            },
        };
        Realization made = Play(score, Plan(100, rate: 10000));
        // The top tier rolls across 40 ms = 400 samples at the written time; the bass waits two ranks.
        Assert.That(Note(made, 62).StartSample, Is.EqualTo(0));
        Assert.That(Note(made, 69).StartSample, Is.EqualTo(400));
        Assert.That(Note(made, 38).StartSample, Is.EqualTo(400));
    }

    [Test]
    public void A_Negative_Priority_Rank_Does_Not_Wrap()
    {
        var score = new Score
        {
            Id = "neg-rank",
            Divisions = 4,
            BeatsPerBar = 4,
            TempoBpm = 60,
            LengthTicks = 4,
            Voices = new[]
            {
                new Voice { Id = "low", Timbre = Timbre.Piano, Priority = int.MinValue },
                new Voice { Id = "top", Timbre = Timbre.Piano, Priority = 0 },
            },
            Notes = new[]
            {
                new ScoreNote { Voice = 0, Pitch = 38, Start = 0, Duration = 4, Velocity = 80 },
                new ScoreNote { Voice = 1, Pitch = 62, Start = 0, Duration = 4, Velocity = 80 },
            },
        };
        var issues = new List<string>();
        Realization made = Performer.Realize(score, Plan(100, rate: 10000), issues);
        Assert.That(issues, Is.Empty, string.Join("; ", issues));
        // The gap is 2147483648 ranks, widened to long: the low note lands late, never early.
        Assert.That(Note(made, 62).StartSample, Is.EqualTo(0));
        Assert.That(Note(made, 38).StartSample, Is.EqualTo(200L * 2147483648L));
    }

    [Test]
    public void Huge_Priority_Gap_Is_A_Diagnostic()
    {
        var score = new Score
        {
            Id = "huge-rank",
            Divisions = 4,
            BeatsPerBar = 4,
            TempoBpm = 60,
            LengthTicks = 4,
            Voices = new[]
            {
                new Voice { Id = "low", Timbre = Timbre.Piano, Priority = 0 },
                new Voice { Id = "top", Timbre = Timbre.Piano, Priority = int.MaxValue },
            },
            Notes = new[]
            {
                new ScoreNote { Voice = 0, Pitch = 38, Start = 0, Duration = 4, Velocity = 80 },
                new ScoreNote { Voice = 1, Pitch = 62, Start = 0, Duration = 4, Velocity = 80 },
            },
        };
        var issues = new List<string>();
        Realization made = Performer.Realize(score, Plan(int.MaxValue, rate: 48000), issues);
        Assert.That(string.Join("\n", issues), Does.Contain("melody lead does not fit"));
        Assert.That(made.Notes, Is.Empty);
    }

    [Test]
    public void Roll_Width_Is_Shared_Across_A_Phrase_And_Varies_By_Seed()
    {
        var score = new Score
        {
            Id = "roll-phrase",
            Divisions = 4,
            BeatsPerBar = 4,
            TempoBpm = 60,
            LengthTicks = 16,
            Voices = new[] { new Voice { Id = "p", Timbre = Timbre.Piano } },
            Phrases = new[] { new PhraseMark { Start = 0, End = 16 } },
            Notes = new[]
            {
                new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 4, Velocity = 80 },
                new ScoreNote { Voice = 0, Pitch = 67, Start = 0, Duration = 4, Velocity = 80 },
                new ScoreNote { Voice = 0, Pitch = 60, Start = 8, Duration = 4, Velocity = 80 },
                new ScoreNote { Voice = 0, Pitch = 67, Start = 8, Duration = 4, Velocity = 80 },
            },
        };
        Realization a = Play(score, Plan(100, rate: 10000, seed: 1));
        Realization b = Play(score, Plan(100, rate: 10000, seed: 2));
        long gapA0 = Gap(a, 0), gapA8 = Gap(a, 8), gapB0 = Gap(b, 0);
        // Every chord in the phrase shares one width; a different seed draws a different width.
        Assert.That(gapA0, Is.EqualTo(gapA8));
        Assert.That(gapA0, Is.GreaterThan(0));
        Assert.That(gapA0, Is.Not.EqualTo(gapB0));
    }

    [Test]
    public void Roll_Draw_Order_Is_Keyed_By_Phrase_Not_Onset()
    {
        var score = new Score
        {
            Id = "two-phrase",
            Divisions = 4,
            BeatsPerBar = 4,
            TempoBpm = 60,
            LengthTicks = 16,
            Voices = new[] { new Voice { Id = "p", Timbre = Timbre.Piano } },
            Phrases = new[]
            {
                new PhraseMark { Start = 0, End = 8 },
                new PhraseMark { Start = 8, End = 16 },
            },
            Notes = new[]
            {
                new ScoreNote { Voice = 0, Pitch = 60, Start = 8, Duration = 4, Velocity = 80 },
                new ScoreNote { Voice = 0, Pitch = 67, Start = 8, Duration = 4, Velocity = 80 },
            },
        };
        Realization before = Play(score, Plan(100, rate: 10000, seed: 1));
        long gapBefore = Gap(before, 8);
        // Adding an earlier chord in phrase A must not shift phrase B's draw.
        var notes = new List<ScoreNote>(score.Notes);
        notes.Add(new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 4, Velocity = 80 });
        notes.Add(new ScoreNote { Voice = 0, Pitch = 67, Start = 0, Duration = 4, Velocity = 80 });
        score.Notes = notes.ToArray();
        Realization after = Play(score, Plan(100, rate: 10000, seed: 1));
        Assert.That(Gap(after, 8), Is.EqualTo(gapBefore));
    }

    [Test]
    public void Phraseless_Roll_Keeps_The_Base_Width()
    {
        var score = Meter();
        Realization a = Play(score, Plan(100, rate: 10000, seed: 1));
        Realization b = Play(score, Plan(100, rate: 10000, seed: 2));
        Assert.That(Note(a, 67).StartSample - Note(a, 60).StartSample, Is.EqualTo(400));
        Assert.That(Note(b, 67).StartSample - Note(b, 60).StartSample, Is.EqualTo(400));
    }

    private static long Gap(Realization made, long tick)
    {
        long low = 0, high = 0;
        foreach (RealizedNote n in made.Notes)
        {
            if (n.Tick != tick) continue;
            if (n.Pitch == 60) low = n.StartSample;
            if (n.Pitch == 67) high = n.StartSample;
        }
        return high - low;
    }

    [Test]
    public void Isolating_Roll_Keeps_The_Page_In_Time()
    {
        var score = Meter();
        score.Phrases = new[] { new PhraseMark { Start = 0, End = 16 } };
        var plan = Plan(100, rate: 10000);
        plan.Gestures = HouseGestures.Roll;
        Realization made = Play(score, plan);
        // Rubato off: tick 4 is exactly 10000 samples. Roll on: the chord is spread. Voicing off.
        Assert.That(Starts(made, 64), Is.EqualTo(10000));
        Assert.That(Note(made, 67).StartSample, Is.GreaterThan(Note(made, 60).StartSample));
        Assert.That(Note(made, 67).Velocity, Is.EqualTo(70));
    }

    [Test]
    public void Gesture_None_Keeps_Written_Marks()
    {
        var score = new Score
        {
            Id = "none-page",
            Divisions = 4,
            BeatsPerBar = 4,
            TempoBpm = 60,
            LengthTicks = 8,
            Voices = new[] { new Voice { Id = "p", Timbre = Timbre.Piano } },
            Phrases = new[] { new PhraseMark { Start = 0, End = 8 } },
            TempoMarks = new[] { new TempoMark { Start = 0, End = 8, FromPerMille = 500, ToPerMille = 500 } },
            Pedals = new[] { new PedalMark { Start = 0, End = 8 } },
            Notes = new[]
            {
                new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 4, Velocity = 80, Articulation = Articulation.Tenuto },
                new ScoreNote { Voice = 0, Pitch = 64, Start = 0, Duration = 4, Velocity = 80, Articulation = Articulation.Accent },
                new ScoreNote { Voice = 0, Pitch = 67, Start = 4, Duration = 4, Velocity = 80, Articulation = Articulation.Staccato },
            },
        };
        var plan = Plan(100);
        plan.Gestures = HouseGestures.None;
        Realization made = Play(score, plan);
        // Written half-speed: tick 4 at 2000; the pedal rings the tenuto to tick 8 = 4000.
        Assert.That(Starts(made, 67), Is.EqualTo(2000));
        Assert.That(Note(made, 60).EndSample, Is.EqualTo(4000));
        // Tenuto lift and voicing off; the written accent x1.15 stays.
        Assert.That(Note(made, 60).Velocity, Is.EqualTo(80));
        Assert.That(Note(made, 64).Velocity, Is.EqualTo(92));
        // Staccato halving stays: release 8 is outside the pedal, so it ends at tick 6 = 3000.
        Assert.That(Note(made, 67).EndSample, Is.EqualTo(3000));
    }

    [Test]
    public void Lead_Only_Separates_Ranks_And_Roll_Only_Spreads_Chords()
    {
        var score = new Score
        {
            Id = "lead-chord",
            Divisions = 4,
            BeatsPerBar = 4,
            TempoBpm = 60,
            LengthTicks = 4,
            Voices = new[]
            {
                new Voice { Id = "low", Timbre = Timbre.Piano, Priority = 0 },
                new Voice { Id = "top", Timbre = Timbre.Piano, Priority = 1 },
            },
            Notes = new[]
            {
                new ScoreNote { Voice = 0, Pitch = 38, Start = 0, Duration = 4, Velocity = 80 },
                new ScoreNote { Voice = 1, Pitch = 60, Start = 0, Duration = 4, Velocity = 80 },
                new ScoreNote { Voice = 1, Pitch = 67, Start = 0, Duration = 4, Velocity = 80 },
            },
        };
        var lead = Plan(50, rate: 10000);
        lead.Gestures = HouseGestures.Lead;
        Realization a = Play(score, lead);
        // 10 ms per rank: the top chord stays together at 0, the low rank waits 100 samples.
        Assert.That(Note(a, 60).StartSample, Is.EqualTo(0));
        Assert.That(Note(a, 67).StartSample, Is.EqualTo(0));
        Assert.That(Note(a, 38).StartSample, Is.EqualTo(100));
        var roll = Plan(100, rate: 10000);
        roll.Gestures = HouseGestures.Roll;
        Realization b = Play(score, roll);
        // Lead off: the low rank is not delayed; roll spreads the top chord.
        Assert.That(Note(b, 38).StartSample, Is.EqualTo(0));
        Assert.That(Note(b, 60).StartSample, Is.EqualTo(0));
        Assert.That(Note(b, 67).StartSample, Is.GreaterThan(0));
    }

    [Test]
    public void Phrase_Dynamics_And_Accent_Scale_Velocity()
    {
        var score = Meter();
        score.Phrases = new[] { new PhraseMark { Start = 0, End = 100, DynamicFromPerMille = 1000, DynamicToPerMille = 2000 } };
        score.Notes[0].Articulation = Articulation.Accent;
        score.Notes[0].Velocity = 80;
        Realization made = Play(score, Plan(0));
        RealizedNote first = Note(made, 60);
        Assert.That(first.Velocity, Is.EqualTo(92));
    }

    [Test]
    public void Intensity_Brings_Voices_In()
    {
        Score prelude = Repertoire.LanternPrelude();
        int calm = Play(prelude, Plan(0, level: 0, rate: 8000)).Notes.Length;
        int climax = Play(prelude, Plan(0, level: 3, rate: 8000)).Notes.Length;
        Assert.That(calm, Is.GreaterThan(0));
        Assert.That(climax, Is.GreaterThan(calm));
        Assert.That(Play(prelude, Plan(0, level: 0, rate: 8000)).Notes.Any(n => n.Pitch == 86), Is.False);
        Assert.That(Play(prelude, Plan(0, level: 3, rate: 8000)).Notes.Any(n => n.Pitch == 86), Is.True);
        Assert.That(calm, Is.EqualTo(prelude.Notes.Count(n => prelude.Voices[n.Voice].EnterAtLevel <= 0)));
        Assert.That(climax, Is.EqualTo(prelude.Notes.Length));
    }

    [Test]
    public void A_Long_Score_Keeps_Every_Note()
    {
        var notes = new ScoreNote[1000];
        for (int i = 0; i < notes.Length; i++)
            notes[i] = new ScoreNote { Voice = 0, Pitch = 60, Start = i * 2L, Duration = 1, Velocity = 70 };
        var score = new Score
        {
            Id = "long",
            Divisions = 1,
            BeatsPerBar = 4,
            TempoBpm = 120,
            Voices = new[] { new Voice { Id = "p", Timbre = Timbre.Piano } },
            Notes = notes,
        };
        Assert.That(Play(score, Plan(0, rate: 8000)).Notes.Length, Is.EqualTo(1000));
    }

    [Test]
    public void A_Length_Past_The_Old_Cap_Is_Playable()
    {
        // The only length bound is the int-indexed tempo map: 10_000_001 ticks fits one array.
        var score = new Score
        {
            Id = "past-old-cap",
            Divisions = 1,
            BeatsPerBar = 4,
            TempoBpm = 60,
            LengthTicks = 10_000_001,
            Voices = new[] { new Voice { Id = "p", Timbre = Timbre.Piano } },
            Notes = new[] { new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 1, Velocity = 80 } },
        };
        Assert.That(Play(score, Plan(0, rate: 1000)).Notes.Length, Is.EqualTo(1));
    }

    [Test]
    public void Bad_Content_Is_A_Diagnostic()
    {
        var issues = new List<string>();
        Realization made = Performer.Realize(new Score
        {
            Id = "bad",
            Divisions = 1,
            BeatsPerBar = 4,
            TempoBpm = 60,
            Voices = new[] { new Voice { Id = "p" } },
            Notes = new[] { new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 0, Velocity = 80 } },
        }, Plan(0), issues);
        Assert.That(issues, Is.Not.Empty);
        Assert.That(made.Notes, Is.Empty);

        issues.Clear();
        made = Performer.Realize(new Score
        {
            Id = "overflow-note",
            Divisions = 1,
            BeatsPerBar = 4,
            TempoBpm = 60,
            LengthTicks = 4,
            Voices = new[] { new Voice { Id = "p" } },
            Notes = new[] { new ScoreNote { Voice = 0, Pitch = 60, Start = long.MaxValue, Duration = 1, Velocity = 80 } },
        }, Plan(0), issues);
        Assert.That(issues, Is.Not.Empty);
        Assert.That(made.Notes, Is.Empty);

        issues.Clear();
        made = Performer.Realize(new Score
        {
            Id = "overflow-tempo",
            Divisions = int.MaxValue,
            BeatsPerBar = 4,
            TempoBpm = int.MaxValue,
            LengthTicks = 1,
            Voices = new[] { new Voice { Id = "p" } },
            Notes = new[] { new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 1, Velocity = 80 } },
        }, Plan(0), issues);
        Assert.That(string.Join("\n", issues), Does.Contain("music.tempo"));
        Assert.That(made.Notes, Is.Empty);

        issues.Clear();
        made = Performer.Realize(new Score
        {
            Id = "huge-ticks",
            Divisions = 1,
            BeatsPerBar = 4,
            TempoBpm = 60,
            LengthTicks = int.MaxValue,
            Voices = new[] { new Voice { Id = "p" } },
            Notes = new[] { new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 1, Velocity = 80 } },
        }, Plan(0), issues);
        Assert.That(string.Join("\n", issues), Does.Contain("does not fit in one array"));
        Assert.That(made.Notes, Is.Empty);

        issues.Clear();
        made = Performer.Realize(new Score
        {
            Id = "pedal-past-array",
            Divisions = 1,
            BeatsPerBar = 4,
            TempoBpm = 60,
            LengthTicks = int.MaxValue - 1,
            Voices = new[] { new Voice { Id = "p", Timbre = Timbre.Piano } },
            Notes = new[] { new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 1, Velocity = 80 } },
            // The pedal ring raises maxTick past the written length and past the array limit.
            Pedals = new[] { new PedalMark { Start = 0, End = int.MaxValue } },
        }, Plan(0), issues);
        Assert.That(string.Join("\n", issues), Does.Contain("music.length"));
        Assert.That(made.Notes, Is.Empty);

        issues.Clear();
        made = Performer.Realize(new Score
        {
            Id = "huge-barticks-derived-length",
            Divisions = 1_000_000_000,
            BeatsPerBar = 4,
            TempoBpm = 60,
            LengthTicks = 0,
            Voices = new[] { new Voice { Id = "p" } },
            Notes = new[] { new ScoreNote { Voice = 0, Pitch = 60, Start = 5_000_000_000_000, Duration = 1, Velocity = 80 } },
        }, Plan(0), issues);
        Assert.That(string.Join("\n", issues), Does.Contain("music.length"));
        Assert.That(made.Notes, Is.Empty);
    }

    [Test]
    public void Huge_Expression_ChordRoll_Does_Not_Wrap_Negative()
    {
        var score = new Score
        {
            Id = "chord",
            Divisions = 1,
            BeatsPerBar = 4,
            TempoBpm = 60,
            LengthTicks = 4,
            Voices = new[] { new Voice { Id = "p", Timbre = Timbre.Piano } },
            Notes = new[]
            {
                new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 1, Velocity = 80 },
                new ScoreNote { Voice = 0, Pitch = 64, Start = 0, Duration = 1, Velocity = 80 },
                new ScoreNote { Voice = 0, Pitch = 67, Start = 0, Duration = 1, Velocity = 80 },
            },
        };
        var issues = new List<string>();
        Realization made = Performer.Realize(score, Plan(int.MaxValue, rate: 48000), issues);
        if (issues.Count > 0)
        {
            Assert.That(string.Join("\n", issues), Does.Contain("music.tempo"));
            Assert.That(made.Notes, Is.Empty);
        }
        else
        {
            Assert.That(made.Notes.Length, Is.EqualTo(3));
            foreach (RealizedNote note in made.Notes)
            {
                Assert.That(note.StartSample, Is.GreaterThanOrEqualTo(0));
                Assert.That(note.EndSample, Is.GreaterThan(note.StartSample));
            }
        }
    }

    private static Score Meter()
    {
        return new Score
        {
            Id = "meter",
            Divisions = 4,
            BeatsPerBar = 4,
            TempoBpm = 60,
            LengthTicks = 16,
            Voices = new[] { new Voice { Id = "p", Timbre = Timbre.Piano } },
            Notes = new[]
            {
                new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 4, Velocity = 80 },
                new ScoreNote { Voice = 0, Pitch = 67, Start = 0, Duration = 4, Velocity = 70 },
                new ScoreNote { Voice = 0, Pitch = 64, Start = 4, Duration = 4, Velocity = 80 },
            },
        };
    }

    private static PerformancePlan Plan(int expression, int level = 0, int rate = 1000, int seed = 1)
        => new PerformancePlan(seed, level, expression, rate);

    private static Realization Play(Score score, PerformancePlan plan)
    {
        var issues = new List<string>();
        Realization made = Performer.Realize(score, plan, issues);
        Assert.That(issues, Is.Empty, string.Join("; ", issues));
        return made;
    }

    private static long Starts(Realization made, int pitch)
    {
        foreach (RealizedNote note in made.Notes)
            if (note.Pitch == pitch) return note.StartSample;
        Assert.Fail("missing pitch " + pitch);
        return -1;
    }

    private static RealizedNote Note(Realization made, int pitch)
    {
        foreach (RealizedNote note in made.Notes)
            if (note.Pitch == pitch) return note;
        Assert.Fail("missing pitch " + pitch);
        return default;
    }

    private static int[] Pitches(Realization made)
    {
        var pitches = new int[made.Notes.Length];
        for (int i = 0; i < pitches.Length; i++) pitches[i] = made.Notes[i].Pitch;
        Array.Sort(pitches);
        return pitches;
    }
}

public class ConductorTests
{
    [Test]
    public void Skip_And_Remove_Walk_The_Rotation()
    {
        var rotation = new Rotation();
        rotation.Add(Piece("a"));
        rotation.Add(Piece("b"));
        rotation.Add(Piece("c"));
        var conductor = new Conductor(rotation, new PerformancePlan(1, 0, 0, 1000));
        Assert.That(conductor.CurrentId, Is.EqualTo("a"));
        conductor.Skip();
        Assert.That(conductor.CurrentId, Is.EqualTo("b"));
        Assert.That(conductor.Remove("b"), Is.EqualTo(1));
        Assert.That(conductor.CurrentId, Is.EqualTo("c"));
        conductor.Remove("a");
        Assert.That(conductor.CurrentId, Is.EqualTo("c"));
        conductor.Remove("c");
        Assert.That(conductor.CurrentId, Is.Null);
        conductor.Mix(new float[64], 1, 1f);
        Assert.That(conductor.Scheduled(), Is.Empty);
    }

    [Test]
    public void Intensity_Enters_On_The_Next_Bar()
    {
        var rotation = new Rotation();
        rotation.Add(new Score
        {
            Id = "bars",
            Divisions = 1,
            BeatsPerBar = 4,
            TempoBpm = 60,
            LengthTicks = 8,
            Voices = new[]
            {
                new Voice { Id = "low", Timbre = Timbre.Piano, EnterAtLevel = 0 },
                new Voice { Id = "high", Timbre = Timbre.Bell, EnterAtLevel = 1 },
            },
            Notes = new[]
            {
                new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 1, Velocity = 80 },
                new ScoreNote { Voice = 0, Pitch = 60, Start = 4, Duration = 1, Velocity = 80 },
                new ScoreNote { Voice = 1, Pitch = 72, Start = 0, Duration = 1, Velocity = 80 },
                new ScoreNote { Voice = 1, Pitch = 72, Start = 4, Duration = 1, Velocity = 80 },
            },
        });
        var conductor = new Conductor(rotation, new PerformancePlan(1, 0, 0, 1000));
        Assert.That(Has(conductor, 72), Is.False);
        conductor.Mix(new float[100], 1, 1f);
        conductor.SetIntensity(1);
        conductor.Mix(new float[3900], 1, 1f);
        Assert.That(conductor.Position, Is.EqualTo(4000));
        Assert.That(Has(conductor, 72), Is.False);
        conductor.Mix(new float[1], 1, 1f);
        Assert.That(Has(conductor, 72), Is.True);
        foreach (ScheduledNote note in conductor.Scheduled())
            if (note.Pitch == 72) Assert.That(note.StartSample, Is.EqualTo(4000));
    }

    [Test]
    public void Removing_The_Current_Piece_Keeps_A_Pending_Intensity()
    {
        var rotation = new Rotation();
        rotation.Add(new Score
        {
            Id = "now",
            Divisions = 1,
            BeatsPerBar = 4,
            TempoBpm = 60,
            LengthTicks = 8,
            Voices = new[] { new Voice { Id = "low", Timbre = Timbre.Piano, EnterAtLevel = 0 } },
            Notes = new[] { new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 4, Velocity = 80 } },
        });
        rotation.Add(new Score
        {
            Id = "next",
            Divisions = 1,
            BeatsPerBar = 4,
            TempoBpm = 60,
            LengthTicks = 4,
            Voices = new[]
            {
                new Voice { Id = "low", Timbre = Timbre.Piano, EnterAtLevel = 0 },
                new Voice { Id = "high", Timbre = Timbre.Bell, EnterAtLevel = 1 },
            },
            Notes = new[]
            {
                new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 1, Velocity = 80 },
                new ScoreNote { Voice = 1, Pitch = 84, Start = 0, Duration = 1, Velocity = 80 },
            },
        });
        var conductor = new Conductor(rotation, new PerformancePlan(1, 0, 0, 1000));
        conductor.Mix(new float[100], 1, 1f);
        conductor.SetIntensity(1);
        Assert.That(conductor.Remove("now"), Is.EqualTo(1));
        Assert.That(conductor.CurrentId, Is.EqualTo("next"));
        Assert.That(Has(conductor, 84), Is.True);
    }

    [Test]
    public void An_Empty_Piece_Yields_To_The_Next_One()
    {
        var rotation = new Rotation();
        rotation.Add(new Score
        {
            Id = "rest",
            Divisions = 1,
            BeatsPerBar = 4,
            TempoBpm = 120,
            LengthTicks = 1,
            Voices = new[] { new Voice { Id = "p", Timbre = Timbre.Piano } },
        });
        rotation.Add(Piece("heard"));
        var conductor = new Conductor(rotation, new PerformancePlan(1, 0, 0, 1));
        conductor.Mix(new float[4], 1, 1f);
        Assert.That(conductor.CurrentId, Is.EqualTo("heard"));
        Assert.That(Has(conductor, 60), Is.True);
    }

    [Test]
    public void A_Rolled_Note_Is_Not_Duplicated_When_Intensity_Changes()
    {
        var rotation = new Rotation();
        rotation.Add(new Score
        {
            Id = "roll",
            Divisions = 1,
            BeatsPerBar = 4,
            TempoBpm = 60,
            LengthTicks = 8,
            Voices = new[] { new Voice { Id = "p", Timbre = Timbre.Piano, EnterAtLevel = 0 } },
            Notes = new[]
            {
                new ScoreNote { Voice = 0, Pitch = 60, Start = 3, Duration = 1, Velocity = 80 },
                new ScoreNote { Voice = 0, Pitch = 64, Start = 3, Duration = 1, Velocity = 80 },
            },
        });
        var conductor = new Conductor(rotation, new PerformancePlan(1, 20, 10000, 1000));
        conductor.Mix(new float[100], 1, 1f);
        conductor.SetIntensity(0);
        conductor.Mix(new float[4000], 1, 1f);
        Assert.That(Count(conductor, 64), Is.EqualTo(1));
    }

    [Test]
    public void Conductor_Does_Not_Mutate_Shared_Plan()
    {
        var sharedPlan = new PerformancePlan(1, 0, 0, 1000);
        var rotA = new Rotation();
        rotA.Add(Piece("a"));
        var rotB = new Rotation();
        rotB.Add(Piece("b"));
        var conductorA = new Conductor(rotA, sharedPlan);
        var conductorB = new Conductor(rotB, sharedPlan);
        conductorA.SetIntensity(3);
        Assert.That(sharedPlan.IntensityLevel, Is.EqualTo(0));
        Assert.That(conductorB.Plan.IntensityLevel, Is.EqualTo(0));
        PerformancePlan snapshot = conductorA.Plan;
        snapshot.IntensityLevel = 99;
        snapshot.SampleRate = 0;
        Assert.That(conductorA.Plan.IntensityLevel, Is.EqualTo(3));
        Assert.That(conductorA.Plan.SampleRate, Is.EqualTo(1000));
    }

    [Test]
    public void Conductor_Clones_Scores_And_Cancels_Reverted_Pending_Intensity()
    {
        Score score = new Score
        {
            Id = "bars",
            Divisions = 1,
            BeatsPerBar = 4,
            TempoBpm = 60,
            LengthTicks = 8,
            Voices = new[]
            {
                new Voice { Id = "low", Timbre = Timbre.Piano, EnterAtLevel = 0 },
                new Voice { Id = "high", Timbre = Timbre.Bell, EnterAtLevel = 1 },
            },
            Notes = new[]
            {
                new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 1, Velocity = 80 },
                new ScoreNote { Voice = 1, Pitch = 72, Start = 4, Duration = 1, Velocity = 80 },
            },
        };
        var rotation = new Rotation();
        rotation.Add(score);
        var conductor = new Conductor(rotation, new PerformancePlan(1, 0, 0, 1000));
        score.Notes[0].Pitch = 62;
        score.Voices[1].EnterAtLevel = 0;

        conductor.Mix(new float[100], 1, 1f);
        conductor.SetIntensity(1);
        conductor.SetIntensity(0);
        conductor.Mix(new float[3901], 1, 1f);

        Assert.That(Has(conductor, 60), Is.True);
        Assert.That(Has(conductor, 62), Is.False);
        Assert.That(Has(conductor, 72), Is.False);
    }

    [Test]
    public void Conductor_Clones_Tempo_Marks()
    {
        Score score = Piece("tempo");
        score.LengthTicks = 8;
        score.TempoMarks = new[] { new TempoMark { Start = 0, End = 8, FromPerMille = 500, ToPerMille = 500 } };
        var rotation = new Rotation();
        rotation.Add(score);
        var conductor = new Conductor(rotation, new PerformancePlan(1, 0, 0, 1000));
        conductor.Mix(new float[100], 1, 1f);
        score.TempoMarks[0].FromPerMille = 2000;
        score.TempoMarks[0].ToPerMille = 2000;
        conductor.Skip();
        // 60 bpm, 1 division, rate 1000: half speed is 2000 samples per tick. The clone must
        // still hold the original mark when the piece is realized again.
        ScheduledNote note = conductor.Scheduled()[0];
        Assert.That(note.EndSample - note.StartSample, Is.EqualTo(2000));
    }

    [Test]
    public void Conductor_Clones_Pedals()
    {
        Score score = Piece("pedal");
        score.LengthTicks = 8;
        score.Pedals = new[] { new PedalMark { Start = 0, End = 8 } };
        var rotation = new Rotation();
        rotation.Add(score);
        var conductor = new Conductor(rotation, new PerformancePlan(1, 0, 0, 1000));
        conductor.Mix(new float[100], 1, 1f);
        score.Pedals[0].End = 4;
        conductor.Skip();
        // 60 bpm, 1 division, rate 1000: the clone still rings to tick 8, not the mutated tick 4.
        ScheduledNote note = conductor.Scheduled()[0];
        Assert.That(note.EndSample - note.StartSample, Is.EqualTo(8000));
    }

    [Test]
    public void Intensity_Change_Joins_A_Damped_End_To_Its_Restrike()
    {
        var score = new Score
        {
            Id = "join",
            Divisions = 1,
            BeatsPerBar = 4,
            TempoBpm = 60,
            LengthTicks = 8,
            Voices = new[]
            {
                new Voice { Id = "p", Timbre = Timbre.Piano, EnterAtLevel = 0 },
                new Voice { Id = "bell", Timbre = Timbre.Bell, EnterAtLevel = 1 },
            },
            Notes = new[]
            {
                new ScoreNote { Voice = 0, Pitch = 60, Start = 1, Duration = 4, Velocity = 80 },
                new ScoreNote { Voice = 0, Pitch = 60, Start = 5, Duration = 2, Velocity = 80 },
                new ScoreNote { Voice = 1, Pitch = 84, Start = 0, Duration = 1, Velocity = 80 },
            },
            Phrases = new[] { new PhraseMark { Start = 0, End = 8 } },
            Pedals = new[] { new PedalMark { Start = 0, End = 8 } },
        };
        var rotation = new Rotation();
        rotation.Add(score);
        var conductor = new Conductor(rotation, new PerformancePlan(1, 0, 100, 1000));
        conductor.Mix(new float[100], 1, 1f);
        conductor.SetIntensity(1);
        conductor.Mix(new float[4000], 1, 1f);
        var piano = new List<ScheduledNote>();
        foreach (ScheduledNote note in conductor.Scheduled())
            if (note.Pitch == 60) piano.Add(note);
        Assert.That(piano.Count, Is.EqualTo(2));
        piano.Sort(delegate (ScheduledNote a, ScheduledNote b) { return a.StartSample.CompareTo(b.StartSample); });
        // The held attack was damped by the restrike; after the bar-line re-reading the two
        // must meet on the same sample even though the tempo map changed with the intensity.
        Assert.That(piano[0].EndSample, Is.EqualTo(piano[1].StartSample));
        Assert.That(piano[0].DecayEndSample, Is.GreaterThan(piano[0].EndSample));
    }

    [Test]
    public void A_Pedaled_Roll_Mixes_The_Same_In_Chunks()
    {
        var score = new Score
        {
            Id = "pedal-roll",
            Divisions = 480,
            BeatsPerBar = 4,
            TempoBpm = 120,
            LengthTicks = 960,
            Voices = new[] { new Voice { Id = "p", Timbre = Timbre.Piano } },
            Notes = new[]
            {
                new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 480, Velocity = 80 },
                new ScoreNote { Voice = 0, Pitch = 64, Start = 0, Duration = 480, Velocity = 80 },
                new ScoreNote { Voice = 0, Pitch = 60, Start = 480, Duration = 480, Velocity = 80 },
            },
            Pedals = new[] { new PedalMark { Start = 0, End = 960 } },
        };
        float[] whole = Render(score, 4000, 4000);
        float[] chunked = Render(score, 4000, 100);
        Assert.That(chunked, Is.EqualTo(whole));
    }

    [Test]
    public void Conductor_Clones_Priority()
    {
        var score = new Score
        {
            Id = "prio",
            Divisions = 1,
            BeatsPerBar = 4,
            TempoBpm = 60,
            LengthTicks = 4,
            Voices = new[]
            {
                new Voice { Id = "low", Timbre = Timbre.Piano, Priority = 0 },
                new Voice { Id = "high", Timbre = Timbre.Piano, Priority = 1 },
            },
            Notes = new[]
            {
                new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 1, Velocity = 80 },
                new ScoreNote { Voice = 1, Pitch = 72, Start = 0, Duration = 1, Velocity = 80 },
            },
        };
        var rotation = new Rotation();
        rotation.Add(score);
        var conductor = new Conductor(rotation, new PerformancePlan(1, 0, 100, 10000));
        conductor.Mix(new float[100], 1, 1f);
        score.Voices[1].Priority = 0;
        conductor.Skip();
        long low = -1, high = -1;
        foreach (ScheduledNote n in conductor.Scheduled())
        {
            if (n.Pitch == 60) low = n.StartSample;
            if (n.Pitch == 72) high = n.StartSample;
        }
        // The clone keeps priority 1: high speaks at the origin (100), low waits 200 samples.
        Assert.That(high, Is.EqualTo(100));
        Assert.That(low, Is.EqualTo(300));
    }

    [Test]
    public void A_Melody_Lead_Mixes_The_Same_In_Chunks()
    {
        var score = new Score
        {
            Id = "lead-chunk",
            Divisions = 480,
            BeatsPerBar = 4,
            TempoBpm = 120,
            LengthTicks = 960,
            Voices = new[]
            {
                new Voice { Id = "bass", Timbre = Timbre.Piano, Priority = 0 },
                new Voice { Id = "top", Timbre = Timbre.Piano, Priority = 2 },
            },
            Notes = new[]
            {
                new ScoreNote { Voice = 0, Pitch = 38, Start = 0, Duration = 480, Velocity = 80 },
                new ScoreNote { Voice = 1, Pitch = 62, Start = 0, Duration = 480, Velocity = 80 },
                new ScoreNote { Voice = 1, Pitch = 69, Start = 480, Duration = 480, Velocity = 80 },
            },
        };
        float[] whole = Render(score, 4000, 4000);
        float[] chunked = Render(score, 4000, 100);
        Assert.That(chunked, Is.EqualTo(whole));
    }

    [Test]
    public void A_Led_Note_Is_Not_Duplicated_When_Intensity_Changes()
    {
        var score = new Score
        {
            Id = "led-roll",
            Divisions = 1,
            BeatsPerBar = 4,
            TempoBpm = 60,
            LengthTicks = 8,
            Voices = new[]
            {
                new Voice { Id = "low", Timbre = Timbre.Piano, Priority = 0, EnterAtLevel = 0 },
                new Voice { Id = "top", Timbre = Timbre.Piano, Priority = 1, EnterAtLevel = 0 },
                new Voice { Id = "bell", Timbre = Timbre.Bell, Priority = 0, EnterAtLevel = 1 },
            },
            Notes = new[]
            {
                new ScoreNote { Voice = 0, Pitch = 60, Start = 3, Duration = 2, Velocity = 80 },
                new ScoreNote { Voice = 1, Pitch = 64, Start = 3, Duration = 2, Velocity = 80 },
                new ScoreNote { Voice = 2, Pitch = 84, Start = 0, Duration = 1, Velocity = 80 },
            },
        };
        var rotation = new Rotation();
        rotation.Add(score);
        var conductor = new Conductor(rotation, new PerformancePlan(1, 0, 100, 10000));
        conductor.Mix(new float[100], 1, 1f);
        conductor.SetIntensity(1);
        conductor.Mix(new float[40000], 1, 1f);
        int count = 0;
        foreach (ScheduledNote n in conductor.Scheduled())
            if (n.Pitch == 64) count++;
        Assert.That(count, Is.EqualTo(1));
    }

    [Test]
    public void Conductor_Carries_Gestures()
    {
        var plan = new PerformancePlan(1, 0, 100, 1000);
        plan.Gestures = HouseGestures.Roll;
        var rotation = new Rotation();
        rotation.Add(Piece("a"));
        var conductor = new Conductor(rotation, plan);
        Assert.That(conductor.Plan.Gestures, Is.EqualTo(HouseGestures.Roll));
        plan.Gestures = HouseGestures.All;
        Assert.That(conductor.Plan.Gestures, Is.EqualTo(HouseGestures.Roll));
    }

    [Test]
    public void Conductor_Mix_Validates_Channels_Buffer_And_Volume()
    {
        var rotation = new Rotation();
        rotation.Add(Piece("a"));
        var conductor = new Conductor(rotation, new PerformancePlan(1, 0, 0, 1000));
        Assert.Throws<ArgumentOutOfRangeException>(() => conductor.Mix(new float[4], 0, 1f));
        Assert.Throws<ArgumentException>(() => conductor.Mix(new float[5], 2, 1f));
        Assert.Throws<ArgumentOutOfRangeException>(() => conductor.Mix(new float[4], 1, float.NaN));
    }

    [Test]
    public void A_Short_Buffer_Still_Plays_A_Note_Inside_A_Chord_Roll()
    {
        // 480 ticks per quarter at 120 bpm is 50 samples per tick. Expression 100 rolls a chord
        // across 1920 samples, so a note ten ticks later starts while the top of the chord is
        // still waiting. The conductor keeps notes in written order.
        var score = new Score
        {
            Id = "during-roll",
            Divisions = 480,
            BeatsPerBar = 4,
            TempoBpm = 120,
            LengthTicks = 960,
            Voices = new[]
            {
                new Voice { Id = "chord", Timbre = Timbre.Piano, EnterAtLevel = 0 },
                new Voice { Id = "later", Timbre = Timbre.Piano, EnterAtLevel = 0 },
            },
            Notes = new[]
            {
                new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 480, Velocity = 80 },
                new ScoreNote { Voice = 0, Pitch = 64, Start = 0, Duration = 480, Velocity = 80 },
                new ScoreNote { Voice = 0, Pitch = 67, Start = 0, Duration = 480, Velocity = 80 },
                new ScoreNote { Voice = 1, Pitch = 72, Start = 10, Duration = 480, Velocity = 100 },
            },
        };
        float[] whole = Render(score, 4000, 4000);
        float[] chunked = Render(score, 4000, 100);
        Assert.That(chunked, Is.EqualTo(whole));
    }

    private static float[] Render(Score score, int frames, int chunk)
    {
        var rotation = new Rotation();
        rotation.Add(score);
        var conductor = new Conductor(rotation, new PerformancePlan(1, 0, 100, 48000));
        var mixed = new float[frames];
        if (chunk >= frames)
        {
            conductor.Mix(mixed, 1, 1f);
            return mixed;
        }
        var buffer = new float[chunk];
        for (int at = 0; at < frames; at += chunk)
        {
            conductor.Mix(buffer, 1, 1f);
            Array.Copy(buffer, 0, mixed, at, chunk);
        }
        return mixed;
    }

    private static Score Piece(string id) => new Score
    {
        Id = id,
        Divisions = 1,
        BeatsPerBar = 4,
        TempoBpm = 60,
        LengthTicks = 4,
        Voices = new[] { new Voice { Id = "p", Timbre = Timbre.Piano } },
        Notes = new[] { new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 1, Velocity = 80 } },
    };

    private static bool Has(Conductor conductor, int pitch)
    {
        return Count(conductor, pitch) > 0;
    }

    private static int Count(Conductor conductor, int pitch)
    {
        int count = 0;
        foreach (ScheduledNote note in conductor.Scheduled())
            if (note.Pitch == pitch) count++;
        return count;
    }
}

public class SynthTests
{
    [Test]
    public void A_Note_Is_Audible_Deterministic_And_In_Range()
    {
        float[] first = Render();
        float[] second = Render();
        Assert.That(second, Is.EqualTo(first));
        float peak = 0;
        foreach (float sample in first)
        {
            Assert.That(sample, Is.InRange(-1f, 1f));
            peak = Math.Max(peak, Math.Abs(sample));
        }
        Assert.That(peak, Is.GreaterThan(0.01f));
    }

    [Test]
    public void Wav_Refuses_To_Overwrite()
    {
        string path = Path.Combine(Path.GetTempPath(), "mondocanto-" + Guid.NewGuid().ToString("N") + ".wav");
        var conductor = Repertoire.Start(1, 3, 0, 8000);
        WavFile.Write(path, 8000, conductor, 800);
        byte[] bytes = File.ReadAllBytes(path);
        Assert.That(bytes.Length, Is.EqualTo(44 + 1600));
        Assert.That(bytes[0], Is.EqualTo((byte)'R'));
        Assert.That(bytes[8], Is.EqualTo((byte)'W'));
        var again = Repertoire.Start(1, 3, 0, 8000);
        Assert.Throws<IOException>(() => WavFile.Write(path, 8000, again, 100));
        Assert.That(new FileInfo(path).Length, Is.EqualTo(bytes.Length));
        File.Delete(path);
    }

    [Test]
    public void Wav_Refuses_A_Length_That_Does_Not_Fit()
    {
        string path = Path.Combine(Path.GetTempPath(), "mondocanto-huge-" + Guid.NewGuid().ToString("N") + ".wav");
        var conductor = Repertoire.Start(1, 0, 0, 8000);
        Assert.Throws<IOException>(() => WavFile.Write(path, 8000, conductor, long.MaxValue));
        Assert.That(File.Exists(path), Is.False);
    }

    private static float[] Render()
    {
        var dst = new float[800];
        Synth.Add(Timbre.Piano, 69, 100, 0, 800, 8000, 0, 800, dst, 0);
        for (int i = 0; i < dst.Length; i++) dst[i] = (float)Math.Tanh(dst[i]);
        return dst;
    }

    [TestCase(Timbre.Piano)]
    [TestCase(Timbre.Strings)]
    [TestCase(Timbre.Horn)]
    [TestCase(Timbre.Bell)]
    public void All_Timbres_Render_Finite_Audio(Timbre timbre)
    {
        var dst = new float[800];
        Synth.Add(timbre, 69, 100, 0, 800, 8000, 0, 800, dst, 0);
        float peak = 0;
        foreach (float sample in dst)
        {
            Assert.That(float.IsFinite(sample), Is.True);
            peak = Math.Max(peak, Math.Abs(sample));
        }
        Assert.That(peak, Is.GreaterThan(0.01f));
    }

    [Test]
    public void A_Damper_Fall_Does_Not_Rewrite_The_Decay()
    {
        var damped = new float[2000];
        var ringing = new float[4000];
        Synth.Add(Timbre.Piano, 60, 100, 0, 2000, 8000, 0, 2000, damped, 0, 4000);
        Synth.Add(Timbre.Piano, 60, 100, 0, 4000, 8000, 0, 4000, ringing, 0, 4000);
        // The last 15 ms of the damped span is the damper fall; before that the samples agree.
        for (int i = 0; i < 1800; i++)
            Assert.That(damped[i], Is.EqualTo(ringing[i]));
        Assert.That(damped[1999], Is.Not.EqualTo(ringing[1999]));
    }

    [Test]
    public void Piano_Decay_Follows_The_Ring_Not_The_Sounding_End()
    {
        Assert.That(Synth.Wave(Timbre.Piano, 440, 0.1, 0.25, 0.5),
            Is.EqualTo(Synth.Wave(Timbre.Piano, 440, 0.1, 0.5, 0.5)));
        double dryPeak = 0, wetPeak = 0;
        for (int i = 800; i < 1600; i++)
        {
            double t = i / 8000.0;
            dryPeak = Math.Max(dryPeak, Math.Abs(Synth.Wave(Timbre.Piano, 440, t, 0.25)));
            wetPeak = Math.Max(wetPeak, Math.Abs(Synth.Wave(Timbre.Piano, 440, t, 0.5)));
        }
        Assert.That(wetPeak, Is.GreaterThan(dryPeak));
    }

    [Test]
    public void Synth_Add_Rejects_Out_Of_Range_Offset()
    {
        var dst = new float[100];
        Assert.Throws<ArgumentOutOfRangeException>(() => Synth.Add(Timbre.Piano, 60, 80, 0, 100, 8000, 0, 100, dst, 1));
    }

    [Test]
    public void Synth_Rejects_Out_Of_Range_Pitch()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Synth.Frequency(20000));
        Assert.Throws<ArgumentOutOfRangeException>(() => Synth.Frequency(-1));
        var dst = new float[100];
        Assert.Throws<ArgumentOutOfRangeException>(() => Synth.Add(Timbre.Piano, 20000, 80, 0, 100, 8000, 0, 100, dst, 0));
    }

    [TestCase(Timbre.Piano)]
    [TestCase(Timbre.Strings)]
    [TestCase(Timbre.Horn)]
    [TestCase(Timbre.Bell)]
    public void All_Timbres_Taper_Cleanly_On_Short_Notes(Timbre timbre)
    {
        double endSample = Synth.Wave(timbre, 440.0, 0.05, 0.05);
        Assert.That(Math.Abs(endSample), Is.LessThan(1e-9));
        double beforeEnd = Synth.Wave(timbre, 440.0, 0.0499, 0.05);
        Assert.That(Math.Abs(beforeEnd), Is.LessThan(0.05));
    }
}
