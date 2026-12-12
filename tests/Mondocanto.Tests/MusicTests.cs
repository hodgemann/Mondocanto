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
    public void Phraseless_Roll_Keeps_The_Base_Width_Without_Phrasing()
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

    // These fixtures pin each gesture on a page with no phrase marks, so they play without the
    // performer's inferred phrasing; PhraseInferenceTests covers that reading.
    private const HouseGestures Unphrased = HouseGestures.All & ~HouseGestures.Phrasing;

    private static PerformancePlan Plan(int expression, int level = 0, int rate = 1000, int seed = 1)
        => new PerformancePlan(seed, level, expression, rate) { Gestures = Unphrased };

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

    [Test]
    public void Wav_Is_Mastered_To_Full_Scale()
    {
        // Mondocanto writes a master, not a turned-down stream: the file's peak reaches 0 dBFS.
        string path = Path.Combine(Path.GetTempPath(), "mondocanto-master-" + Guid.NewGuid().ToString("N") + ".wav");
        var conductor = Repertoire.Start(1, 3, 0, 8000);
        WavFile.Write(path, 8000, conductor, 8000);
        byte[] bytes = File.ReadAllBytes(path);
        int peak = 0;
        for (int i = 44; i + 1 < bytes.Length; i += 2)
        {
            int v = (short)(bytes[i] | (bytes[i + 1] << 8));
            peak = Math.Max(peak, Math.Abs(v));
        }
        Assert.That(peak, Is.EqualTo(32767), "the master peaks at 0 dBFS");
        File.Delete(path);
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

public class BreathTests
{
    // 60 bpm, 4 ticks per quarter, 1000 Hz: one tick is 250 samples.
    private static Score Band()
    {
        return new Score
        {
            Id = "band",
            Divisions = 4,
            BeatsPerBar = 4,
            TempoBpm = 60,
            LengthTicks = 16,
            Voices = new[]
            {
                new Voice { Id = "strings", Timbre = Timbre.Strings },
                new Voice { Id = "horn", Timbre = Timbre.Horn },
                new Voice { Id = "piano", Timbre = Timbre.Piano },
                new Voice { Id = "bell", Timbre = Timbre.Bell },
            },
            Phrases = new[]
            {
                new PhraseMark { Start = 0, End = 8 },
                new PhraseMark { Start = 8, End = 16 },
            },
            Notes = new[]
            {
                new ScoreNote { Voice = 0, Pitch = 50, Start = 0, Duration = 4, Velocity = 80 },
                new ScoreNote { Voice = 0, Pitch = 57, Start = 0, Duration = 4, Velocity = 80 },
                new ScoreNote { Voice = 0, Pitch = 62, Start = 4, Duration = 4, Velocity = 80 },
                new ScoreNote { Voice = 0, Pitch = 52, Start = 8, Duration = 8, Velocity = 80 },
                new ScoreNote { Voice = 0, Pitch = 59, Start = 8, Duration = 8, Velocity = 80 },
                new ScoreNote { Voice = 1, Pitch = 65, Start = 2, Duration = 2, Velocity = 80 },
                new ScoreNote { Voice = 1, Pitch = 67, Start = 4, Duration = 4, Velocity = 80 },
                new ScoreNote { Voice = 1, Pitch = 69, Start = 8, Duration = 8, Velocity = 80 },
                new ScoreNote { Voice = 2, Pitch = 72, Start = 0, Duration = 8, Velocity = 80 },
                new ScoreNote { Voice = 2, Pitch = 74, Start = 8, Duration = 8, Velocity = 80 },
                new ScoreNote { Voice = 3, Pitch = 84, Start = 8, Duration = 2, Velocity = 80 },
            },
        };
    }

    private static PerformancePlan Plan(int expression, HouseGestures gestures, int level = 0, int rate = 1000)
        => new PerformancePlan(1, level, expression, rate) { Gestures = gestures };

    private static Realization Play(Score score, PerformancePlan plan)
    {
        var issues = new List<string>();
        Realization made = Performer.Realize(score, plan, issues);
        Assert.That(issues, Is.Empty, string.Join("; ", issues));
        return made;
    }

    private static RealizedNote Note(Realization made, int pitch)
    {
        foreach (RealizedNote note in made.Notes)
            if (note.Pitch == pitch) return note;
        Assert.Fail("missing pitch " + pitch);
        return default;
    }

    [Test]
    public void Breath_Is_The_Page_At_Expression_Zero_And_When_Off()
    {
        Realization page = Play(Band(), Plan(0, HouseGestures.All));
        Realization off = Play(Band(), Plan(100, HouseGestures.None));
        Realization offAll = Play(Band(), Plan(100, HouseGestures.All & ~HouseGestures.Breath));
        foreach (Realization made in new[] { page, off, offAll })
            foreach (RealizedNote note in made.Notes)
                Assert.That(note.BreathPerMille, Is.EqualTo(0));
        // Without breath the strings tail at tick 4 still runs to tick 8.
        Assert.That(Note(page, 62).EndSample, Is.EqualTo(2000));
        Assert.That(Note(off, 62).EndSample, Is.EqualTo(2000));
    }

    [Test]
    public void First_Onset_Per_Phrase_Breathes_And_Struck_Voices_Do_Not()
    {
        Realization made = Play(Band(), Plan(100, HouseGestures.Breath));
        // Strings: both dyad notes at each phrase start; the interior note does not.
        Assert.That(Note(made, 50).BreathPerMille, Is.EqualTo(1000));
        Assert.That(Note(made, 57).BreathPerMille, Is.EqualTo(1000));
        Assert.That(Note(made, 62).BreathPerMille, Is.EqualTo(0));
        Assert.That(Note(made, 52).BreathPerMille, Is.EqualTo(1000));
        Assert.That(Note(made, 59).BreathPerMille, Is.EqualTo(1000));
        // The horn enters mid-phrase: its first onset there still breathes.
        Assert.That(Note(made, 65).BreathPerMille, Is.EqualTo(1000));
        Assert.That(Note(made, 67).BreathPerMille, Is.EqualTo(0));
        Assert.That(Note(made, 69).BreathPerMille, Is.EqualTo(1000));
        Assert.That(Note(made, 72).BreathPerMille, Is.EqualTo(0));
        Assert.That(Note(made, 74).BreathPerMille, Is.EqualTo(0));
        Assert.That(Note(made, 84).BreathPerMille, Is.EqualTo(0));
    }

    [Test]
    public void The_Lift_Opens_A_Gap_Before_The_Phrase_And_Keeps_The_Page_In_Time()
    {
        Realization page = Play(Band(), Plan(0, HouseGestures.All));
        Realization made = Play(Band(), Plan(100, HouseGestures.Breath));
        for (int i = 0; i < made.Notes.Length; i++)
            Assert.That(made.Notes[i].StartSample, Is.EqualTo(page.Notes[i].StartSample));
        // The tails that touched tick 8 (2000) end 90 ms (strings) and 120 ms (horn) early.
        Assert.That(Note(made, 62).EndSample, Is.EqualTo(2000 - 90));
        Assert.That(Note(made, 62).DecayEndSample, Is.EqualTo(2000 - 90));
        Assert.That(Note(made, 67).EndSample, Is.EqualTo(2000 - 120));
        // Earlier notes that already ended before the cut, the piano, and the new phrase are untouched.
        Assert.That(Note(made, 50).EndSample, Is.EqualTo(1000));
        Assert.That(Note(made, 65).EndSample, Is.EqualTo(1000));
        Assert.That(Note(made, 72).EndSample, Is.EqualTo(2000));
        Assert.That(Note(made, 52).EndSample, Is.EqualTo(4000));
    }

    [Test]
    public void The_Lift_Scales_With_Expression_And_Intensity()
    {
        Realization half = Play(Band(), Plan(50, HouseGestures.Breath));
        Assert.That(Note(half, 52).BreathPerMille, Is.EqualTo(500));
        Assert.That(Note(half, 62).EndSample, Is.EqualTo(2000 - 45));
        // Level 3 plays more in time: response 649 per mille.
        Realization urgent = Play(Band(), Plan(100, HouseGestures.Breath, level: 3));
        Assert.That(HouseStyle.IntensityResponse(3), Is.EqualTo(649));
        Assert.That(Note(urgent, 52).BreathPerMille, Is.EqualTo(649));
        Assert.That(Note(urgent, 62).EndSample, Is.EqualTo(2000 - 58));
    }

    [Test]
    public void The_Lift_Cuts_A_Legato_Overlap_And_A_Short_Gap()
    {
        var score = Band();
        score.Notes[2].Articulation = Articulation.Legato;   // strings 62 overlaps tick 8
        Realization legato = Play(score, Plan(100, HouseGestures.Agogic));
        Assert.That(Note(legato, 62).EndSample, Is.GreaterThan(2000));
        Realization made = Play(score, Plan(100, HouseGestures.Agogic | HouseGestures.Breath));
        Assert.That(Note(made, 62).EndSample, Is.EqualTo(2000 - 90));
        // Horn 67 ends at tick 7 (1750), already before the 1880 cut: a long enough gap stays.
        score.Notes[6].Duration = 3;
        made = Play(score, Plan(100, HouseGestures.Breath));
        Assert.That(Note(made, 67).EndSample, Is.EqualTo(1750));
        // Ending 50 samples before the onset: a gap shorter than the lift widens to the lift.
        // Twenty ticks per quarter (50 samples each): horn 67 ends at tick 39 = 1950.
        score.Divisions = 20;
        score.LengthTicks = 80;
        foreach (ScoreNote note in score.Notes) { note.Start *= 5; note.Duration *= 5; }
        foreach (PhraseMark phrase in score.Phrases) { phrase.Start *= 5; phrase.End *= 5; }
        score.Notes[6].Start = 20;
        score.Notes[6].Duration = 19;
        Assert.That(Note(Play(score, Plan(0, HouseGestures.All)), 67).EndSample, Is.EqualTo(1950));
        made = Play(score, Plan(100, HouseGestures.Breath));
        Assert.That(Note(made, 67).EndSample, Is.EqualTo(2000 - 120));
    }

    [Test]
    public void A_Rolled_Phrase_Start_Anchors_On_Its_First_Tone()
    {
        var score = new Score
        {
            Id = "rolled",
            Divisions = 4,
            BeatsPerBar = 4,
            TempoBpm = 60,
            LengthTicks = 16,
            Voices = new[] { new Voice { Id = "strings", Timbre = Timbre.Strings } },
            Phrases = new[] { new PhraseMark { Start = 0, End = 8 }, new PhraseMark { Start = 8, End = 16 } },
            Notes = new[]
            {
                new ScoreNote { Voice = 0, Pitch = 62, Start = 0, Duration = 8, Velocity = 80 },
                new ScoreNote { Voice = 0, Pitch = 50, Start = 8, Duration = 8, Velocity = 80 },
                new ScoreNote { Voice = 0, Pitch = 57, Start = 8, Duration = 8, Velocity = 80 },
            },
        };
        Realization made = Play(score, Plan(100, HouseGestures.Roll | HouseGestures.Breath, rate: 10000));
        RealizedNote low = Note(made, 50), high = Note(made, 57);
        Assert.That(high.StartSample, Is.GreaterThan(low.StartSample));
        // The rolled dyad does not cut its own first tone; the previous phrase lifts before the first one.
        Assert.That(low.EndSample, Is.EqualTo(40000));
        Assert.That(high.EndSample, Is.EqualTo(40000 + (high.StartSample - low.StartSample)));
        Assert.That(Note(made, 62).EndSample, Is.EqualTo(low.StartSample - 900));
    }

    [Test]
    public void Nested_Phrases_Breathe_Once_Each()
    {
        var score = new Score
        {
            Id = "nested",
            Divisions = 4,
            BeatsPerBar = 4,
            TempoBpm = 60,
            LengthTicks = 12,
            Voices = new[] { new Voice { Id = "strings", Timbre = Timbre.Strings } },
            Phrases = new[] { new PhraseMark { Start = 0, End = 12 }, new PhraseMark { Start = 4, End = 8 } },
            Notes = new[]
            {
                new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 4, Velocity = 80 },
                new ScoreNote { Voice = 0, Pitch = 62, Start = 4, Duration = 4, Velocity = 80 },
                new ScoreNote { Voice = 0, Pitch = 64, Start = 8, Duration = 4, Velocity = 80 },
            },
        };
        Realization made = Play(score, Plan(100, HouseGestures.Breath));
        Assert.That(Note(made, 60).BreathPerMille, Is.EqualTo(1000));
        Assert.That(Note(made, 62).BreathPerMille, Is.EqualTo(1000));
        // Returning to the outer phrase is not a new phrase.
        Assert.That(Note(made, 64).BreathPerMille, Is.EqualTo(0));
        Assert.That(Note(made, 60).EndSample, Is.EqualTo(1000 - 90));
        Assert.That(Note(made, 62).EndSample, Is.EqualTo(2000));
    }

    [Test]
    public void A_Phraseless_Score_Does_Not_Breathe()
    {
        var score = Band();
        score.Phrases = Array.Empty<PhraseMark>();
        Realization made = Play(score, Plan(100, HouseGestures.Breath));
        foreach (RealizedNote note in made.Notes) Assert.That(note.BreathPerMille, Is.EqualTo(0));
        Assert.That(Note(made, 62).EndSample, Is.EqualTo(2000));
    }

    [Test]
    public void A_Lift_Below_One_Sample_Still_Ends_An_Overlap_At_The_Onset()
    {
        Realization made = Play(Band(), Plan(1, HouseGestures.Breath, rate: 100));
        Assert.That(Note(made, 52).BreathPerMille, Is.EqualTo(10));
        Assert.That(Note(made, 62).EndSample, Is.EqualTo(200));
        // At 100 Hz a tick is 25 samples: strings 62 written to tick 9 (225) overlaps the onset at 200.
        var score = Band();
        score.Notes[2].Duration = 5;
        Assert.That(Note(Play(score, Plan(0, HouseGestures.All, rate: 100)), 62).EndSample, Is.EqualTo(225));
        made = Play(score, Plan(1, HouseGestures.Breath, rate: 100));
        Assert.That(Note(made, 62).EndSample, Is.EqualTo(200));
    }

    [Test]
    public void The_Lift_Goes_Before_A_Later_Note_That_A_Lead_Lets_Speak_First()
    {
        // 100 ticks per quarter at 1 kHz: a tick is 10 samples. A priority-3 voice at the phrase
        // start delays the strings onset by 3 x 20 = 60 samples; the strings note one tick later
        // plays alone and speaks first, at 8010.
        var score = new Score
        {
            Id = "lead-gap",
            Divisions = 100,
            BeatsPerBar = 4,
            TempoBpm = 60,
            LengthTicks = 1600,
            Voices = new[]
            {
                new Voice { Id = "strings", Timbre = Timbre.Strings },
                new Voice { Id = "lead", Timbre = Timbre.Piano, Priority = 3 },
            },
            Phrases = new[] { new PhraseMark { Start = 0, End = 800 }, new PhraseMark { Start = 800, End = 1600 } },
            Notes = new[]
            {
                new ScoreNote { Voice = 0, Pitch = 50, Start = 0, Duration = 800, Velocity = 80 },
                new ScoreNote { Voice = 0, Pitch = 55, Start = 800, Duration = 400, Velocity = 80 },
                new ScoreNote { Voice = 0, Pitch = 57, Start = 801, Duration = 400, Velocity = 80 },
                new ScoreNote { Voice = 1, Pitch = 72, Start = 800, Duration = 400, Velocity = 80 },
            },
        };
        Realization made = Play(score, Plan(100, HouseGestures.Lead | HouseGestures.Breath));
        Assert.That(Note(made, 55).StartSample, Is.EqualTo(8060));
        Assert.That(Note(made, 57).StartSample, Is.EqualTo(8010));
        Assert.That(Note(made, 55).BreathPerMille, Is.EqualTo(1000));
        Assert.That(Note(made, 57).BreathPerMille, Is.EqualTo(0));
        Assert.That(Note(made, 50).EndSample, Is.EqualTo(8010 - 90));
    }

    [TestCase(48000)]
    [TestCase(int.MaxValue)]
    public void Huge_Rate_And_Expression_Lift_Does_Not_Wrap(int rate)
    {
        Realization made = Play(Band(), Plan(int.MaxValue, HouseGestures.Breath, rate: rate));
        foreach (RealizedNote note in made.Notes)
        {
            Assert.That(note.StartSample, Is.GreaterThanOrEqualTo(0));
            Assert.That(note.EndSample, Is.GreaterThan(note.StartSample));
        }
        Assert.That(Note(made, 62).EndSample, Is.EqualTo(Note(made, 62).StartSample + 1));
        Assert.That(Note(made, 52).EndSample, Is.GreaterThan(Note(made, 52).StartSample + 1));
    }

    [Test]
    public void The_Vibrato_Integral_Is_The_Page_Without_Breath_And_Exact_With_It()
    {
        const double omega = 2 * Math.PI * 5;
        for (int i = 0; i < 2000; i++)
        {
            double t = i / 4000.0;
            Assert.That(Synth.VibratoIntegral(t, 0, 0), Is.EqualTo((1 - Math.Cos(omega * t)) / omega).Within(1e-15));
        }
        // Its derivative is depth(t) * sin(omega t): 0 for the straight tone, a linear ramp, then full.
        const double straight = 0.05, ramp = 0.15, h = 1e-6;
        for (int i = 1; i < 4000; i++)
        {
            double t = i / 10000.0;
            double depth = t < straight ? 0 : Math.Min(1, (t - straight) / ramp);
            double slope = (Synth.VibratoIntegral(t + h, straight, ramp) - Synth.VibratoIntegral(t - h, straight, ramp)) / (2 * h);
            // A central difference straddling the ramp's corner errs by about h / (2 * ramp).
            Assert.That(slope, Is.EqualTo(depth * Math.Sin(omega * t)).Within(1e-5), "t = " + t);
        }
        // No phase jump at either join.
        foreach (double join in new[] { straight, straight + ramp })
            Assert.That(Synth.VibratoIntegral(join + 1e-12, straight, ramp),
                Is.EqualTo(Synth.VibratoIntegral(join - 1e-12, straight, ramp)).Within(1e-12));
        Assert.That(Synth.VibratoIntegral(straight * 0.5, straight, ramp), Is.EqualTo(0));
    }

    [Test]
    public void The_Prelude_Breathes_Into_Its_Second_Phrase()
    {
        Realization made = Play(Repertoire.LanternPrelude(), Plan(100, HouseGestures.All, level: 2, rate: 48000));
        long strings64 = long.MaxValue;
        foreach (RealizedNote note in made.Notes)
        {
            bool breathes = note.BreathPerMille > 0;
            bool phraseStart = (note.Timbre == Timbre.Strings && (note.Tick == 0 || note.Tick == 64))
                || (note.Timbre == Timbre.Horn && note.Tick == 64);
            Assert.That(breathes, Is.EqualTo(phraseStart), "note " + note.Index);
            if (note.Timbre == Timbre.Strings && note.Tick == 64) strings64 = Math.Min(strings64, note.StartSample);
        }
        long lift = (long)HouseStyle.IntensityResponse(2) * 48000 * HouseStyle.BreathLiftMsStringsAtExpression100 / 1000 / 1000;
        foreach (RealizedNote note in made.Notes)
            if (note.Timbre == Timbre.Strings && note.Tick == 48)
                Assert.That(note.EndSample, Is.EqualTo(strings64 - lift));
    }

    [Test]
    public void A_Breathing_Note_Mixes_The_Same_In_Chunks()
    {
        // At 4 kHz a tick is 1000 samples: 12000 frames cover the first phrase's bite, bloom and
        // vibrato ramp, the lift at 8000 and the second phrase's start.
        float[] whole = Mix(Band(), 12000, 12000, 4000);
        float[] small = Mix(Band(), 12000, 100, 4000);
        float[] uneven = Mix(Band(), 12000, 333, 4000);
        Assert.That(small, Is.EqualTo(whole));
        Assert.That(uneven, Is.EqualTo(whole));
        // The mix really carries the breath: without it the same chunks sound different.
        float[] plain = Mix(Band(), 12000, 333, 4000, HouseGestures.All & ~HouseGestures.Breath);
        Assert.That(plain, Is.Not.EqualTo(whole));
        float peak = 0;
        foreach (float s in whole) peak = Math.Max(peak, Math.Abs(s));
        Assert.That(peak, Is.GreaterThan(0.01f));
    }

    [Test]
    public void Conductor_Carries_Breath_And_A_Sounding_Note_Keeps_It_Across_An_Intensity_Change()
    {
        // Bars every 8 ticks (2000 samples); phrases turn at tick 12 (3000).
        var score = new Score
        {
            Id = "join",
            Divisions = 4,
            BeatsPerBar = 2,
            TempoBpm = 60,
            LengthTicks = 24,
            Voices = new[]
            {
                new Voice { Id = "strings", Timbre = Timbre.Strings },
                new Voice { Id = "bell", Timbre = Timbre.Bell, EnterAtLevel = 1 },
            },
            Phrases = new[] { new PhraseMark { Start = 0, End = 12 }, new PhraseMark { Start = 12, End = 24 } },
            Notes = new[]
            {
                new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 12, Velocity = 80 },
                new ScoreNote { Voice = 0, Pitch = 62, Start = 12, Duration = 12, Velocity = 80 },
                new ScoreNote { Voice = 1, Pitch = 84, Start = 8, Duration = 2, Velocity = 80 },
            },
        };
        var rotation = new Rotation();
        rotation.Add(score);
        var conductor = new Conductor(rotation, Plan(100, HouseGestures.Breath));
        Assert.That(Find(conductor, 60).BreathPerMille, Is.EqualTo(1000));
        Assert.That(Find(conductor, 60).EndSample, Is.EqualTo(3000 - 90));
        Assert.That(Find(conductor, 62).BreathPerMille, Is.EqualTo(1000));
        conductor.Mix(new float[100], 1, 1f);
        conductor.SetIntensity(1);
        conductor.Mix(new float[2000], 1, 1f);
        // Joined at 2000: the sounding note keeps its attack and breath; its end follows the
        // new reading (response 847: a 76-sample lift). The next phrase start breathes anew.
        Assert.That(Find(conductor, 84).StartSample, Is.EqualTo(2000));
        Assert.That(Find(conductor, 60).BreathPerMille, Is.EqualTo(1000));
        Assert.That(Find(conductor, 60).EndSample, Is.EqualTo(3000 - 76));
        Assert.That(Find(conductor, 62).BreathPerMille, Is.EqualTo(847));
    }

    private static ScheduledNote Find(Conductor conductor, int pitch)
    {
        foreach (ScheduledNote n in conductor.Scheduled())
            if (n.Pitch == pitch) return n;
        Assert.Fail("missing pitch " + pitch);
        return default;
    }

    private static float[] Mix(Score score, int frames, int chunk, int rate, HouseGestures gestures = HouseGestures.All)
    {
        var rotation = new Rotation();
        rotation.Add(score);
        var conductor = new Conductor(rotation, Plan(100, gestures, rate: rate));
        var mixed = new float[frames];
        var buffer = new float[chunk];
        for (int at = 0; at < frames; at += chunk)
        {
            int n = Math.Min(chunk, frames - at);
            if (n != chunk) buffer = new float[n];
            conductor.Mix(buffer, 1, 1f);
            Array.Copy(buffer, 0, mixed, at, n);
        }
        return mixed;
    }

    // Projection of a window onto one harmonic; the window holds whole periods of the fundamental.
    private static double Partial(Func<double, double> wave, double freq, int h, double from, double to, int rate)
    {
        double re = 0, im = 0;
        int n = 0;
        for (long i = (long)Math.Round(from * rate); i < (long)Math.Round(to * rate); i++, n++)
        {
            double t = (double)i / rate;
            double s = wave(t);
            re += s * Math.Cos(2 * Math.PI * freq * h * t);
            im += s * Math.Sin(2 * Math.PI * freq * h * t);
        }
        return 2 * Math.Sqrt(re * re + im * im) / n;
    }

    private static double Brightness(Func<double, double> wave, double freq, double from, double to)
    {
        double upper = 0;
        for (int h = 2; h <= 5; h++) upper += Partial(wave, freq, h, from, to, 48000);
        return upper / Partial(wave, freq, 1, from, to, 48000);
    }

    [TestCase(Timbre.Strings)]
    [TestCase(Timbre.Horn)]
    public void A_Breath_Start_Blooms_Dark_To_Bright(Timbre timbre)
    {
        // A fade scales every partial alike, so it cannot pass this: only the ratio is measured.
        Func<double, double> page = t => Synth.Wave(timbre, 200, t, 1.0, 1.0);
        Func<double, double> breath = t => Synth.Wave(timbre, 200, t, 1.0, 1.0, 1000);
        Assert.That(Brightness(breath, 200, 0.010, 0.030), Is.LessThan(Brightness(page, 200, 0.010, 0.030) * 0.85));
        Assert.That(Brightness(breath, 200, 0.300, 0.320), Is.EqualTo(Brightness(page, 200, 0.300, 0.320)).Within(2).Percent);
    }

    [Test]
    public void The_Bow_Bite_Speaks_Sooner_Not_Later()
    {
        double pageEnergy = 0, biteEnergy = 0;
        for (int i = 240; i < 720; i++)
        {
            double t = i / 48000.0;
            double a = Synth.Wave(Timbre.Strings, 200, t, 1.0, 1.0);
            double b = Synth.Wave(Timbre.Strings, 200, t, 1.0, 1.0, 1000);
            pageEnergy += a * a;
            biteEnergy += b * b;
        }
        Assert.That(biteEnergy, Is.GreaterThan(pageEnergy * 1.5));
    }

    [TestCase(Timbre.Strings, 0)]
    [TestCase(Timbre.Horn, 0)]
    [TestCase(Timbre.Piano, 1000)]
    [TestCase(Timbre.Bell, 1000)]
    public void Breath_Zero_And_Struck_Timbres_Are_The_Page(Timbre timbre, long breath)
    {
        for (int i = 0; i < 4800; i += 7)
        {
            double t = i / 48000.0;
            Assert.That(Synth.Wave(timbre, 220, t, 0.1, 0.1, breath), Is.EqualTo(Synth.Wave(timbre, 220, t, 0.1, 0.1)));
        }
        var plain = new float[4800];
        var shaped = new float[4800];
        Synth.Add(timbre, 57, 90, 0, 4800, 48000, 0, 4800, plain, 0);
        Synth.Add(timbre, 57, 90, 0, 4800, 48000, 0, 4800, shaped, 0, -1, breath);
        Assert.That(shaped, Is.EqualTo(plain));
    }

    [TestCase(Timbre.Strings)]
    [TestCase(Timbre.Horn)]
    public void A_Breath_Start_Has_No_Clicks(Timbre timbre)
    {
        // A phase or envelope jump at the straight-tone, vibrato-ramp or bloom boundaries would
        // show as a sample step far above the steady tone's.
        double pageStep = 0, breathStep = 0;
        double prevA = 0, prevB = 0;
        for (int i = 1; i < 24000; i++)
        {
            double t = i / 48000.0;
            double a = Synth.Wave(timbre, 440, t, 0.5, 0.5);
            double b = Synth.Wave(timbre, 440, t, 0.5, 0.5, 1000);
            pageStep = Math.Max(pageStep, Math.Abs(a - prevA));
            breathStep = Math.Max(breathStep, Math.Abs(b - prevB));
            prevA = a;
            prevB = b;
        }
        Assert.That(breathStep, Is.LessThanOrEqualTo(pageStep * 1.05));
    }

    [Test]
    public void A_Huge_Breath_Stays_Finite()
    {
        var dst = new float[4800];
        Synth.Add(Timbre.Strings, 57, 127, 0, 4800, 48000, 0, 4800, dst, 0, -1, (long)int.MaxValue * 10);
        Synth.Add(Timbre.Horn, 57, 127, 0, 4800, 48000, 0, 4800, dst, 0, -1, long.MaxValue);
        float peak = 0;
        foreach (float s in dst)
        {
            Assert.That(float.IsFinite(s), Is.True);
            peak = Math.Max(peak, Math.Abs(s));
        }
        Assert.That(peak, Is.GreaterThan(0.01f));
    }

    [Test]
    public void A_Bow_Delayed_Note_Does_Not_Sound_Into_Another_Desks_Phrase_Entrance()
    {
        // 300 bpm, four ticks per quarter, 10 kHz: one tick is 500 samples. Desk 0 plays a fast
        // separate-bow run (ticks 0-5) that the bow carries late; desk 1 enters at tick 5 with the
        // new phrase. The lift opens silence before the section's earliest entrance (desk 1), so a
        // desk-0 note the bow has carried to that entrance or past it must not sound into it.
        var score = new Score
        {
            Id = "desks",
            Divisions = 4,
            BeatsPerBar = 4,
            TempoBpm = 300,
            LengthTicks = 16,
            Voices = new[] { new Voice { Id = "strings", Timbre = Timbre.Strings } },
            Phrases = new[] { new PhraseMark { Start = 0, End = 5 }, new PhraseMark { Start = 5, End = 16 } },
            Notes = new[]
            {
                new ScoreNote { Voice = 0, Pitch = 62, Start = 0, Duration = 1, Velocity = 80 },
                new ScoreNote { Voice = 0, Pitch = 62, Start = 1, Duration = 1, Velocity = 80 },
                new ScoreNote { Voice = 0, Pitch = 62, Start = 2, Duration = 1, Velocity = 80 },
                new ScoreNote { Voice = 0, Pitch = 62, Start = 3, Duration = 1, Velocity = 80 },
                new ScoreNote { Voice = 0, Pitch = 62, Start = 4, Duration = 1, Velocity = 80 },
                new ScoreNote { Voice = 0, Pitch = 62, Start = 5, Duration = 1, Velocity = 80 },
                new ScoreNote { Voice = 0, Pitch = 69, Start = 5, Duration = 4, Velocity = 80 },
            },
        };
        Realization made = Play(score, Plan(100, HouseGestures.Bowing | HouseGestures.Breath, rate: 10000));
        // Desk 1's entrance is the section's earliest attack from tick 5 on: the lift's anchor.
        RealizedNote entrance = made.Notes.Single(n => n.Index == 6);
        long anchor = entrance.StartSample;
        Assert.That(anchor, Is.EqualTo(2500));
        // The bow has carried desk 0's ticks 3 and 4 past the entrance.
        Assert.That(made.Notes.Single(n => n.Index == 3).StartSample, Is.GreaterThanOrEqualTo(anchor));
        Assert.That(made.Notes.Single(n => n.Index == 4).StartSample, Is.GreaterThanOrEqualTo(anchor));
        // No note written before the entrance may sound at or after it: a sounding pre-entrance
        // note ends by the anchor, and one the bow has overtaken is silent.
        foreach (RealizedNote note in made.Notes)
        {
            if (note.Tick >= 5) continue;
            if (note.EndSample > note.StartSample)
                Assert.That(note.EndSample, Is.LessThanOrEqualTo(anchor), "note " + note.Index + " sounds into the entrance");
        }
    }

    [Test]
    public void A_Silenced_Note_Does_Not_Extend_The_Piece()
    {
        // Desk 0's run is carried late; the note at tick 4 is silenced by the lift at the tick-5
        // entrance. Its late attack must not add trailing silence to the piece's sounding length.
        var score = new Score
        {
            Id = "silence-length",
            Divisions = 4,
            BeatsPerBar = 4,
            TempoBpm = 300,
            LengthTicks = 6,
            Voices = new[] { new Voice { Id = "strings", Timbre = Timbre.Strings } },
            Phrases = new[] { new PhraseMark { Start = 0, End = 5 }, new PhraseMark { Start = 5, End = 6 } },
            Notes = new[]
            {
                new ScoreNote { Voice = 0, Pitch = 62, Start = 0, Duration = 1, Velocity = 80 },
                new ScoreNote { Voice = 0, Pitch = 62, Start = 1, Duration = 1, Velocity = 80 },
                new ScoreNote { Voice = 0, Pitch = 62, Start = 2, Duration = 1, Velocity = 80 },
                new ScoreNote { Voice = 0, Pitch = 62, Start = 3, Duration = 1, Velocity = 80 },
                new ScoreNote { Voice = 0, Pitch = 62, Start = 4, Duration = 2, Velocity = 80 },
                new ScoreNote { Voice = 0, Pitch = 69, Start = 5, Duration = 1, Velocity = 80 },
            },
        };
        Realization made = Play(score, Plan(100, HouseGestures.Bowing | HouseGestures.Breath, rate: 10000));
        // The written and audible end is tick 6 (3000 samples); the silenced tick-4 attack is later.
        Assert.That(made.Notes.Single(n => n.Index == 4).EndSample, Is.EqualTo(made.Notes.Single(n => n.Index == 4).StartSample));
        Assert.That(made.LengthSamples, Is.EqualTo(3000));
    }

    [Test]
    public void A_Join_Does_Not_Push_A_Breath_Cut_Note_Into_The_Entrance()
    {
        // Desk 0 runs separate bows through tick 20; desk 1 enters at tick 20 with the new phrase.
        // A 0->3 re-reading clamps the pending notes and the bow re-spacing pushes them late; the
        // breath lift must still hold against the joined attacks, not the fresh reading's.
        var notes = new ScoreNote[22];
        for (int i = 0; i <= 20; i++)
            notes[i] = new ScoreNote { Voice = 0, Pitch = 62, Start = i, Duration = 1, Velocity = 80 };
        notes[21] = new ScoreNote { Voice = 0, Pitch = 69, Start = 20, Duration = 4, Velocity = 80 };
        var score = new Score
        {
            Id = "join-breath",
            Divisions = 4,
            BeatsPerBar = 4,
            TempoBpm = 300,
            LengthTicks = 32,
            Voices = new[] { new Voice { Id = "strings", Timbre = Timbre.Strings } },
            Phrases = new[] { new PhraseMark { Start = 0, End = 20 }, new PhraseMark { Start = 20, End = 32 } },
            Notes = notes,
        };
        var rotation = new Rotation();
        rotation.Add(score);
        var conductor = new Conductor(rotation, new PerformancePlan(1, 0, 100, 10000) { Gestures = HouseGestures.Bowing | HouseGestures.Breath });
        conductor.Mix(new float[100], 1, 1f);
        conductor.SetIntensity(3);
        conductor.Mix(new float[7901], 1, 1f);
        long anchor = 0;
        foreach (ScheduledNote note in conductor.Scheduled())
            if (note.Index == 21) anchor = note.StartSample;
        Assert.That(anchor, Is.EqualTo(10000));
        foreach (ScheduledNote note in conductor.Scheduled())
        {
            if (note.Timbre != Timbre.Strings || note.Tick >= 20) continue;
            if (note.EndSample > note.StartSample)
                Assert.That(note.EndSample, Is.LessThanOrEqualTo(anchor), "note " + note.Index + " sounds into the entrance after the join");
        }
    }
}

public class HandTests
{
    // 60 bpm, four ticks per quarter: one tick is 250 ms, 2500 samples at 10 kHz.
    private static Score Hands(PianoHand hand, params ScoreNote[] notes) => new Score
    {
        Id = "hands",
        Divisions = 4,
        BeatsPerBar = 4,
        TempoBpm = 60,
        Voices = new[] { new Voice { Id = "piano", Timbre = Timbre.Piano, Hand = hand } },
        Notes = notes,
    };

    private static ScoreNote At(int pitch, long start, long duration, int voice = 0)
        => new ScoreNote { Voice = voice, Pitch = pitch, Start = start, Duration = duration, Velocity = 80 };

    private static PerformancePlan Plan(int expression, HouseGestures gestures, int level = 0, int rate = 10000)
        => new PerformancePlan(1, level, expression, rate) { Gestures = gestures };

    private static Realization Play(Score score, PerformancePlan plan)
    {
        var issues = new List<string>();
        Realization made = Performer.Realize(score, plan, issues);
        Assert.That(issues, Is.Empty, string.Join("; ", issues));
        return made;
    }

    private static RealizedNote Written(Realization made, int index)
    {
        foreach (RealizedNote note in made.Notes)
            if (note.Index == index) return note;
        Assert.Fail("missing note " + index);
        return default;
    }

    private static List<string> Check(Score score)
    {
        var notices = new List<string>();
        Assert.That(Technique.Check(score, notices), Is.True);
        return notices;
    }

    private static void AssertSame(Realization a, Realization b)
    {
        Assert.That(a.Notes.Length, Is.EqualTo(b.Notes.Length));
        for (int i = 0; i < a.Notes.Length; i++)
        {
            Assert.That(a.Notes[i].StartSample, Is.EqualTo(b.Notes[i].StartSample), "start of " + i);
            Assert.That(a.Notes[i].EndSample, Is.EqualTo(b.Notes[i].EndSample), "end of " + i);
            Assert.That(a.Notes[i].DecayEndSample, Is.EqualTo(b.Notes[i].DecayEndSample), "decay of " + i);
            Assert.That(a.Notes[i].Velocity, Is.EqualTo(b.Notes[i].Velocity), "velocity of " + i);
        }
        Assert.That(a.LengthSamples, Is.EqualTo(b.LengthSamples));
    }

    [Test]
    public void Hands_Are_The_Page_At_Expression_Zero_And_When_Off()
    {
        Score stride = Repertoire.LanternStride();
        AssertSame(Play(stride, Plan(0, HouseGestures.All)), Play(stride, Plan(100, HouseGestures.None)));
        AssertSame(Play(stride, Plan(0, HouseGestures.Hands)), Play(stride, Plan(0, HouseGestures.None)));
        // The study is written to need the hands: with them the left hand's first bass note
        // leaves early for the leap to its chord.
        Realization off = Play(stride, Plan(100, HouseGestures.All & ~HouseGestures.Hands));
        Realization on = Play(stride, Plan(100, HouseGestures.All));
        Assert.That(Written(on, 0).EndSample, Is.LessThan(Written(off, 0).EndSample));
    }

    [Test]
    public void The_Shipped_Pieces_Ask_Nothing_Impossible_And_Do_Not_Move()
    {
        foreach (Score score in new[] { Repertoire.LanternPrelude(), Repertoire.LanternCadence() })
        {
            Assert.That(Check(score), Is.Empty, score.Id);
            AssertSame(Play(score, Plan(100, HouseGestures.All, level: 3)),
                Play(score, Plan(100, HouseGestures.All & ~HouseGestures.Hands, level: 3)));
        }
    }

    [Test]
    public void A_Chord_Out_Of_Reach_Rolls_Upward()
    {
        // C3 to E4 is 16 semitones: the hand rolls it over 60 ms at expression 100.
        Score score = Hands(PianoHand.Left, At(48, 0, 4), At(55, 0, 4), At(64, 0, 4));
        Realization full = Play(score, Plan(100, HouseGestures.Hands));
        Assert.That(Written(full, 0).StartSample, Is.EqualTo(0));
        Assert.That(Written(full, 1).StartSample, Is.EqualTo(300));
        Assert.That(Written(full, 2).StartSample, Is.EqualTo(600));
        // The finger keeps the written length.
        Assert.That(Written(full, 2).EndSample, Is.EqualTo(10600));
        Realization more = Play(score, Plan(200, HouseGestures.Hands));
        Assert.That(Written(more, 2).StartSample, Is.EqualTo(1200));
        Assert.That(Check(score).Single(), Does.Contain("left hand spans 16 semitones"));
    }

    [Test]
    public void The_Reach_Roll_And_The_House_Roll_Do_Not_Add()
    {
        Score score = Hands(PianoHand.Left, At(48, 0, 4), At(64, 0, 4));
        // The house roll spans at most 48 ms at expression 100: the hand's 60 ms is wider and
        // replaces it rather than adding to it, at every expression.
        foreach (int expression in new[] { 50, 100, 300 })
        {
            Realization both = Play(score, Plan(expression, HouseGestures.Roll | HouseGestures.Hands));
            Realization roll = Play(score, Plan(expression, HouseGestures.Roll));
            Assert.That(Written(roll, 1).StartSample, Is.GreaterThan(0).And.LessThan(6 * expression));
            Assert.That(Written(both, 0).StartSample, Is.EqualTo(0));
            Assert.That(Written(both, 1).StartSample, Is.EqualTo(6 * expression));
        }
    }

    [Test]
    public void A_Reach_Roll_Keeps_The_Melody_Lead()
    {
        var score = new Score
        {
            Id = "lead",
            Divisions = 4,
            TempoBpm = 60,
            Voices = new[]
            {
                new Voice { Id = "bass", Timbre = Timbre.Piano, Hand = PianoHand.Left },
                new Voice { Id = "tune", Timbre = Timbre.Piano, Hand = PianoHand.Left, Priority = 5 },
            },
            Notes = new[] { At(48, 0, 4, 0), At(64, 0, 4, 1) },
        };
        // The lead puts the high key 100 ms ahead; the hand rolls in that order, never reversed.
        Realization made = Play(score, Plan(100, HouseGestures.Lead | HouseGestures.Hands));
        Assert.That(Written(made, 1).StartSample, Is.EqualTo(0));
        Assert.That(Written(made, 0).StartSample, Is.EqualTo(1000));
    }

    [Test]
    public void A_Hand_Never_Reorders_Its_Own_Attacks()
    {
        Score score = Hands(PianoHand.Right, At(60, 0, 1), At(96, 1, 1), At(97, 3, 1));
        score.TempoBpm = 300;
        foreach (int expression in new[] { 25, 100, 200, 900 })
        {
            Realization made = Play(score, Plan(expression, HouseGestures.Hands));
            Assert.That(Written(made, 1).StartSample, Is.GreaterThan(Written(made, 0).StartSample), "e" + expression);
            Assert.That(Written(made, 2).StartSample, Is.GreaterThan(Written(made, 1).StartSample), "e" + expression);
        }
    }

    [Test]
    public void A_Reach_Roll_Never_Reorders_A_Unison()
    {
        var score = new Score
        {
            Id = "unison",
            Divisions = 4,
            TempoBpm = 60,
            Voices = new[]
            {
                new Voice { Id = "a", Timbre = Timbre.Piano, Hand = PianoHand.Left, Priority = 2 },
                new Voice { Id = "b", Timbre = Timbre.Piano, Hand = PianoHand.Left, Priority = 1 },
                new Voice { Id = "c", Timbre = Timbre.Piano, Hand = PianoHand.Left },
            },
            Notes = new[] { At(64, 0, 4, 0), At(48, 0, 4, 1), At(64, 0, 4, 2) },
        };
        // The lead sounds them at 0, 200 and 400; the 60 ms roll keeps that order.
        Realization made = Play(score, Plan(100, HouseGestures.Lead | HouseGestures.Hands));
        Assert.That(Written(made, 0).StartSample, Is.EqualTo(0));
        Assert.That(Written(made, 1).StartSample, Is.EqualTo(300));
        Assert.That(Written(made, 2).StartSample, Is.EqualTo(600));
    }

    [Test]
    public void The_Early_Release_Only_Grows_With_Expression()
    {
        // 300 bpm: C4 for one tick, then C7. The hand leaves C4 as soon as it is struck from
        // expression 100 up, and never gives the note back at a larger expression.
        Score score = Hands(PianoHand.Right, At(60, 0, 1), At(96, 1, 1));
        score.TempoBpm = 300;
        long previous = long.MaxValue;
        foreach (int expression in new[] { 10, 50, 100, 150, 400 })
        {
            long end = Written(Play(score, Plan(expression, HouseGestures.Hands)), 0).EndSample;
            Assert.That(end, Is.LessThanOrEqualTo(previous), "e" + expression);
            previous = end;
        }
        Assert.That(previous, Is.EqualTo(1));
    }

    [Test]
    public void A_Key_Struck_After_The_Pedal_Lifts_Leaves_Early_Too()
    {
        // 600 bpm: the pedal lifts at 750, the C7 lands at 1101 and must leave for the C4 that
        // follows, 110 ms before the hand lands there at 2202.
        Score score = Hands(PianoHand.Right, At(60, 0, 1), At(96, 1, 1), At(60, 2, 1));
        score.TempoBpm = 600;
        score.Pedals = new[] { new PedalMark { Start = 0, End = 3 } };
        Realization made = Play(score, Plan(100, HouseGestures.Hands));
        Assert.That(Written(made, 1).StartSample, Is.EqualTo(1101));
        Assert.That(Written(made, 2).StartSample, Is.EqualTo(2202));
        Assert.That(Written(made, 1).EndSample, Is.EqualTo(1102));
    }

    [Test]
    public void The_Early_Release_Grows_From_Nothing()
    {
        // 100 Hz: one tick is 25 samples. C2 is held to tick 8; C5 at tick 4 is a leap of 110 ms,
        // 11 samples. The full cut ends C2 at 100 - 11 = 89; expression 1 cuts a hundredth of it.
        Score score = Hands(PianoHand.Left, At(36, 0, 8), At(72, 4, 4));
        Assert.That(Written(Play(score, Plan(100, HouseGestures.Hands, rate: 100)), 0).EndSample, Is.EqualTo(89));
        Assert.That(Written(Play(score, Plan(1, HouseGestures.Hands, rate: 100)), 0).EndSample, Is.EqualTo(199));
        Assert.That(Written(Play(score, Plan(0, HouseGestures.Hands, rate: 100)), 0).EndSample, Is.EqualTo(200));
    }

    [Test]
    public void A_Leap_Arrives_Late_And_The_Lateness_Carries()
    {
        // 300 bpm: one tick is 50 ms, 500 samples. C4 to C7 is 22 semitones past reach: 110 ms.
        Score score = Hands(PianoHand.Right, At(60, 0, 1), At(96, 1, 1), At(60, 2, 1), At(96, 3, 1));
        score.TempoBpm = 300;
        Realization full = Play(score, Plan(100, HouseGestures.Hands));
        Assert.That(Written(full, 0).StartSample, Is.EqualTo(0));
        Assert.That(Written(full, 1).StartSample, Is.EqualTo(1101));
        Assert.That(Written(full, 2).StartSample, Is.EqualTo(2202));
        Assert.That(Written(full, 3).StartSample, Is.EqualTo(3303));
        // The hand leaves C4 the travel time before it lands on C7; one sample is the floor.
        Assert.That(Written(full, 0).EndSample, Is.EqualTo(1));
        Realization half = Play(score, Plan(50, HouseGestures.Hands));
        // Half the expression travels half as long: 0 + 1 + 550.
        Assert.That(Written(half, 1).StartSample, Is.EqualTo(551));
        List<string> notices = Check(score);
        Assert.That(notices.Count, Is.EqualTo(3));
        Assert.That(notices[0], Does.Contain("right hand leaps 22 semitones past its reach in 50.0 ms; the move takes 110.0 ms"));
    }

    [Test]
    public void The_Hand_Leaves_Early_For_A_Leap_But_The_Pedal_Holds_The_Sound()
    {
        // C2 to C5 is 22 semitones past reach: the hand leaves C2 110 ms before C5.
        Score dry = Hands(PianoHand.Left, At(36, 0, 4), At(72, 4, 4));
        Realization made = Play(dry, Plan(100, HouseGestures.Hands));
        Assert.That(Written(made, 0).EndSample, Is.EqualTo(10000 - 1100));
        Assert.That(Written(made, 1).StartSample, Is.EqualTo(10000));
        Assert.That(Check(dry), Is.Empty);

        Score wet = Hands(PianoHand.Left, At(36, 0, 4), At(72, 4, 4));
        wet.Pedals = new[] { new PedalMark { Start = 0, End = 8 } };
        Realization pedaled = Play(wet, Plan(100, HouseGestures.Hands));
        Assert.That(Written(pedaled, 0).EndSample, Is.EqualTo(20000));
    }

    [Test]
    public void A_Late_Pedaled_Note_Keeps_The_Pedal_Lift()
    {
        Score score = Hands(PianoHand.Right, At(60, 0, 1), At(96, 1, 1));
        score.TempoBpm = 300;
        score.Pedals = new[] { new PedalMark { Start = 0, End = 4 } };
        Realization made = Play(score, Plan(100, HouseGestures.Hands));
        Assert.That(Written(made, 1).StartSample, Is.EqualTo(1101));
        Assert.That(Written(made, 1).EndSample, Is.EqualTo(2000));
        // At 600 bpm the pedal lifts at sample 750, before the hand lands at 1101: a key struck
        // after the lift is not held by it and keeps its length.
        score.TempoBpm = 600;
        score.Pedals = new[] { new PedalMark { Start = 0, End = 3 } };
        made = Play(score, Plan(100, HouseGestures.Hands));
        Assert.That(Written(made, 1).StartSample, Is.EqualTo(1101));
        Assert.That(Written(made, 1).EndSample, Is.EqualTo(750 + 1101 - 250));
    }

    [Test]
    public void A_Move_Within_Reach_Needs_No_Travel()
    {
        // The prelude's C4 to A4: nine semitones, the fingers cover it.
        Score score = Hands(PianoHand.Right, At(60, 0, 4), At(69, 4, 4));
        score.Notes[0].Articulation = Articulation.Legato;
        AssertSame(Play(score, Plan(100, HouseGestures.All)),
            Play(score, Plan(100, HouseGestures.All & ~HouseGestures.Hands)));
    }

    [Test]
    public void A_Hand_Has_Five_Fingers()
    {
        Score score = Hands(PianoHand.Left, At(60, 0, 4), At(62, 0, 4), At(64, 0, 4), At(65, 0, 4), At(67, 0, 4), At(69, 0, 4));
        Assert.That(Check(score).Single(), Does.Contain("left hand must strike 6 keys at once; a hand has 5 fingers"));
        Realization made = Play(score, Plan(100, HouseGestures.Hands));
        Assert.That(Written(made, 5).StartSample, Is.EqualTo(600));
    }

    [Test]
    public void Leap_Notices_Use_The_Written_Tempo()
    {
        Score score = Hands(PianoHand.Right, At(60, 0, 1), At(96, 1, 1));
        score.TempoBpm = 300;
        Assert.That(Check(score).Count, Is.EqualTo(1));
        // A written slowing to 40 % makes the tick 125 ms: the leap fits.
        score.TempoMarks = new[] { new TempoMark { Start = 0, End = 8, FromPerMille = 400, ToPerMille = 400 } };
        Assert.That(Check(score), Is.Empty);
    }

    [Test]
    public void A_Leap_That_Takes_Exactly_The_Written_Time_Fits()
    {
        // 120 bpm, 100 divisions, seven times as fast: seven ticks are exactly 5 ms, and a leap
        // one semitone past reach takes exactly 5 ms. Per-tick truncation must not flag it.
        Score score = Hands(PianoHand.Right, At(60, 0, 7), At(75, 7, 7));
        score.TempoBpm = 120;
        score.Divisions = 100;
        score.TempoMarks = new[] { new TempoMark { Start = 0, End = 14, FromPerMille = 7000, ToPerMille = 7000 } };
        Assert.That(Check(score), Is.Empty);
        score.Notes[1].Pitch = 76;
        Assert.That(Check(score).Single(), Does.Contain("leaps 2 semitones"));
        // At the written tempo every tick is exact, so a leap just short of its time is reported:
        // 5,000,000 ticks at 31 bpm and 1,935,483,871 divisions fall just short of 5 ms.
        Score exact = Hands(PianoHand.Right, At(60, 0, 1), At(75, 5000000, 1));
        exact.TempoBpm = 31;
        exact.Divisions = 1935483871;
        Assert.That(Check(exact).Single(), Does.Contain("leaps 1 semitones"));
    }

    [Test]
    public void A_Key_Written_In_Both_Hands_Is_Struck_Once()
    {
        var score = new Score
        {
            Id = "shared",
            Divisions = 4,
            TempoBpm = 60,
            Voices = new[]
            {
                new Voice { Id = "left", Timbre = Timbre.Piano, Hand = PianoHand.Left },
                new Voice { Id = "right", Timbre = Timbre.Piano, Hand = PianoHand.Right },
            },
            Notes = new[]
            {
                At(48, 0, 4, 0), At(50, 0, 4, 0), At(52, 0, 4, 0), At(53, 0, 4, 0), At(55, 0, 4, 0),
                At(55, 0, 4, 1), At(60, 0, 4, 1), At(62, 0, 4, 1), At(64, 0, 4, 1), At(65, 0, 4, 1), At(67, 0, 4, 1),
            },
        };
        // Both hands would hold G3; the left hand, with fewer keys, strikes it for both voices.
        Assert.That(Check(score), Is.Empty);
        Assert.That(HandPlanner.Plan(score).Hand[5], Is.EqualTo(0));
    }

    [Test]
    public void Auto_Splits_Each_Onset_Between_The_Hands()
    {
        // Lantern Cadence: A2 D3 A3, then F4, then D2 D3 D4.
        Score cadence = Repertoire.LanternCadence();
        HandPlan plan = HandPlanner.Plan(cadence);
        Assert.That(plan.Hand.Take(3), Is.All.EqualTo(0));
        Assert.That(plan.Hand[3], Is.EqualTo(1));
        Assert.That(plan.Hand[4], Is.EqualTo(0));
        Assert.That(plan.Hand[5], Is.EqualTo(0));
        Assert.That(plan.Hand[6], Is.EqualTo(1));
        // A lone key goes to the hand that need not travel, even across middle C.
        Score score = Hands(PianoHand.Auto, At(36, 0, 4), At(72, 0, 4), At(59, 4, 4));
        Assert.That(HandPlanner.Plan(score).Hand, Is.EqualTo(new[] { 0, 1, 1 }));
    }

    [Test]
    public void A_Fixed_Hand_Takes_Unisons_And_The_Rest_Split()
    {
        var score = new Score
        {
            Id = "mixed",
            Divisions = 4,
            TempoBpm = 60,
            Voices = new[]
            {
                new Voice { Id = "melody", Timbre = Timbre.Piano, Hand = PianoHand.Right },
                new Voice { Id = "inner", Timbre = Timbre.Piano },
            },
            Notes = new[] { At(72, 0, 4, 0), At(72, 0, 4, 1), At(40, 0, 4, 1), At(47, 0, 4, 1) },
        };
        Assert.That(HandPlanner.Plan(score).Hand, Is.EqualTo(new[] { 1, 1, 0, 0 }));
        Assert.That(Check(score), Is.Empty);
    }

    [Test]
    public void A_Hand_On_A_Non_Piano_Voice_Is_An_Issue_Everywhere()
    {
        Score score = Hands(PianoHand.Left, At(60, 0, 4));
        score.Voices[0].Timbre = Timbre.Strings;
        var issues = new List<string>();
        Performer.Realize(score, Plan(0, HouseGestures.All), issues);
        Assert.That(issues, Has.Some.Contains("names a hand but is not a piano voice"));
        var notices = new List<string>();
        Assert.That(Technique.Check(score, notices), Is.False);
        Assert.That(notices, Is.Empty);
        Assert.That(Technique.Check(null, notices), Is.False);
        // The conductor's copy keeps the hand, so it reports the same problem.
        var rotation = new Rotation();
        rotation.Add(score);
        var conductor = new Conductor(rotation, Plan(0, HouseGestures.All));
        Assert.That(conductor.Issues(), Has.Some.Contains("names a hand but is not a piano voice"));
        score.Voices[0].Timbre = Timbre.Piano;
        score.Voices[0].Hand = (PianoHand)7;
        issues.Clear();
        Performer.Realize(score, Plan(0, HouseGestures.All), issues);
        Assert.That(issues, Has.Some.Contains("hand must be Auto, Left or Right"));
    }

    [Test]
    public void Stride_Is_Deterministic_And_Reports_Its_Three_Impossibilities()
    {
        Score stride = Repertoire.LanternStride();
        AssertSame(Play(stride, Plan(140, HouseGestures.All, level: 1)), Play(stride, Plan(140, HouseGestures.All, level: 1)));
        List<string> notices = Check(stride);
        Assert.That(notices.Count, Is.EqualTo(3));
        Assert.That(notices[0], Does.Contain("bar 3, tick 87").And.Contain("right hand leaps 22 semitones"));
        Assert.That(notices[1], Does.Contain("bar 4, tick 96").And.Contain("right hand spans 15"));
        Assert.That(notices[2], Does.Contain("bar 4, tick 104").And.Contain("left hand spans 15"));
    }
}

public class InstrumentTests
{
    // 60 bpm, twenty ticks per quarter: one tick is 50 ms, so twelve seconds is 240 ticks and
    // the 150 ms catch breath is three ticks.
    private static Score Band(params ScoreNote[] notes) => new Score
    {
        Id = "band",
        Divisions = 20,
        BeatsPerBar = 4,
        TempoBpm = 60,
        Voices = new[]
        {
            new Voice { Id = "horn", Timbre = Timbre.Horn },
            new Voice { Id = "horn-2", Timbre = Timbre.Horn, EnterAtLevel = 99 },
            new Voice { Id = "strings", Timbre = Timbre.Strings },
            new Voice { Id = "piano", Timbre = Timbre.Piano, Hand = PianoHand.Left },
            new Voice { Id = "bell", Timbre = Timbre.Bell },
        },
        Notes = notes,
    };

    private static ScoreNote At(int voice, int pitch, long start, long duration, Articulation art = Articulation.Sustain)
        => new ScoreNote { Voice = voice, Pitch = pitch, Start = start, Duration = duration, Velocity = 80, Articulation = art };

    private static List<string> Check(Score score)
    {
        var notices = new List<string>();
        Assert.That(Technique.Check(score, notices), Is.True);
        return notices;
    }

    [Test]
    public void A_Horn_Strikes_One_Note_At_A_Time()
    {
        List<string> chord = Check(Band(At(0, 60, 0, 10), At(0, 64, 0, 10)));
        Assert.That(chord.Single(), Is.EqualTo("music.horn: bar 1, tick 0, notes 0, 1: the horn 'horn' strikes 2 notes at once; one player sounds one note"));
        // A written unison is two notes too.
        Assert.That(Check(Band(At(0, 60, 0, 10), At(0, 60, 0, 10))).Single(), Does.Contain("strikes 2 notes at once"));
        List<string> overlap = Check(Band(At(0, 60, 0, 10), At(0, 62, 9, 10)));
        Assert.That(overlap.Single(), Is.EqualTo("music.horn: bar 1, tick 9, notes 0, 1: the horn 'horn' starts note 1 while note 0 still sounds; one player sounds one note"));
        // A note that ends on the next attack is done: the line is one player's.
        Assert.That(Check(Band(At(0, 60, 0, 10), At(0, 62, 10, 10))), Is.Empty);
    }

    [Test]
    public void Horn_Overlap_Reads_The_Written_Order_Not_The_Array_Order()
    {
        // Note 0 is written after note 1 in the array but starts later, under note 1's tail.
        List<string> notices = Check(Band(At(0, 62, 20, 10), At(0, 60, 0, 30), At(0, 64, 20, 10)));
        Assert.That(notices.Single(), Is.EqualTo("music.horn: bar 1, tick 20, notes 0, 1, 2: the horn 'horn' starts notes 0, 2 while note 1 still sounds; one player sounds one note"));
    }

    [Test]
    public void Two_Horns_Are_Two_Players_And_Strings_Are_A_Section()
    {
        Assert.That(Check(Band(At(0, 60, 0, 10), At(1, 64, 5, 10), At(2, 50, 0, 10), At(2, 57, 0, 10))), Is.Empty);
        // The second horn enters only at level 99, but the page still asks it: notices ignore intensity.
        List<string> both = Check(Band(At(1, 60, 4, 10), At(1, 64, 4, 10), At(0, 60, 4, 10), At(0, 67, 4, 10)));
        Assert.That(both.Count, Is.EqualTo(2));
        Assert.That(both[0], Does.Contain("notes 2, 3: the horn 'horn' strikes"));
        Assert.That(both[1], Does.Contain("notes 0, 1: the horn 'horn-2' strikes"));
    }

    [Test]
    public void Each_Instrument_Sounds_Inside_Its_House_Range()
    {
        // The strings notes are slurred so they ask no bow change: this test is about range.
        Assert.That(Check(Band(
            At(0, 35, 0, 1), At(0, 77, 1, 1),
            At(2, 28, 0, 1, Articulation.Legato), At(2, 103, 1, 1, Articulation.Legato),
            At(3, 21, 0, 1), At(3, 108, 100, 1),
            At(4, 0, 0, 1), At(4, 127, 1, 1))), Is.Empty);
        List<string> notices = Check(Band(
            At(0, 34, 0, 1), At(0, 78, 1, 1),
            At(2, 27, 0, 1, Articulation.Legato), At(2, 104, 1, 1, Articulation.Legato),
            At(3, 20, 0, 1), At(3, 109, 100, 1)));
        Assert.That(notices.Count, Is.EqualTo(6));
        Assert.That(notices[0], Is.EqualTo("music.range: bar 1, tick 0, note 0: the horn 'horn' sounds A#1 (MIDI 34), outside the horn's house sounding range B1 to F5 (MIDI 35 to 77)"));
        Assert.That(notices[1], Does.Contain("note 2: the strings 'strings' sounds D#1 (MIDI 27)").And.Contain("E1 to G7 (MIDI 28 to 103)"));
        Assert.That(notices[2], Does.Contain("note 4: the piano 'piano' sounds G#0 (MIDI 20)").And.Contain("A0 to C8 (MIDI 21 to 108)"));
        Assert.That(notices[3], Does.Contain("tick 1, note 1: the horn 'horn' sounds F#5 (MIDI 78)"));
        Assert.That(notices[4], Does.Contain("note 3: the strings 'strings' sounds G#7 (MIDI 104)"));
        Assert.That(notices[5], Does.Contain("tick 100, note 5: the piano 'piano' sounds C#8 (MIDI 109)"));
    }

    [Test]
    public void A_Horn_Line_Lasts_One_Breath()
    {
        Assert.That(Check(Band(At(0, 60, 0, 240))), Is.Empty);
        Assert.That(Check(Band(At(0, 60, 0, 241))).Single(),
            Is.EqualTo("music.horn: bar 1, tick 0, note 0: the horn 'horn' plays 12.050 s without a rest of 150 ms; one breath lasts 12.000 s"));
        // A 100 ms rest is no breath: the line runs on to the furthest release.
        List<string> short_ = Check(Band(At(0, 60, 0, 120), At(0, 62, 122, 120)));
        Assert.That(short_.Single(), Is.EqualTo("music.horn: bar 1, tick 0, notes 0, 1: the horn 'horn' plays 12.100 s from note 0 to the release of note 1 without a rest of 150 ms; one breath lasts 12.000 s"));
        // A 150 ms rest is.
        Assert.That(Check(Band(At(0, 60, 0, 120), At(0, 62, 123, 120))), Is.Empty);
        // The line's release is its furthest one, not its last attack's.
        List<string> nested = Check(Band(At(0, 60, 0, 250), At(0, 62, 10, 5)));
        Assert.That(nested[1], Is.EqualTo("music.horn: bar 1, tick 0, note 0: the horn 'horn' plays 12.500 s without a rest of 150 ms; one breath lasts 12.000 s"));
    }

    [Test]
    public void A_Breath_Notice_Says_Which_Note_Starts_And_Which_Ends_The_Line()
    {
        // Note 1 starts the line; note 0, written later in time but first in the array, sets its release.
        List<string> notices = Check(Band(At(0, 62, 30, 220), At(0, 60, 0, 40)));
        Assert.That(notices.Count, Is.EqualTo(2));
        Assert.That(notices[0], Does.Contain("tick 30, notes 0, 1: the horn 'horn' starts note 0 while note 1 still sounds"));
        Assert.That(notices[1], Is.EqualTo("music.horn: bar 1, tick 0, notes 0, 1: the horn 'horn' plays 12.500 s from note 1 to the release of note 0 without a rest of 150 ms; one breath lasts 12.000 s"));
    }

    [Test]
    public void A_Written_Staccato_Leaves_A_Rest()
    {
        // Played on the page, the staccato note sounds half its length, so 62 ticks of rest follow.
        Assert.That(Check(Band(At(0, 60, 0, 124, Articulation.Staccato), At(0, 62, 124, 120))), Is.Empty);
        Assert.That(Check(Band(At(0, 60, 0, 124), At(0, 62, 124, 120))).Single(), Does.Contain("plays 12.200 s"));
    }

    [Test]
    public void Horn_Breath_Is_Timed_With_The_Tempo_Marks()
    {
        // Ten written seconds under a ritardando to half speed last longer than one breath.
        Score rit = Band(At(0, 60, 0, 200));
        rit.TempoMarks = new[] { new TempoMark { Start = 0, End = 200, FromPerMille = 1000, ToPerMille = 500 } };
        Assert.That(Check(rit).Single(), Does.Contain("without a rest"));
        Assert.That(Check(Band(At(0, 60, 0, 200))), Is.Empty);
        // At double speed one tick is 25 ms: 480 ticks is exactly one breath, 481 is more.
        Score fast = Band(At(0, 60, 0, 480));
        fast.TempoMarks = new[] { new TempoMark { Start = 0, End = 1000, FromPerMille = 2000, ToPerMille = 2000 } };
        Assert.That(Check(fast), Is.Empty);
        fast.Notes[0].Duration = 481;
        Assert.That(Check(fast).Single(), Does.Contain("plays 12.025 s"));
    }

    [Test]
    public void A_Clock_Overflow_Keeps_The_Other_Notices()
    {
        Score score = Band(At(0, 60, 0, 10), At(0, 64, 0, 10), At(0, 90, 20, 10));
        score.TempoBpm = int.MaxValue;
        score.Divisions = int.MaxValue;
        List<string> notices = Check(score);
        Assert.That(notices.Count, Is.EqualTo(3));
        Assert.That(notices[0], Does.Contain("strikes 2 notes at once"));
        Assert.That(notices[1], Is.EqualTo("music.horn: the written time does not fit in 64-bit microseconds; horn breath is not checked"));
        Assert.That(notices[2], Does.StartWith("music.range:").And.Contain("note 2"));
    }

    [Test]
    public void Notices_Come_Hands_Then_Horn_Then_Range()
    {
        // C3 to E4 is out of one hand's reach.
        List<string> notices = Check(Band(At(4, 60, 0, 4), At(3, 48, 8, 4), At(3, 64, 8, 4), At(0, 60, 9, 10), At(0, 64, 9, 10), At(0, 30, 30, 4)));
        Assert.That(notices.Count, Is.EqualTo(3));
        Assert.That(notices[0], Does.StartWith("music.hand: bar 1, tick 8, notes 1, 2: the left hand spans 16"));
        Assert.That(notices[1], Does.StartWith("music.horn: bar 1, tick 9"));
        Assert.That(notices[2], Does.StartWith("music.range: bar 1, tick 30, note 5"));
    }

    [Test]
    public void The_Prelude_Horn_Breathes_Before_Bar_Seven()
    {
        Score prelude = Repertoire.LanternPrelude();
        Assert.That(Check(prelude), Is.Empty);
        // Written legato through bar 7 again, the line is one 13.3 s breath.
        foreach (ScoreNote note in prelude.Notes)
            if (note.Voice == 3 && note.Start == 88) note.Duration = 8;
        List<string> notices = Check(prelude);
        Assert.That(notices.Single(), Is.EqualTo("music.horn: bar 5, tick 64, notes 48, 55: the horn 'horn' plays 13.334 s from note 48 to the release of note 55 without a rest of 150 ms; one breath lasts 12.000 s"));
    }
}

public class BowingTests
{
    // 300 bpm, four ticks per quarter: one tick is 50 ms, 500 samples at 10 kHz. The bow's
    // 120 ms change is 1200 samples there, so consecutive ticks ask a bow change too fast.
    private static Score Strings(params ScoreNote[] notes) => new Score
    {
        Id = "strings",
        Divisions = 4,
        BeatsPerBar = 4,
        TempoBpm = 300,
        Voices = new[] { new Voice { Id = "strings", Timbre = Timbre.Strings } },
        Notes = notes,
    };

    private static ScoreNote At(int pitch, long start, long duration, Articulation art = Articulation.Sustain)
        => new ScoreNote { Voice = 0, Pitch = pitch, Start = start, Duration = duration, Velocity = 80, Articulation = art };

    private static PerformancePlan Plan(int expression, HouseGestures gestures, int level = 0, int rate = 10000)
        => new PerformancePlan(1, level, expression, rate) { Gestures = gestures };

    private static Realization Play(Score score, PerformancePlan plan)
    {
        var issues = new List<string>();
        Realization made = Performer.Realize(score, plan, issues);
        Assert.That(issues, Is.Empty, string.Join("; ", issues));
        return made;
    }

    private static RealizedNote Written(Realization made, int index)
    {
        foreach (RealizedNote note in made.Notes)
            if (note.Index == index) return note;
        Assert.Fail("missing note " + index);
        return default;
    }

    private static List<string> Check(Score score)
    {
        var notices = new List<string>();
        Assert.That(Technique.Check(score, notices), Is.True);
        return notices;
    }

    private static void AssertSame(Realization a, Realization b)
    {
        Assert.That(a.Notes.Length, Is.EqualTo(b.Notes.Length));
        for (int i = 0; i < a.Notes.Length; i++)
        {
            Assert.That(a.Notes[i].StartSample, Is.EqualTo(b.Notes[i].StartSample), "start of " + i);
            Assert.That(a.Notes[i].EndSample, Is.EqualTo(b.Notes[i].EndSample), "end of " + i);
            Assert.That(a.Notes[i].DecayEndSample, Is.EqualTo(b.Notes[i].DecayEndSample), "decay of " + i);
            Assert.That(a.Notes[i].Velocity, Is.EqualTo(b.Notes[i].Velocity), "velocity of " + i);
        }
        Assert.That(a.LengthSamples, Is.EqualTo(b.LengthSamples));
    }

    [Test]
    public void Bowing_Is_The_Page_At_Expression_Zero_And_When_Off()
    {
        Score study = Repertoire.LanternStrings();
        AssertSame(Play(study, Plan(0, HouseGestures.All)), Play(study, Plan(100, HouseGestures.None)));
        AssertSame(Play(study, Plan(0, HouseGestures.Bowing)), Play(study, Plan(0, HouseGestures.None)));
        // The study is written to need the bow: with it the run's second note arrives late.
        Realization off = Play(study, Plan(100, HouseGestures.All & ~HouseGestures.Bowing));
        Realization on = Play(study, Plan(100, HouseGestures.All));
        Assert.That(Written(on, 1).StartSample, Is.GreaterThan(Written(off, 1).StartSample));
    }

    [Test]
    public void The_Shipped_Pieces_Ask_No_Bow_Change_Impossible_And_Do_Not_Move()
    {
        foreach (Score score in new[] { Repertoire.LanternPrelude(), Repertoire.LanternCadence() })
        {
            Assert.That(Check(score), Is.Empty, score.Id);
            AssertSame(Play(score, Plan(100, HouseGestures.All, level: 3)),
                Play(score, Plan(100, HouseGestures.All & ~HouseGestures.Bowing, level: 3)));
        }
    }

    [Test]
    public void A_Too_Fast_Bow_Change_Arrives_Late_And_The_Lateness_Carries()
    {
        Score score = Strings(At(62, 0, 1), At(64, 1, 1), At(65, 2, 1), At(67, 3, 1));
        Realization full = Play(score, Plan(100, HouseGestures.Bowing));
        Assert.That(Written(full, 0).StartSample, Is.EqualTo(0));
        Assert.That(Written(full, 1).StartSample, Is.EqualTo(1200));
        Assert.That(Written(full, 2).StartSample, Is.EqualTo(2400));
        Assert.That(Written(full, 3).StartSample, Is.EqualTo(3600));
        // The bow keeps the written length: one tick is 500 samples.
        Assert.That(Written(full, 1).EndSample, Is.EqualTo(1700));
        Realization half = Play(score, Plan(50, HouseGestures.Bowing));
        // Half the expression needs half the spacing: 0 + 600.
        Assert.That(Written(half, 1).StartSample, Is.EqualTo(600));
        List<string> notices = Check(score);
        Assert.That(notices.Count, Is.EqualTo(3));
        Assert.That(notices[0], Does.Contain("the strings 'strings' changes bow in 50.0 ms; a bow change takes 120.0 ms"));
    }

    [Test]
    public void A_Slur_Needs_No_Bow_Change()
    {
        Score score = Strings(At(62, 0, 1, Articulation.Legato), At(64, 1, 1, Articulation.Legato), At(65, 2, 1, Articulation.Legato));
        Assert.That(Check(score), Is.Empty);
        AssertSame(Play(score, Plan(100, HouseGestures.Bowing)), Play(score, Plan(100, HouseGestures.None)));
    }

    [Test]
    public void A_Legato_Note_After_A_Rest_Starts_A_New_Bow()
    {
        // Legato only slurs when contiguous; after a rest the bow leaves the string and starts again.
        Score score = Strings(At(62, 0, 1, Articulation.Legato), At(64, 2, 1, Articulation.Legato));
        Assert.That(Check(score).Single(), Does.Contain("changes bow in 100.0 ms"));
    }

    [Test]
    public void Divisi_Desks_Bow_Independently()
    {
        // A divisi chord is two desks, not one player striking twice: no bow change, no notice.
        Assert.That(Check(Strings(At(62, 0, 4), At(69, 0, 4))), Is.Empty);
        // Each desk then steps on its own: one bow change per desk, not across them.
        List<string> notices = Check(Strings(At(62, 0, 1), At(69, 0, 1), At(64, 1, 1), At(71, 1, 1)));
        Assert.That(notices.Count, Is.EqualTo(2));
        Assert.That(notices[0], Does.Contain("notes 0, 2"));
        Assert.That(notices[1], Does.Contain("notes 1, 3"));
    }

    [Test]
    public void A_Bow_Change_That_Fits_Is_Left_As_Written()
    {
        // Three ticks at 300 bpm is 150 ms: the bow manages it.
        Score score = Strings(At(62, 0, 1), At(64, 3, 1));
        Assert.That(Check(score), Is.Empty);
        AssertSame(Play(score, Plan(100, HouseGestures.Bowing)), Play(score, Plan(100, HouseGestures.None)));
    }

    [Test]
    public void A_Bow_Change_Exactly_At_The_Limit_Fits()
    {
        // 250 bpm: one tick is 60 ms, two are exactly the bow's 120 ms.
        Score score = Strings(At(62, 0, 1), At(64, 2, 1));
        score.TempoBpm = 250;
        Assert.That(Check(score), Is.Empty);
        AssertSame(Play(score, Plan(100, HouseGestures.Bowing)), Play(score, Plan(100, HouseGestures.None)));
        Score fast = Strings(At(62, 0, 1), At(64, 1, 1));
        fast.TempoBpm = 250;
        Assert.That(Check(fast).Single(), Does.Contain("changes bow in 60.0 ms"));
    }

    [Test]
    public void Bow_Notices_Use_The_Written_Tempo()
    {
        Score score = Strings(At(62, 0, 1), At(64, 1, 1));
        Assert.That(Check(score).Count, Is.EqualTo(1));
        // A written slowing to 40 % makes the tick 125 ms: the bow change fits.
        score.TempoMarks = new[] { new TempoMark { Start = 0, End = 8, FromPerMille = 400, ToPerMille = 400 } };
        Assert.That(Check(score), Is.Empty);
    }

    [Test]
    public void The_Study_Is_Deterministic_And_Reports_Its_Three_Impossibilities()
    {
        Score study = Repertoire.LanternStrings();
        List<string> notices = Check(study);
        Assert.That(notices.Count, Is.EqualTo(3));
        Assert.That(notices[0], Does.Contain("notes 0, 1").And.Contain("changes bow in 93.7 ms"));
        Assert.That(notices[1], Does.Contain("notes 1, 2"));
        Assert.That(notices[2], Does.Contain("notes 2, 3"));
        AssertSame(Play(study, Plan(100, HouseGestures.All)), Play(study, Plan(100, HouseGestures.All)));
    }

    [Test]
    public void Notices_Come_Hands_Then_Bow_Then_Horn_Then_Range()
    {
        var score = new Score
        {
            Id = "order",
            Divisions = 4,
            BeatsPerBar = 4,
            TempoBpm = 300,
            Voices = new[]
            {
                new Voice { Id = "piano", Timbre = Timbre.Piano, Hand = PianoHand.Left },
                new Voice { Id = "strings", Timbre = Timbre.Strings },
                new Voice { Id = "horn", Timbre = Timbre.Horn },
            },
            Notes = new[]
            {
                new ScoreNote { Voice = 0, Pitch = 48, Start = 0, Duration = 1, Velocity = 80 },
                new ScoreNote { Voice = 0, Pitch = 64, Start = 0, Duration = 1, Velocity = 80 },
                new ScoreNote { Voice = 1, Pitch = 62, Start = 0, Duration = 1, Velocity = 80 },
                new ScoreNote { Voice = 1, Pitch = 64, Start = 1, Duration = 1, Velocity = 80 },
                new ScoreNote { Voice = 2, Pitch = 60, Start = 2, Duration = 1, Velocity = 80 },
                new ScoreNote { Voice = 2, Pitch = 64, Start = 2, Duration = 1, Velocity = 80 },
                new ScoreNote { Voice = 0, Pitch = 20, Start = 3, Duration = 1, Velocity = 80 },
            },
        };
        List<string> notices = Check(score);
        Assert.That(notices.Count, Is.EqualTo(4));
        Assert.That(notices[0], Does.StartWith("music.hand:"));
        Assert.That(notices[1], Does.StartWith("music.bow:"));
        Assert.That(notices[2], Does.StartWith("music.horn:"));
        Assert.That(notices[3], Does.StartWith("music.range:"));
    }

    [Test]
    public void A_Bow_Change_Notice_Ignores_Intensity()
    {
        var score = new Score
        {
            Id = "level",
            Divisions = 4,
            BeatsPerBar = 4,
            TempoBpm = 300,
            Voices = new[]
            {
                new Voice { Id = "s0", Timbre = Timbre.Strings },
                new Voice { Id = "s1", Timbre = Timbre.Strings, EnterAtLevel = 99 },
            },
            Notes = new[]
            {
                new ScoreNote { Voice = 1, Pitch = 62, Start = 0, Duration = 1, Velocity = 80 },
                new ScoreNote { Voice = 1, Pitch = 64, Start = 1, Duration = 1, Velocity = 80 },
            },
        };
        Assert.That(Check(score).Single(), Does.Contain("the strings 's1' changes bow"));
    }

    [Test]
    public void The_Bowing_Gesture_Scales_With_Intensity()
    {
        Score score = Strings(At(62, 0, 1), At(64, 1, 1));
        Realization level0 = Play(score, Plan(100, HouseGestures.Bowing, level: 0));
        Realization level3 = Play(score, Plan(100, HouseGestures.Bowing, level: 3));
        Assert.That(Written(level3, 1).StartSample, Is.LessThan(Written(level0, 1).StartSample));
    }

    [Test]
    public void A_Huge_Expression_Stays_Finite()
    {
        Score score = Strings(At(62, 0, 1), At(64, 1, 1));
        Realization made = Play(score, new PerformancePlan(1, 0, int.MaxValue, 10000) { Gestures = HouseGestures.Bowing });
        Assert.That(Written(made, 1).StartSample, Is.GreaterThan(0));
    }

    [Test]
    public void A_Slur_Is_Read_From_The_Written_Page_Not_The_Realized_Order()
    {
        // The strings notes are written first but sound after the piano's, so their realized
        // indexes differ from their written ones. The slur must still be read from the page.
        var score = new Score
        {
            Id = "mixed",
            Divisions = 4,
            BeatsPerBar = 4,
            TempoBpm = 300,
            Voices = new[]
            {
                new Voice { Id = "strings", Timbre = Timbre.Strings },
                new Voice { Id = "piano", Timbre = Timbre.Piano },
            },
            Notes = new[]
            {
                new ScoreNote { Voice = 0, Pitch = 62, Start = 10, Duration = 1, Velocity = 80, Articulation = Articulation.Legato },
                new ScoreNote { Voice = 0, Pitch = 64, Start = 11, Duration = 1, Velocity = 80, Articulation = Articulation.Legato },
                new ScoreNote { Voice = 1, Pitch = 60, Start = 0, Duration = 1, Velocity = 80 },
                new ScoreNote { Voice = 1, Pitch = 60, Start = 1, Duration = 1, Velocity = 80 },
                new ScoreNote { Voice = 1, Pitch = 60, Start = 2, Duration = 1, Velocity = 80 },
                new ScoreNote { Voice = 1, Pitch = 60, Start = 3, Duration = 1, Velocity = 80 },
                new ScoreNote { Voice = 1, Pitch = 60, Start = 4, Duration = 1, Velocity = 80 },
            },
        };
        Assert.That(Check(score), Is.Empty);
        AssertSame(Play(score, Plan(100, HouseGestures.Bowing)), Play(score, Plan(100, HouseGestures.None)));
    }

    [Test]
    public void A_Slurred_Note_Never_Overtakes_Its_Delayed_Predecessor()
    {
        // Two separate bows then a contiguous legato: the slur carries the bow's delay, so the
        // desk's attacks stay in order even though the slur bypasses the reversal check.
        Score score = Strings(At(62, 0, 1), At(64, 1, 1), At(65, 2, 1, Articulation.Legato));
        Realization made = Play(score, Plan(100, HouseGestures.Bowing));
        Assert.That(Written(made, 0).StartSample, Is.EqualTo(0));
        Assert.That(Written(made, 1).StartSample, Is.EqualTo(1200));
        Assert.That(Written(made, 2).StartSample, Is.GreaterThan(Written(made, 1).StartSample));
    }

    [Test]
    public void A_Delayed_Bow_Never_Overlaps_The_Next_Separate_Bow()
    {
        // The middle note is long (four ticks); its delay must not let the next separate bow
        // sound while it still rings on the same desk.
        Score score = Strings(At(62, 0, 1), At(64, 1, 4), At(65, 5, 1));
        Realization made = Play(score, Plan(100, HouseGestures.Bowing));
        Assert.That(Written(made, 2).StartSample, Is.GreaterThanOrEqualTo(Written(made, 1).EndSample));
    }

    [Test]
    public void The_Bow_Spacing_Scales_Before_It_Rounds()
    {
        // At 8 Hz the unscaled 120 ms interval truncates to 0 samples; scaling first keeps 9.
        Score score = Strings(At(62, 0, 1), At(64, 1, 1));
        Realization made = Play(score, new PerformancePlan(1, 0, 1000, 8) { Gestures = HouseGestures.Bowing });
        Assert.That(Written(made, 1).StartSample, Is.GreaterThanOrEqualTo(9));
    }

    [Test]
    public void A_Bow_Notice_Shows_The_Gap_Below_The_Limit()
    {
        // 240001 bpm, one tick per beat: ticks 1 and 481 are ~119.9995 ms apart, just under 120.
        // The notice must not display the gap as the limit itself.
        Score score = Strings(At(62, 1, 1), At(64, 481, 1));
        score.TempoBpm = 240001;
        score.Divisions = 1;
        Assert.That(Check(score).Single(), Does.Contain("changes bow in 119.9 ms"));
    }

    [Test]
    public void A_Staccato_Frees_Its_Desk_At_The_Half_Length()
    {
        // A staccato note sounds half its length, so the next note joins its desk and asks a bow
        // change; the same notes written sustain overlap and are two desks instead.
        Score stacc = Strings(At(62, 0, 4, Articulation.Staccato), At(64, 2, 1));
        Assert.That(Check(stacc).Count, Is.EqualTo(1));
        Score sustain = Strings(At(62, 0, 4), At(64, 2, 1));
        Assert.That(Check(sustain), Is.Empty);
    }

    [Test]
    public void A_Divisi_Chord_Plays_As_Written()
    {
        Score score = Strings(At(62, 0, 4), At(69, 0, 4));
        AssertSame(Play(score, Plan(100, HouseGestures.Bowing)), Play(score, Plan(100, HouseGestures.None)));
    }

    [Test]
    public void A_Clock_Overflow_Reports_The_Bow_Check_Skipped()
    {
        Score score = Strings(At(62, 0, 1), At(64, 1, 1));
        score.TempoBpm = int.MaxValue;
        score.Divisions = int.MaxValue;
        Assert.That(Check(score).Single(),
            Is.EqualTo("music.bow: the written time does not fit in 64-bit microseconds; bow changes are not checked"));
    }

    [Test]
    public void A_Bar_Line_Join_Re_Enforces_The_Bow_Interval_Across_It()
    {
        // 300 bpm, four ticks per quarter, 10 kHz: one tick is 500 samples, a bar (16 ticks) is
        // 8000. One desk plays a separate-bow note every tick. At level 0 the bow needs 1200 samples
        // a change, so the run drifts late and the notes written at ticks 7-15 have not sounded by
        // the bar. Reading them at level 3 (a 778-sample bow) wants several of them before the bar;
        // the join clamps each to the bar line, and the bow interval must be re-enforced across it.
        var notes = new ScoreNote[21];
        for (int i = 0; i < notes.Length; i++)
            notes[i] = new ScoreNote { Voice = 0, Pitch = 62, Start = i, Duration = 1, Velocity = 80 };
        Score score = Strings(notes);
        score.LengthTicks = 32;
        var rotation = new Rotation();
        rotation.Add(score);
        var conductor = new Conductor(rotation, new PerformancePlan(1, 0, 100, 10000) { Gestures = HouseGestures.Bowing });
        conductor.Mix(new float[100], 1, 1f);
        conductor.SetIntensity(3);
        conductor.Mix(new float[7901], 1, 1f);
        Assert.That(conductor.Plan.IntensityLevel, Is.EqualTo(3));
        // The new reading's bow interval: 120 ms at expression 100, response 649.
        long need = (long)((System.Numerics.BigInteger)HouseStyle.BowChangeMs * 10000
            * (100 * HouseStyle.IntensityResponse(3) / 100) / 1000 / 1000);
        var desk = new List<ScheduledNote>();
        foreach (ScheduledNote note in conductor.Scheduled())
            if (note.Timbre == Timbre.Strings) desk.Add(note);
        desk.Sort(delegate (ScheduledNote a, ScheduledNote b) { return a.Index.CompareTo(b.Index); });
        // Notes 0-6 finished sounding before the bar and have played; the join keeps the pending
        // notes written before the bar (7-15) and the new reading's notes from the bar on (16-20).
        Assert.That(desk.Count, Is.EqualTo(14));
        Assert.That(desk[0].Index, Is.EqualTo(7));
        for (int k = 1; k < desk.Count; k++)
        {
            Assert.That(desk[k].StartSample, Is.GreaterThanOrEqualTo(desk[k - 1].StartSample + need),
                "bow change into note " + desk[k].Index);
            Assert.That(desk[k].StartSample, Is.GreaterThanOrEqualTo(desk[k - 1].EndSample),
                "desk overlap into note " + desk[k].Index);
        }
    }

    [Test]
    public void A_Join_The_Bow_Manages_Leaves_The_Slur_As_Written()
    {
        // A contiguous legato slur is one bow: no reversal, no delay. Re-reading it at a bar line
        // must leave every attack exactly as written, so the re-spacing is a no-op on it.
        var notes = new ScoreNote[6];
        for (int i = 0; i < notes.Length; i++)
            notes[i] = new ScoreNote { Voice = 0, Pitch = 62 + i, Start = i * 4, Duration = 4, Velocity = 80, Articulation = Articulation.Legato };
        Score score = Strings(notes);
        score.LengthTicks = 32;
        var rotation = new Rotation();
        rotation.Add(score);
        var conductor = new Conductor(rotation, new PerformancePlan(1, 0, 100, 10000) { Gestures = HouseGestures.Bowing });
        conductor.Mix(new float[100], 1, 1f);
        conductor.SetIntensity(3);
        conductor.Mix(new float[7901], 1, 1f);
        foreach (ScheduledNote note in conductor.Scheduled())
        {
            if (note.Timbre != Timbre.Strings) continue;
            Assert.That(note.StartSample, Is.EqualTo(note.Tick * 500), "attack of note " + note.Index);
        }
    }

    [Test]
    public void The_First_Bow_After_The_Bar_Waits_For_The_Desks_Last_Sounded_Attack()
    {
        // Ticks 10-12 finish sounding before the bar and the join drops them, but the first bow
        // from the bar on must still keep the interval from the desk's last sounded attack.
        Score score = Strings(At(62, 10, 1), At(62, 11, 1), At(62, 12, 1), At(62, 16, 1));
        score.LengthTicks = 32;
        var rotation = new Rotation();
        rotation.Add(score);
        var conductor = new Conductor(rotation, new PerformancePlan(1, 0, 100, 10000) { Gestures = HouseGestures.Bowing });
        conductor.Mix(new float[100], 1, 1f);
        conductor.SetIntensity(3);
        conductor.Mix(new float[7901], 1, 1f);
        ScheduledNote next = default;
        foreach (ScheduledNote note in conductor.Scheduled())
            if (note.Timbre == Timbre.Strings && note.Index == 3) next = note;
        // Tick 12 sounded at 7400; the level-3 bow (778 samples) puts the next attack at 8178+.
        Assert.That(next.StartSample, Is.GreaterThanOrEqualTo(8178));
    }

    [Test]
    public void A_Clamped_Slur_Keeps_Its_Order_And_Spacing()
    {
        // Tick 7 is a separate bow; tick 8 is a lower-pitched legato slurred into it. Both clamp to
        // the bar line. The slur must keep the fresh reading's spacing and stay after its predecessor.
        var notes = new ScoreNote[21];
        for (int i = 0; i < notes.Length; i++)
            notes[i] = new ScoreNote { Voice = 0, Pitch = 62, Start = i, Duration = 1, Velocity = 80 };
        notes[8].Pitch = 60;
        notes[8].Articulation = Articulation.Legato;
        Score score = Strings(notes);
        score.LengthTicks = 32;
        var rotation = new Rotation();
        rotation.Add(score);
        var conductor = new Conductor(rotation, new PerformancePlan(1, 0, 100, 10000) { Gestures = HouseGestures.Bowing });
        conductor.Mix(new float[100], 1, 1f);
        conductor.SetIntensity(3);
        conductor.Mix(new float[7901], 1, 1f);
        ScheduledNote prev = default, slur = default;
        foreach (ScheduledNote note in conductor.Scheduled())
        {
            if (note.Index == 7) prev = note;
            if (note.Index == 8) slur = note;
        }
        Assert.That(slur.StartSample, Is.GreaterThan(prev.StartSample), "the slur keeps its order and spacing");
    }

    [Test]
    public void A_Clean_Join_Does_Not_Re_Space_An_Agogic_Tail()
    {
        // An accented note from the bar on has an agogic tail; the bow read it before the tail, so
        // a clean join (nothing clamped) must leave its successor where the standalone reading does.
        Score score = Strings(At(62, 20, 4, Articulation.Accent), At(62, 24, 1));
        score.LengthTicks = 32;
        var rotation = new Rotation();
        rotation.Add(score);
        var conductor = new Conductor(rotation, new PerformancePlan(1, 0, 100, 10000) { Gestures = HouseGestures.Bowing | HouseGestures.Agogic });
        conductor.Mix(new float[100], 1, 1f);
        conductor.SetIntensity(3);
        conductor.Mix(new float[7901], 1, 1f);
        Realization standalone = Play(score, Plan(100, HouseGestures.Bowing | HouseGestures.Agogic, level: 3, rate: 10000));
        long wanted = Written(standalone, 1).StartSample;
        ScheduledNote joined = default;
        foreach (ScheduledNote note in conductor.Scheduled())
            if (note.Index == 1) joined = note;
        Assert.That(joined.StartSample, Is.EqualTo(wanted));
    }

    [Test]
    public void An_Unrepresentable_Bow_Is_A_Failure_Not_A_Silent_Pile()
    {
        // Two separate bows of one desk near the end of 64-bit time: the 1200-sample interval cannot
        // fit after the first attack. Rejoin must report it, not saturate both bows onto the last sample.
        var notes = new[]
        {
            new ScoreNote { Voice = 0, Pitch = 62, Start = 0, Duration = 1, Velocity = 80 },
            new ScoreNote { Voice = 0, Pitch = 64, Start = 1, Duration = 1, Velocity = 80 },
        };
        var plan = new BowPlan { Desk = new[] { 0, 0 }, Desks = 1 };
        long barAt = long.MaxValue - 1000;
        var kept = new List<ScheduledNote>
        {
            new ScheduledNote { Index = 0, Voice = 0, Pitch = 62, Timbre = Timbre.Strings, StartSample = barAt, EndSample = barAt + 500, DecayEndSample = barAt + 500, UndampedEndSample = barAt + 500 },
            new ScheduledNote { Index = 1, Voice = 0, Pitch = 64, Timbre = Timbre.Strings, StartSample = barAt + 500, EndSample = barAt + 1000, DecayEndSample = barAt + 1000, UndampedEndSample = barAt + 1000 },
        };
        var made = new Realization
        {
            Notes = new[]
            {
                new RealizedNote { Index = 0, StartSample = barAt, EndSample = barAt + 500, BowEndSample = barAt + 500 },
                new RealizedNote { Index = 1, StartSample = barAt + 500, EndSample = barAt + 1000, BowEndSample = barAt + 1000 },
            },
        };
        // 120 ms at 10 kHz and amount 1000 is a 1200-sample bow interval.
        bool fits = BowPerformer.Rejoin(kept, Array.Empty<ScheduledNote>(), made, 0, notes, plan, 10000, 1000, barAt);
        Assert.That(fits, Is.False);
    }

    [Test]
    public void A_Pushed_Bow_Carries_Its_Undamped_End()
    {
        // The join clamps and re-spaces these bows late; a strings note's undamped end is its
        // sounding end, so it must move with the attack, not stay behind for a later join to misread.
        var notes = new ScoreNote[21];
        for (int i = 0; i < notes.Length; i++)
            notes[i] = new ScoreNote { Voice = 0, Pitch = 62, Start = i, Duration = 1, Velocity = 80 };
        Score score = Strings(notes);
        score.LengthTicks = 32;
        var rotation = new Rotation();
        rotation.Add(score);
        var conductor = new Conductor(rotation, new PerformancePlan(1, 0, 100, 10000) { Gestures = HouseGestures.Bowing });
        conductor.Mix(new float[100], 1, 1f);
        conductor.SetIntensity(3);
        conductor.Mix(new float[7901], 1, 1f);
        foreach (ScheduledNote note in conductor.Scheduled())
        {
            if (note.Timbre != Timbre.Strings) continue;
            Assert.That(note.UndampedEndSample, Is.EqualTo(note.EndSample), "undamped end of note " + note.Index);
        }
    }

    [Test]
    public void A_Zero_Response_Join_Still_Keeps_The_Bows_In_Order()
    {
        // At a high enough intensity the response rounds to zero, but the join still clamps the old
        // reading's late bows onto the bar line; they must keep their written order and not overlap.
        var notes = new ScoreNote[21];
        for (int i = 0; i < notes.Length; i++)
            notes[i] = new ScoreNote { Voice = 0, Pitch = 62, Start = i, Duration = 1, Velocity = 80 };
        notes[8].Pitch = 60;
        Score score = Strings(notes);
        score.LengthTicks = 32;
        var rotation = new Rotation();
        rotation.Add(score);
        var conductor = new Conductor(rotation, new PerformancePlan(1, 0, 100, 10000) { Gestures = HouseGestures.Bowing });
        conductor.Mix(new float[100], 1, 1f);
        conductor.SetIntensity(6000);
        conductor.Mix(new float[7901], 1, 1f);
        Assert.That(HouseStyle.IntensityResponse(6000), Is.EqualTo(0));
        var desk = new List<ScheduledNote>();
        foreach (ScheduledNote note in conductor.Scheduled())
            if (note.Timbre == Timbre.Strings) desk.Add(note);
        desk.Sort(delegate (ScheduledNote a, ScheduledNote b) { return a.Index.CompareTo(b.Index); });
        for (int k = 1; k < desk.Count; k++)
        {
            Assert.That(desk[k].StartSample, Is.GreaterThanOrEqualTo(desk[k - 1].StartSample), "order into note " + desk[k].Index);
            Assert.That(desk[k].StartSample, Is.GreaterThanOrEqualTo(desk[k - 1].EndSample), "overlap into note " + desk[k].Index);
        }
    }

    [Test]
    public void A_Joined_Silent_Note_Does_Not_Extend_The_Piece()
    {
        // The breath silences desk-0 notes past the tick-20 entrance; the conductor must end with the
        // audible music (tick 21), not run on to a silenced note's late attack.
        var notes = new ScoreNote[21];
        for (int i = 0; i <= 18; i++)
            notes[i] = new ScoreNote { Voice = 0, Pitch = 62, Start = i, Duration = 1, Velocity = 80 };
        notes[19] = new ScoreNote { Voice = 0, Pitch = 62, Start = 19, Duration = 2, Velocity = 80 };
        notes[20] = new ScoreNote { Voice = 0, Pitch = 69, Start = 20, Duration = 1, Velocity = 80 };
        var score = new Score
        {
            Id = "join-silence-length",
            Divisions = 4,
            BeatsPerBar = 4,
            TempoBpm = 300,
            LengthTicks = 21,
            Voices = new[] { new Voice { Id = "strings", Timbre = Timbre.Strings } },
            Phrases = new[] { new PhraseMark { Start = 0, End = 20 }, new PhraseMark { Start = 20, End = 21 } },
            Notes = notes,
        };
        var rotation = new Rotation();
        rotation.Add(score);
        var conductor = new Conductor(rotation, new PerformancePlan(1, 0, 100, 10000) { Gestures = HouseGestures.Bowing | HouseGestures.Breath });
        conductor.HoldAtPieceEnd = true;
        conductor.Mix(new float[100], 1, 1f);
        conductor.SetIntensity(3);
        conductor.Mix(new float[20000], 1, 1f);
        Assert.That(conductor.Position, Is.EqualTo(10500));
    }

    [Test]
    public void A_Held_Predecessor_Keeps_The_Slur_At_Its_Stroke_Spacing()
    {
        // Reading 3 -> 0 holds the tick-10 bow at its level-3 attack (7780). The legato tick 11 is
        // slurred into it, so it belongs one 500-sample stroke gap later (8280), not at the late
        // position the fresh level-0 run would give it.
        var notes = new ScoreNote[12];
        for (int i = 0; i < notes.Length; i++)
            notes[i] = new ScoreNote { Voice = 0, Pitch = 62, Start = i, Duration = 1, Velocity = 80 };
        notes[11].Articulation = Articulation.Legato;
        Score score = Strings(notes);
        score.LengthTicks = 32;
        var rotation = new Rotation();
        rotation.Add(score);
        var conductor = new Conductor(rotation, new PerformancePlan(1, 3, 100, 10000) { Gestures = HouseGestures.Bowing });
        conductor.Mix(new float[100], 1, 1f);
        conductor.SetIntensity(0);
        conductor.Mix(new float[7901], 1, 1f);
        ScheduledNote slur = default;
        foreach (ScheduledNote note in conductor.Scheduled())
            if (note.Index == 11) slur = note;
        Assert.That(slur.StartSample, Is.EqualTo(8280));
    }
}

public class JoinInteractionTests
{
    // 300 bpm, four ticks per quarter, 10 kHz: one tick is 500 samples, a 16-tick bar is 8000.
    private static PerformancePlan Plan(int expression, HouseGestures gestures, int level = 0, int rate = 10000)
        => new PerformancePlan(1, level, expression, rate) { Gestures = gestures };

    private static ScheduledNote Find(Conductor conductor, int index)
    {
        foreach (ScheduledNote note in conductor.Scheduled())
            if (note.Index == index) return note;
        Assert.Fail("missing note " + index);
        return default;
    }

    [Test]
    public void The_Bow_Seed_Survives_Successive_Joins()
    {
        // One beat a bar (a bar is 4 ticks, 2000 samples). At expression 300 and level 0 the bow
        // needs 3600 samples and the lead 600 a rank: the tick-1 string (bell one rank above) speaks
        // at 1100, the tick-8 string at 4700. A 0->3 join at tick 4 drops the finished tick-1 note;
        // a 3->1 join at tick 8 must still measure the tick-8 bow from that last sounded attack
        // (1100), not from a tick-1 attack the new level never played. Level 1 needs 3049: 4149.
        var score = new Score
        {
            Id = "seed-survives",
            Divisions = 4,
            BeatsPerBar = 1,
            TempoBpm = 300,
            LengthTicks = 12,
            Voices = new[]
            {
                new Voice { Id = "strings", Timbre = Timbre.Strings },
                new Voice { Id = "bell", Timbre = Timbre.Bell, Priority = 1 },
            },
            Notes = new[]
            {
                new ScoreNote { Voice = 0, Pitch = 62, Start = 1, Duration = 1, Velocity = 80 },
                new ScoreNote { Voice = 0, Pitch = 62, Start = 8, Duration = 1, Velocity = 80 },
                new ScoreNote { Voice = 1, Pitch = 84, Start = 1, Duration = 1, Velocity = 80 },
            },
        };
        var rotation = new Rotation();
        rotation.Add(score);
        var conductor = new Conductor(rotation, Plan(300, HouseGestures.Bowing | HouseGestures.Lead));
        conductor.Mix(new float[100], 1, 1f);
        conductor.SetIntensity(3);
        conductor.Mix(new float[1900], 1, 1f);   // reach the tick-4 bar (2000)
        conductor.Mix(new float[2000], 1, 1f);   // reach the tick-8 bar (4000)
        conductor.SetIntensity(1);
        Assert.That(Find(conductor, 1).StartSample, Is.GreaterThanOrEqualTo(4149));
    }

    [Test]
    public void A_Held_Note_Does_Not_Overwrite_The_Desks_Later_Sounded_Seed()
    {
        // div 5, eight beats a bar: a tick is 400 samples, a 40-tick bar is 16000. The tick-2 accent
        // (dur 36) is held over the bar; the tick-38 string finished before it and is dropped, but it
        // is the desk's last sounded attack (15400 at level 0). A 0->1 join must measure the tick-40
        // bow from that seed, not from the older held accent. Level 1 needs 1016: 15400 + 1016 = 16416.
        var score = new Score
        {
            Id = "seed-not-clobbered",
            Divisions = 5,
            BeatsPerBar = 8,
            TempoBpm = 300,
            LengthTicks = 48,
            Voices = new[]
            {
                new Voice { Id = "strings", Timbre = Timbre.Strings },
                new Voice { Id = "bell", Timbre = Timbre.Bell, Priority = 1 },
            },
            Notes = new[]
            {
                new ScoreNote { Voice = 0, Pitch = 62, Start = 2, Duration = 36, Velocity = 80, Articulation = Articulation.Accent },
                new ScoreNote { Voice = 0, Pitch = 62, Start = 38, Duration = 1, Velocity = 80 },
                new ScoreNote { Voice = 0, Pitch = 62, Start = 40, Duration = 1, Velocity = 80 },
                new ScoreNote { Voice = 1, Pitch = 84, Start = 38, Duration = 1, Velocity = 80 },
            },
        };
        var rotation = new Rotation();
        rotation.Add(score);
        var conductor = new Conductor(rotation, Plan(100, HouseGestures.Bowing | HouseGestures.Lead | HouseGestures.Agogic));
        conductor.Mix(new float[100], 1, 1f);
        conductor.SetIntensity(1);
        conductor.Mix(new float[15901], 1, 1f);   // reach past the tick-40 bar (16000)
        Assert.That(Find(conductor, 2).StartSample, Is.GreaterThanOrEqualTo(16416));
    }

    [Test]
    public void A_Held_Note_Anchors_The_Bow_At_Its_Bow_End_Not_Its_Agogic_Release()
    {
        // The tick-12 accent (dur 4) is held over the tick-16 bar; its agogic tail runs past the bar.
        // The bow reverses at the pre-agogic end (8000), so the tick-16 bow stays where the standalone
        // level-3 reading puts it, not pushed out by the finger's tail.
        var score = new Score
        {
            Id = "held-bow-end",
            Divisions = 4,
            BeatsPerBar = 4,
            TempoBpm = 300,
            LengthTicks = 32,
            Voices = new[] { new Voice { Id = "strings", Timbre = Timbre.Strings } },
            Notes = new[]
            {
                new ScoreNote { Voice = 0, Pitch = 62, Start = 12, Duration = 4, Velocity = 80, Articulation = Articulation.Accent },
                new ScoreNote { Voice = 0, Pitch = 62, Start = 16, Duration = 1, Velocity = 80 },
            },
        };
        var rotation = new Rotation();
        rotation.Add(score);
        var conductor = new Conductor(rotation, Plan(100, HouseGestures.Bowing | HouseGestures.Agogic));
        conductor.Mix(new float[100], 1, 1f);
        conductor.SetIntensity(3);
        conductor.Mix(new float[7901], 1, 1f);
        var issues = new List<string>();
        Realization standalone = Performer.Realize(score, Plan(100, HouseGestures.Bowing | HouseGestures.Agogic, level: 3), issues);
        Assert.That(issues, Is.Empty);
        long wanted = standalone.Notes.Single(n => n.Index == 1).StartSample;
        Assert.That(Find(conductor, 1).StartSample, Is.EqualTo(wanted));
    }

    [Test]
    public void A_Return_To_An_Outer_Phrase_Is_No_New_Breath_Entrance_After_A_Join()
    {
        // One-tick separate bows on ticks 0-17. The outer phrase [0,32) starts at tick 0, an inner
        // [7,16) at tick 7; tick 16 returns to the outer, which the voice already breathed, so it is
        // no new entrance. A 0->3 join at tick 16 must not invent a lift there and cut the run.
        var notes = new ScoreNote[18];
        for (int i = 0; i < notes.Length; i++)
            notes[i] = new ScoreNote { Voice = 0, Pitch = 62, Start = i, Duration = 1, Velocity = 80 };
        var score = new Score
        {
            Id = "outer-return",
            Divisions = 4,
            BeatsPerBar = 4,
            TempoBpm = 300,
            LengthTicks = 32,
            Voices = new[] { new Voice { Id = "strings", Timbre = Timbre.Strings } },
            Phrases = new[] { new PhraseMark { Start = 0, End = 32 }, new PhraseMark { Start = 7, End = 16 } },
            Notes = notes,
        };
        var rotation = new Rotation();
        rotation.Add(score);
        var conductor = new Conductor(rotation, Plan(100, HouseGestures.Bowing | HouseGestures.Breath));
        conductor.Mix(new float[100], 1, 1f);
        conductor.SetIntensity(3);
        conductor.Mix(new float[7901], 1, 1f);
        ScheduledNote last = Find(conductor, 15);
        Assert.That(last.EndSample, Is.EqualTo(last.StartSample + 500), "the run keeps its full length; no false lift cuts it");
    }

    [Test]
    public void A_Held_Note_Does_Not_Sound_Into_The_Joined_Breath_Entrance()
    {
        // The tick-12 string (dur 8) is held over the tick-16 bar; a second desk enters at tick 16
        // with the new phrase, the bell ten ranks above it. The join splices the held note's release
        // from full level, which runs past the entrance. The breath must still open silence before
        // the entrance: the held note cannot sound into it.
        var score = new Score
        {
            Id = "held-into-entrance",
            Divisions = 4,
            BeatsPerBar = 4,
            TempoBpm = 300,
            LengthTicks = 32,
            Voices = new[]
            {
                new Voice { Id = "strings", Timbre = Timbre.Strings },
                new Voice { Id = "bell", Timbre = Timbre.Bell, Priority = 10 },
            },
            Phrases = new[] { new PhraseMark { Start = 16, End = 32 } },
            Notes = new[]
            {
                new ScoreNote { Voice = 0, Pitch = 62, Start = 12, Duration = 8, Velocity = 80 },
                new ScoreNote { Voice = 0, Pitch = 69, Start = 16, Duration = 4, Velocity = 80 },
                new ScoreNote { Voice = 1, Pitch = 84, Start = 16, Duration = 1, Velocity = 80 },
            },
        };
        var rotation = new Rotation();
        rotation.Add(score);
        var conductor = new Conductor(rotation, Plan(100, HouseGestures.Bowing | HouseGestures.Breath | HouseGestures.Lead));
        conductor.Mix(new float[100], 1, 1f);
        conductor.SetIntensity(100);
        conductor.Mix(new float[7901], 1, 1f);
        ScheduledNote held = Find(conductor, 0);
        ScheduledNote entrance = Find(conductor, 1);
        Assert.That(held.EndSample, Is.LessThanOrEqualTo(entrance.StartSample), "the held note sounds into the entrance");
    }

    [Test]
    public void A_Clamped_Bow_At_The_End_Of_Time_Is_A_Failure_Not_A_Truncated_Stroke()
    {
        // A pending bow the new reading wants before the bar is clamped to the bar line; near the end
        // of 64-bit time its sounding end saturates, shortening the stroke. Rejoin must report the
        // overflow even though the bow needs no further push, not leave a silently truncated bow.
        var notes = new[] { new ScoreNote { Voice = 0, Pitch = 62, Start = 3, Duration = 4, Velocity = 80 } };
        var plan = new BowPlan { Desk = new[] { 0 }, Desks = 1 };
        long barAt = long.MaxValue - 1000;
        var before = new[]
        {
            new ScheduledNote { Index = 0, Voice = 0, Pitch = 62, Timbre = Timbre.Strings, Tick = 3, StartSample = barAt + 100, EndSample = long.MaxValue - 50, DecayEndSample = long.MaxValue - 50, UndampedEndSample = long.MaxValue - 50 },
        };
        var made = new Realization
        {
            Notes = new[]
            {
                new RealizedNote { Index = 0, Voice = 0, Pitch = 62, Timbre = Timbre.Strings, StartSample = barAt - 500, EndSample = long.MaxValue - 200, BowEndSample = long.MaxValue - 200 },
            },
            BarSamples = new long[] { 0, barAt },
            LengthSamples = long.MaxValue - 200,
        };
        List<ScheduledNote> kept = Conductor.Join(before, made, 0, barAt, 16, 10000, false);
        Assert.That(kept.Single().EndSample, Is.EqualTo(long.MaxValue), "the clamp saturated the sounding end");
        bool fits = BowPerformer.Rejoin(kept, before, made, 0, notes, plan, 10000, 1000, barAt);
        Assert.That(fits, Is.False);
    }

    [Test]
    public void A_Pushed_Bow_Carries_Its_Bow_End()
    {
        // Rejoin pushes the tick-16 bow from 8000 to 8200 (the seed at 7000 needs a 1200-sample
        // interval). Its bow end must move with the attack, so a later join measures from the real
        // pushed end, not the fresh reading's stale one.
        var notes = new[]
        {
            new ScoreNote { Voice = 0, Pitch = 62, Start = 12, Duration = 1, Velocity = 80 },
            new ScoreNote { Voice = 0, Pitch = 62, Start = 16, Duration = 1, Velocity = 80 },
        };
        var plan = new BowPlan { Desk = new[] { 0, 0 }, Desks = 1 };
        long barAt = 8000;
        var before = new[]
        {
            new ScheduledNote { Index = 0, Voice = 0, Pitch = 62, Timbre = Timbre.Strings, Tick = 12, StartSample = 7000, EndSample = 7500, DecayEndSample = 7500, UndampedEndSample = 7500, BowEndSample = 7500 },
        };
        var kept = new List<ScheduledNote>
        {
            new ScheduledNote { Index = 1, Voice = 0, Pitch = 62, Timbre = Timbre.Strings, Tick = 16, StartSample = 8000, EndSample = 8500, DecayEndSample = 8500, UndampedEndSample = 8500, BowEndSample = 8500 },
        };
        var made = new Realization
        {
            Notes = new[] { new RealizedNote { Index = 1, StartSample = 8000, EndSample = 8500, BowEndSample = 8500 } },
            BarSamples = new long[] { 0, barAt },
            LengthSamples = 8500,
        };
        Assert.That(BowPerformer.Rejoin(kept, before, made, 0, notes, plan, 10000, 1000, barAt), Is.True);
        Assert.That(kept[0].StartSample, Is.EqualTo(8200));
        Assert.That(kept[0].BowEndSample, Is.EqualTo(8700), "the bow end moves with the pushed attack");
    }

    [Test]
    public void A_Tied_Slur_Anchors_The_Bow_At_The_Later_Bow_End()
    {
        // Two notes of one desk sound at the same attack (1500); the slur runs to 4500, the other to
        // 2000. The desk's bow reverses at the later end, so the next separate bow must wait for 4500,
        // not the shorter note the strict attack comparison happened to keep.
        var notes = new[]
        {
            new ScoreNote { Voice = 0, Pitch = 62, Start = 1, Duration = 1, Velocity = 80 },
            new ScoreNote { Voice = 0, Pitch = 60, Start = 2, Duration = 5, Velocity = 80, Articulation = Articulation.Legato },
            new ScoreNote { Voice = 0, Pitch = 62, Start = 16, Duration = 1, Velocity = 80 },
        };
        var plan = new BowPlan { Desk = new[] { 0, 0, 0 }, Desks = 1 };
        long barAt = 4000;
        var before = new[]
        {
            new ScheduledNote { Index = 0, Voice = 0, Pitch = 62, Timbre = Timbre.Strings, Tick = 1, StartSample = 1500, EndSample = 2000, DecayEndSample = 2000, UndampedEndSample = 2000, BowEndSample = 2000 },
            new ScheduledNote { Index = 1, Voice = 0, Pitch = 60, Timbre = Timbre.Strings, Tick = 2, StartSample = 1500, EndSample = 4500, DecayEndSample = 4500, UndampedEndSample = 4500, BowEndSample = 4500 },
        };
        var kept = new List<ScheduledNote>
        {
            new ScheduledNote { Index = 2, Voice = 0, Pitch = 62, Timbre = Timbre.Strings, Tick = 16, StartSample = 4000, EndSample = 4500, DecayEndSample = 4500, UndampedEndSample = 4500, BowEndSample = 4500 },
        };
        var made = new Realization
        {
            Notes = new[] { new RealizedNote { Index = 2, StartSample = 4000, EndSample = 4500, BowEndSample = 4500 } },
            BarSamples = new long[] { 0, barAt },
            LengthSamples = 4500,
        };
        Assert.That(BowPerformer.Rejoin(kept, before, made, 0, notes, plan, 10000, 1000, barAt), Is.True);
        Assert.That(kept[0].StartSample, Is.GreaterThanOrEqualTo(4500), "the next bow waits for the tied slur's later end");
    }

    [Test]
    public void A_Negative_Rubato_Shift_Does_Not_Reject_A_Clamp_That_Fits()
    {
        // A large negative rubato shift makes the fresh reading's shifted end negative, but the bow
        // clamps cleanly to the bar (94285-95285). The overflow check must not wrap on the negative
        // shifted end and reject a clamp that fits.
        var notes = new[] { new ScoreNote { Voice = 0, Pitch = 62, Start = 3, Duration = 1, Velocity = 80 } };
        var plan = new BowPlan { Desk = new[] { 0 }, Desks = 1 };
        long barAt = 94285;
        long shift = -67408;
        var before = new[]
        {
            new ScheduledNote { Index = 0, Voice = 0, Pitch = 62, Timbre = Timbre.Strings, Tick = 3, StartSample = barAt + 100, EndSample = barAt + 1100, DecayEndSample = barAt + 1100, UndampedEndSample = barAt + 1100 },
        };
        var made = new Realization
        {
            Notes = new[] { new RealizedNote { Index = 0, Voice = 0, Pitch = 62, Timbre = Timbre.Strings, StartSample = 1000, EndSample = 2000, BowEndSample = 2000 } },
            BarSamples = new long[] { 0, barAt - shift },
            LengthSamples = 2000,
        };
        List<ScheduledNote> kept = Conductor.Join(before, made, shift, barAt, 16, 10000, false);
        Assert.That(kept.Single().StartSample, Is.EqualTo(barAt));
        Assert.That(kept.Single().EndSample, Is.EqualTo(95285));
        Assert.That(BowPerformer.Rejoin(kept, before, made, shift, notes, plan, 10000, 1000, barAt), Is.True);
    }

    [Test]
    public void A_Pending_Entrance_Clamped_To_The_Bar_Still_Breathes()
    {
        // 60 bpm, div 1, 1 kHz: a tick is 1000 samples, the bar 4000. At level 1 the top voice
        // (priority 41) leads, so the under voice's tick-3 entrance is delayed to 4353, past the bar;
        // its legato tail (end 4132) is held over the bar. A 1->0 join clamps the still-pending
        // entrance to the bar. It has not breathed yet, so the lift must still open: the entrance
        // waits out the held release (spliced to 4100) plus the 180-sample lift, landing at 4280.
        var score = new Score
        {
            Id = "pending-entrance",
            Divisions = 1,
            BeatsPerBar = 4,
            TempoBpm = 60,
            LengthTicks = 8,
            Voices = new[]
            {
                new Voice { Id = "top", Timbre = Timbre.Strings, Priority = 41, EnterAtLevel = 1 },
                new Voice { Id = "under", Timbre = Timbre.Strings, Priority = 0 },
            },
            Phrases = new[] { new PhraseMark { Start = 0, End = 3 }, new PhraseMark { Start = 3, End = 8 } },
            Notes = new[]
            {
                new ScoreNote { Voice = 1, Pitch = 60, Start = 0, Duration = 4, Velocity = 80, Articulation = Articulation.Legato },
                new ScoreNote { Voice = 1, Pitch = 62, Start = 3, Duration = 4, Velocity = 80 },
                new ScoreNote { Voice = 0, Pitch = 72, Start = 3, Duration = 4, Velocity = 80 },
            },
        };
        var rotation = new Rotation();
        rotation.Add(score);
        var conductor = new Conductor(rotation, new PerformancePlan(1, 1, 200, 1000) { Gestures = HouseGestures.Lead | HouseGestures.Breath | HouseGestures.Agogic });
        conductor.Mix(new float[100], 1, 1f);
        conductor.SetIntensity(0);
        conductor.Mix(new float[3901], 1, 1f);
        ScheduledNote held = Find(conductor, 0);
        ScheduledNote entrance = Find(conductor, 1);
        Assert.That(held.EndSample, Is.EqualTo(4100));
        Assert.That(entrance.StartSample, Is.EqualTo(4280), "the clamped entrance waits out the held release plus the lift");
    }

    [Test]
    public void A_Breath_Delay_Past_64_Bit_Time_Is_A_Failure()
    {
        // Near the end of time the entrance delay would push a later note's end past long.MaxValue.
        // It must report a timing failure, not saturate the end and silently truncate the note.
        long barAt = long.MaxValue - 9100;
        var phrases = new[] { new PhraseMark { Start = 0, End = 16 }, new PhraseMark { Start = 16, End = 32 } };
        var before = new[]
        {
            new ScheduledNote { Index = 0, Voice = 0, Pitch = 62, Timbre = Timbre.Strings, Tick = 0, StartSample = barAt - 500, EndSample = long.MaxValue - 9000, DecayEndSample = long.MaxValue - 9000, UndampedEndSample = long.MaxValue - 9000 },
        };
        var kept = new List<ScheduledNote>
        {
            before[0],
            new ScheduledNote { Index = 1, Voice = 0, Pitch = 62, Timbre = Timbre.Strings, Tick = 16, StartSample = barAt, EndSample = barAt + 2000, DecayEndSample = barAt + 2000, UndampedEndSample = barAt + 2000 },
            new ScheduledNote { Index = 2, Voice = 0, Pitch = 62, Timbre = Timbre.Strings, Tick = 20, StartSample = barAt + 7000, EndSample = long.MaxValue - 100, DecayEndSample = long.MaxValue - 100, UndampedEndSample = long.MaxValue - 100 },
        };
        var plan = new PerformancePlan(1, 0, 100, 10000) { Gestures = HouseGestures.Breath };
        var voices = new[] { new Voice { Id = "strings", Timbre = Timbre.Strings } };
        Assert.That(Performer.BreatheJoined(kept, phrases, voices, plan, 1000, barAt, before), Is.False);
    }

    [Test]
    public void A_Tied_Slur_Seed_Is_The_Predecessor_Not_The_Longest_Note()
    {
        // Two notes tie at attack 3000: tick 0 (dur 3, bow end 6000) and its tick-3 slur (dur 1, bow
        // end 4000). The tick-4 note slurs from the tick-3 note, so the seed must be that predecessor,
        // not the longer tick-0 note the bow-end tie-break would pick; otherwise the slur is read as a
        // separate bow and pushed out to 6000.
        var notes = new[]
        {
            new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 3, Velocity = 80 },
            new ScoreNote { Voice = 0, Pitch = 55, Start = 3, Duration = 1, Velocity = 80, Articulation = Articulation.Legato },
            new ScoreNote { Voice = 0, Pitch = 57, Start = 4, Duration = 2, Velocity = 80, Articulation = Articulation.Legato },
        };
        var plan = new BowPlan { Desk = new[] { 0, 0, 0 }, Desks = 1 };
        long barAt = 4000;
        var before = new[]
        {
            new ScheduledNote { Index = 0, Voice = 0, Pitch = 60, Timbre = Timbre.Strings, Tick = 0, StartSample = 3000, EndSample = 6000, DecayEndSample = 6000, UndampedEndSample = 6000, BowEndSample = 6000 },
            new ScheduledNote { Index = 1, Voice = 0, Pitch = 55, Timbre = Timbre.Strings, Tick = 3, StartSample = 3000, EndSample = 4000, DecayEndSample = 4000, UndampedEndSample = 4000, BowEndSample = 4000 },
        };
        var kept = new List<ScheduledNote>
        {
            new ScheduledNote { Index = 2, Voice = 0, Pitch = 57, Timbre = Timbre.Strings, Tick = 4, StartSample = 4000, EndSample = 6000, DecayEndSample = 6000, UndampedEndSample = 6000, BowEndSample = 6000 },
        };
        var made = new Realization
        {
            Notes = new[]
            {
                new RealizedNote { Index = 1, StartSample = 3000, EndSample = 4000, BowEndSample = 4000 },
                new RealizedNote { Index = 2, StartSample = 4000, EndSample = 6000, BowEndSample = 6000 },
            },
            BarSamples = new long[] { 0, barAt },
            LengthSamples = 6000,
        };
        Assert.That(BowPerformer.Rejoin(kept, before, made, 0, notes, plan, 1000, 1000, barAt), Is.True);
        Assert.That(kept[0].StartSample, Is.EqualTo(4000), "the tick-4 note slurs from its predecessor, not pushed as a separate bow");
    }

    [Test]
    public void A_Second_Join_Remembers_A_Sounded_Outer_Entrance()
    {
        // 60 bpm, div 1, 1 kHz: a tick is 1000 samples. Outer phrase [0,16), inner [2,8). The tick-0
        // outer entrance sounds and is dropped by the 0->1 join at tick 4. The 1->0 join at tick 8
        // returns to the outer phrase the voice already breathed: it must not invent a new entrance
        // and delay the tick-8 note past its written attack.
        var score = new Score
        {
            Id = "second-join-outer",
            Divisions = 1,
            BeatsPerBar = 4,
            TempoBpm = 60,
            LengthTicks = 16,
            Voices = new[] { new Voice { Id = "strings", Timbre = Timbre.Strings } },
            Phrases = new[] { new PhraseMark { Start = 0, End = 16 }, new PhraseMark { Start = 2, End = 8 } },
            Notes = new[]
            {
                new ScoreNote { Voice = 0, Pitch = 62, Start = 0, Duration = 1, Velocity = 80 },
                new ScoreNote { Voice = 0, Pitch = 62, Start = 2, Duration = 1, Velocity = 80 },
                new ScoreNote { Voice = 0, Pitch = 62, Start = 7, Duration = 1, Velocity = 80, Articulation = Articulation.Legato },
                new ScoreNote { Voice = 0, Pitch = 62, Start = 8, Duration = 2, Velocity = 80 },
            },
        };
        var rotation = new Rotation();
        rotation.Add(score);
        var conductor = new Conductor(rotation, new PerformancePlan(1, 0, 200, 1000) { Gestures = HouseGestures.Breath | HouseGestures.Agogic });
        conductor.Mix(new float[100], 1, 1f);
        conductor.SetIntensity(1);
        conductor.Mix(new float[3901], 1, 1f);   // 0->1 at the tick-4 bar
        conductor.SetIntensity(0);
        conductor.Mix(new float[4000], 1, 1f);   // 1->0 at the tick-8 bar
        Assert.That(Find(conductor, 3).StartSample, Is.EqualTo(8000), "the return to the outer phrase is no new entrance");
    }

    [Test]
    public void A_Breath_Cut_Caps_The_Notes_Bow_End()
    {
        // 60 bpm, div 1, 1 kHz: the tick-0 string sounds to 6000 (bow end 6000). The lead (bell 63
        // ranks above) delays the tick-3 entrance to 4260; its 90-sample lift cuts the tick-0 note to
        // 4170. The bow cannot reverse later than the cut, so its bow end must cap at 4170, not stay
        // 6000 and hold the next bow of the desk past the release.
        var score = new Score
        {
            Id = "breath-cut-bow-end",
            Divisions = 1,
            BeatsPerBar = 4,
            TempoBpm = 60,
            LengthTicks = 8,
            Voices = new[]
            {
                new Voice { Id = "strings", Timbre = Timbre.Strings },
                new Voice { Id = "bell", Timbre = Timbre.Bell, Priority = 63 },
            },
            Phrases = new[] { new PhraseMark { Start = 3, End = 8 } },
            Notes = new[]
            {
                new ScoreNote { Voice = 0, Pitch = 62, Start = 0, Duration = 6, Velocity = 80 },
                new ScoreNote { Voice = 0, Pitch = 62, Start = 3, Duration = 1, Velocity = 80 },
                new ScoreNote { Voice = 1, Pitch = 84, Start = 3, Duration = 1, Velocity = 80 },
            },
        };
        var issues = new List<string>();
        Realization made = Performer.Realize(score, new PerformancePlan(1, 0, 100, 1000) { Gestures = HouseGestures.Lead | HouseGestures.Bowing | HouseGestures.Breath }, issues);
        Assert.That(issues, Is.Empty);
        RealizedNote cut = made.Notes.Single(n => n.Index == 0);
        Assert.That(cut.EndSample, Is.EqualTo(4170));
        Assert.That(cut.BowEndSample, Is.LessThanOrEqualTo(cut.EndSample), "the bow end caps at the breath cut");
    }

    [Test]
    public void The_Breath_Delay_Does_Not_Move_A_Note_That_Already_Sounded()
    {
        // The entrance (tick 3) waits out a held release; a note of the same voice written later
        // (tick 5) already sounded before the bar and sits in the written-order suffix. The delay
        // moves the pending entrance, not the sounded note (which would replay its onset).
        long barAt = 8000;
        var phrases = new[] { new PhraseMark { Start = 3, End = 4 } };
        ScheduledNote heldBefore = new ScheduledNote { Index = 0, Voice = 0, Pitch = 62, Timbre = Timbre.Strings, Tick = 1, StartSample = 7000, EndSample = 8100, DecayEndSample = 8100, UndampedEndSample = 8100 };
        ScheduledNote entrance = new ScheduledNote { Index = 1, Voice = 0, Pitch = 62, Timbre = Timbre.Strings, Tick = 3, StartSample = 8000, EndSample = 9000, DecayEndSample = 9000, UndampedEndSample = 9000 };
        ScheduledNote soundedAfter = new ScheduledNote { Index = 2, Voice = 0, Pitch = 62, Timbre = Timbre.Strings, Tick = 5, StartSample = 7500, EndSample = 8500, DecayEndSample = 8500, UndampedEndSample = 8500 };
        var before = new[] { heldBefore, soundedAfter };
        var kept = new List<ScheduledNote> { heldBefore, entrance, soundedAfter };
        var plan = new PerformancePlan(1, 0, 100, 1000) { Gestures = HouseGestures.Breath };
        var voices = new[] { new Voice { Id = "strings", Timbre = Timbre.Strings } };
        Assert.That(Performer.BreatheJoined(kept, phrases, voices, plan, 1000, barAt, before), Is.True);
        Assert.That(kept[2].StartSample, Is.EqualTo(7500), "the sounded note keeps its attack");
        Assert.That(kept[1].StartSample, Is.GreaterThan(8000), "the pending entrance waits out the held release");
    }

    [Test]
    public void The_Bow_Seed_Takes_The_Latest_Attack_Not_The_Last_Written()
    {
        // The lead delays the tick-20 string to 3881, past its written tick-21 successor at 2100.
        // The bow interval measures from the latest attack (3881), not the last written note; the
        // tick-40 bow needs 240 samples, so it lands at 4121, not 4000.
        var notes = new[]
        {
            new ScoreNote { Voice = 0, Pitch = 62, Start = 20, Duration = 1, Velocity = 80 },
            new ScoreNote { Voice = 0, Pitch = 60, Start = 21, Duration = 1, Velocity = 80, Articulation = Articulation.Legato },
            new ScoreNote { Voice = 0, Pitch = 62, Start = 40, Duration = 1, Velocity = 80 },
        };
        var plan = new BowPlan { Desk = new[] { 0, 0, 0 }, Desks = 1 };
        long barAt = 4000;
        var before = new[]
        {
            new ScheduledNote { Index = 0, Voice = 0, Pitch = 62, Timbre = Timbre.Strings, Tick = 20, StartSample = 3881, EndSample = 3981, DecayEndSample = 3981, UndampedEndSample = 3981, BowEndSample = 3981 },
            new ScheduledNote { Index = 1, Voice = 0, Pitch = 60, Timbre = Timbre.Strings, Tick = 21, StartSample = 2100, EndSample = 2200, DecayEndSample = 2200, UndampedEndSample = 2200, BowEndSample = 2200 },
        };
        var kept = new List<ScheduledNote>
        {
            new ScheduledNote { Index = 2, Voice = 0, Pitch = 62, Timbre = Timbre.Strings, Tick = 40, StartSample = 4000, EndSample = 4100, DecayEndSample = 4100, UndampedEndSample = 4100, BowEndSample = 4100 },
        };
        var made = new Realization
        {
            Notes = new[] { new RealizedNote { Index = 2, StartSample = 4000, EndSample = 4100, BowEndSample = 4100 } },
            BarSamples = new long[] { 0, barAt },
            LengthSamples = 4100,
        };
        Assert.That(BowPerformer.Rejoin(kept, before, made, 0, notes, plan, 1000, 2000, barAt), Is.True);
        Assert.That(kept[0].StartSample, Is.EqualTo(4121), "the bow measures from the latest attack, not the last written");
    }

    [Test]
    public void A_Held_Note_Caps_Its_Bow_End_At_The_Joins_Spliced_Release()
    {
        // A held string's bow end is 5000, but the join splices its click-free release to 4100. The
        // bow cannot reverse later than the release, so its bow end caps at 4100, not 5000.
        var before = new[]
        {
            new ScheduledNote { Index = 0, Voice = 0, Pitch = 62, Timbre = Timbre.Strings, Tick = 0, StartSample = 0, EndSample = 5000, DecayEndSample = 5000, UndampedEndSample = 5000, BowEndSample = 5000 },
        };
        var made = new Realization
        {
            Notes = new[] { new RealizedNote { Index = 0, Voice = 0, Pitch = 62, Timbre = Timbre.Strings, StartSample = 0, EndSample = 3000, BowEndSample = 3000 } },
            BarSamples = new long[] { 0, 4000 },
            LengthSamples = 3000,
        };
        ScheduledNote held = Conductor.Join(before, made, 0, 4000, 4, 1000, false).Single();
        Assert.That(held.EndSample, Is.EqualTo(4100));
        Assert.That(held.BowEndSample, Is.LessThanOrEqualTo(4100), "the bow end caps at the spliced release");
    }

    [Test]
    public void A_Tied_Pending_Slur_Keeps_The_Longer_Bow_End_In_The_Walk()
    {
        // Two pending bows tie at attack 7000; the slur's stroke sounds to 10000, the tied note to
        // 8000. The next separate bow must wait for the longer end (10000), not the shorter one the
        // walk would otherwise keep.
        var notes = new[]
        {
            new ScoreNote { Voice = 0, Pitch = 62, Start = 4, Duration = 3, Velocity = 80 },
            new ScoreNote { Voice = 0, Pitch = 60, Start = 7, Duration = 1, Velocity = 80, Articulation = Articulation.Legato },
            new ScoreNote { Voice = 0, Pitch = 62, Start = 8, Duration = 1, Velocity = 80 },
        };
        var plan = new BowPlan { Desk = new[] { 0, 0, 0 }, Desks = 1 };
        long barAt = 4000;
        var kept = new List<ScheduledNote>
        {
            new ScheduledNote { Index = 0, Voice = 0, Pitch = 62, Timbre = Timbre.Strings, Tick = 4, StartSample = 7000, EndSample = 10000, DecayEndSample = 10000, UndampedEndSample = 10000, BowEndSample = 10000 },
            new ScheduledNote { Index = 1, Voice = 0, Pitch = 60, Timbre = Timbre.Strings, Tick = 7, StartSample = 7000, EndSample = 8000, DecayEndSample = 8000, UndampedEndSample = 8000, BowEndSample = 8000 },
            new ScheduledNote { Index = 2, Voice = 0, Pitch = 62, Timbre = Timbre.Strings, Tick = 8, StartSample = 8000, EndSample = 9000, DecayEndSample = 9000, UndampedEndSample = 9000, BowEndSample = 9000 },
        };
        var made = new Realization
        {
            Notes = new[]
            {
                new RealizedNote { Index = 0, StartSample = 7000, EndSample = 10000, BowEndSample = 10000 },
                new RealizedNote { Index = 1, StartSample = 7000, EndSample = 8000, BowEndSample = 8000 },
                new RealizedNote { Index = 2, StartSample = 8000, EndSample = 9000, BowEndSample = 9000 },
            },
            BarSamples = new long[] { 0, barAt },
            LengthSamples = 10000,
        };
        Assert.That(BowPerformer.Rejoin(kept, Array.Empty<ScheduledNote>(), made, 0, notes, plan, 1000, 2000, barAt), Is.True);
        Assert.That(kept[2].StartSample, Is.GreaterThanOrEqualTo(10000), "the next bow waits for the tied slur's longer end");
    }

    [Test]
    public void Breath_History_Survives_A_Voice_Leaving_And_Returning()
    {
        // 60 bpm, div 1, 1 kHz. A level-1 strings voice sounds the outer phrase's tick-0 entrance.
        // A 1->0 join at tick 4 excludes the voice; a 0->1 join at tick 8 brings it back. The return
        // to the outer phrase at tick 12 is no new entrance, so the tick-11 legato keeps its agogic
        // end (12033) instead of being cut by an invented lift.
        var score = new Score
        {
            Id = "breath-history-return",
            Divisions = 1,
            BeatsPerBar = 4,
            TempoBpm = 60,
            LengthTicks = 16,
            Voices = new[] { new Voice { Id = "strings", Timbre = Timbre.Strings, EnterAtLevel = 1 } },
            Phrases = new[] { new PhraseMark { Start = 0, End = 16 }, new PhraseMark { Start = 2, End = 12 } },
            Notes = new[]
            {
                new ScoreNote { Voice = 0, Pitch = 62, Start = 0, Duration = 1, Velocity = 80 },
                new ScoreNote { Voice = 0, Pitch = 62, Start = 11, Duration = 1, Velocity = 80, Articulation = Articulation.Legato },
                new ScoreNote { Voice = 0, Pitch = 62, Start = 12, Duration = 1, Velocity = 80 },
            },
        };
        var rotation = new Rotation();
        rotation.Add(score);
        var conductor = new Conductor(rotation, new PerformancePlan(1, 1, 200, 1000) { Gestures = HouseGestures.Breath | HouseGestures.Agogic });
        conductor.Mix(new float[100], 1, 1f);
        conductor.SetIntensity(0);
        conductor.Mix(new float[3901], 1, 1f);   // 1->0 at the tick-4 bar (voice leaves)
        conductor.SetIntensity(1);
        conductor.Mix(new float[4000], 1, 1f);   // 0->1 at the tick-8 bar (voice returns)
        Assert.That(Find(conductor, 1).EndSample, Is.EqualTo(12033), "the outer return is no new entrance after the voice leaves and returns");
    }
}

public class RobustnessTests
{
    private static Score Length(long lengthTicks) => new Score
    {
        Id = "length",
        Divisions = 1,
        BeatsPerBar = 4,
        TempoBpm = 60,
        LengthTicks = lengthTicks,
        Voices = new[] { new Voice { Id = "p", Timbre = Timbre.Piano } },
        Notes = new[] { new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 1, Velocity = 80 } },
    };

    [Test]
    public void Lengths_Past_The_Array_Limit_Are_Diagnostics()
    {
        // 0x7FFFFFC7 elements is the most one array holds; the tick map holds one past the last tick.
        Assert.That(Performer.MaxArrayLength, Is.EqualTo(0x7FFFFFC7));
        foreach (long length in new[] { int.MaxValue - 1L, Performer.MaxArrayLength, long.MaxValue })
        {
            var issues = new List<string>();
            Realization made = Performer.Realize(Length(length), new PerformancePlan(1, 0, 0, 1000), issues);
            Assert.That(string.Join("\n", issues), Does.Contain("music.length: the tick count does not fit in one array"), length.ToString());
            Assert.That(made.Notes, Is.Empty);
            Assert.That(Technique.Check(Length(length), new List<string>()), Is.False);
        }

        // The last length whose tick map fits is accepted; validation allocates nothing.
        long nominal;
        Assert.That(Performer.Validate(Length(Performer.MaxArrayLength - 1), new PerformancePlan(1, 0, 0, 1000), new List<string>(), out nominal), Is.True);
        Assert.That(nominal, Is.EqualTo(Performer.MaxArrayLength - 1));

        var derived = new List<string>();
        Performer.Realize(new Score
        {
            Id = "derived",
            Divisions = 1,
            BeatsPerBar = 4,
            TempoBpm = 60,
            Voices = new[] { new Voice { Id = "p" } },
            Notes = new[] { new ScoreNote { Voice = 0, Pitch = 60, Start = long.MaxValue - 1, Duration = 1, Velocity = 80 } },
        }, new PerformancePlan(1, 0, 0, 1000), derived);
        Assert.That(string.Join("\n", derived), Does.Contain("music.length"));

        // A pedal past a short written length raises the tick map to one past the limit.
        Score pedaled = Length(4);
        pedaled.Pedals = new[] { new PedalMark { Start = 0, End = Performer.MaxArrayLength } };
        var pedal = new List<string>();
        Realization rung = Performer.Realize(pedaled, new PerformancePlan(1, 0, 0, 1000), pedal);
        Assert.That(string.Join("\n", pedal), Does.Contain("music.length: the tick count does not fit in one array"));
        Assert.That(rung.Notes, Is.Empty);
    }

    /// <summary>
    /// At the highest rate and expression a 200-tick legato note's agogic tail saturates the
    /// realized end at long.MaxValue. A voice entering at <paramref name="enterAt"/> carries it.
    /// </summary>
    private static Score Endless(string id, int enterAt) => new Score
    {
        Id = id,
        Divisions = 1,
        BeatsPerBar = 1,
        TempoBpm = 1,
        LengthTicks = 201,
        Voices = new[]
        {
            new Voice { Id = "s", Timbre = Timbre.Strings },
            new Voice { Id = "long", Timbre = Timbre.Strings, EnterAtLevel = enterAt },
        },
        Notes = new[]
        {
            new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 1, Velocity = 80 },
            new ScoreNote { Voice = 1, Pitch = 67, Start = 0, Duration = 200, Velocity = 80, Articulation = Articulation.Legato },
        },
    };

    private static PerformancePlan Wide(int level = 0) => new PerformancePlan(1, level, int.MaxValue, int.MaxValue) { Gestures = HouseGestures.Agogic };

    private static void AssertNoWrappedTime(Conductor conductor)
    {
        foreach (ScheduledNote note in conductor.Scheduled())
        {
            Assert.That(note.StartSample, Is.GreaterThanOrEqualTo(0));
            Assert.That(note.EndSample, Is.GreaterThan(note.StartSample));
            // A join can extend the sounding end past the decay curve the strike shaped.
            long shaped = Synth.IsJoined(note) ? note.ShapeEndSample : note.EndSample;
            Assert.That(note.DecayEndSample, Is.GreaterThanOrEqualTo(shaped));
        }
    }

    [Test]
    public void A_Piece_That_Ends_At_The_Last_Sample_Plays_From_Sample_Zero()
    {
        var issues = new List<string>();
        Realization made = Performer.Realize(Endless("endless", 0), Wide(), issues);
        Assert.That(issues, Is.Empty, string.Join("; ", issues));
        Assert.That(made.LengthSamples, Is.EqualTo(long.MaxValue));

        var rotation = new Rotation();
        rotation.Add(Endless("endless", 0));
        var conductor = new Conductor(rotation, Wide());
        Assert.That(conductor.Issues(), Is.Empty);
        Assert.That(conductor.Scheduled().Max(n => n.EndSample), Is.EqualTo(long.MaxValue));
        AssertNoWrappedTime(conductor);
    }

    [Test]
    public void A_Piece_Past_64_Bit_Time_Is_A_Diagnostic_And_The_Next_Piece_Plays()
    {
        var rotation = new Rotation();
        rotation.Add(Piece("a"));
        rotation.Add(Endless("endless", 0));
        var conductor = new Conductor(rotation, Wide());
        conductor.Mix(new float[1], 1, 1f);
        // From sample 1 the saturated end would wrap to long.MinValue.
        conductor.Skip();
        Assert.That(conductor.CurrentId, Is.EqualTo("endless"));
        Assert.That(conductor.Issues(), Is.EqualTo(new[] { "conductor.time: endless does not fit in 64-bit sample time from sample 1" }));
        Assert.That(conductor.Scheduled(), Is.Empty);

        var buffer = new float[16];
        Assert.DoesNotThrow(() => conductor.Mix(buffer, 1, 1f));
        Assert.That(conductor.CurrentId, Is.EqualTo("a"));
        Assert.That(conductor.Issues(), Is.Empty);
        Assert.That(conductor.Scheduled(), Is.Not.Empty);
        AssertNoWrappedTime(conductor);
    }

    [Test]
    public void A_Rereading_Past_64_Bit_Time_Is_A_Diagnostic_At_The_Join()
    {
        var rotation = new Rotation();
        rotation.Add(Endless("grows", 1));
        var conductor = new Conductor(rotation, Wide());
        conductor.Mix(new float[1], 1, 1f);
        conductor.Skip();
        // Level 0 fits from sample 1; the voice entering at level 1 does not.
        Assert.That(conductor.Issues(), Is.Empty);
        Assert.That(conductor.Scheduled(), Is.Not.Empty);
        conductor.SetIntensity(1);
        Assert.That(conductor.Issues(), Is.EqualTo(new[] { "conductor.time: grows does not fit in 64-bit sample time from sample 1" }));
        AssertNoWrappedTime(conductor);
        Assert.DoesNotThrow(() => conductor.Mix(new float[16], 1, 1f));
        AssertNoWrappedTime(conductor);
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

    /// <summary>
    /// 300 bpm, 4 ticks a quarter, one beat a bar, 10 kHz: a bar is 2000 samples. The right hand
    /// leaps 60 -> 95 -> 96 on ticks 2, 3, 4; at level 0 the leap delays 95 to sample 2051,
    /// past the bar. <paramref name="held"/> adds a left-hand 95 sounding over the bar.
    /// </summary>
    private static Score Leap(bool held)
    {
        var notes = new List<ScoreNote>
        {
            new ScoreNote { Voice = 0, Pitch = 60, Start = 2, Duration = 1, Velocity = 80 },
            new ScoreNote { Voice = 0, Pitch = 95, Start = 3, Duration = 1, Velocity = 80 },
            new ScoreNote { Voice = 0, Pitch = 96, Start = 4, Duration = 1, Velocity = 80 },
        };
        if (held) notes.Add(new ScoreNote { Voice = 1, Pitch = 95, Start = 1, Duration = 6, Velocity = 80 });
        return new Score
        {
            Id = "leap",
            Divisions = 4,
            BeatsPerBar = 1,
            TempoBpm = 300,
            LengthTicks = 12,
            Voices = new[]
            {
                new Voice { Id = "rh", Timbre = Timbre.Piano, Hand = PianoHand.Right },
                new Voice { Id = "lh", Timbre = Timbre.Piano, Hand = PianoHand.Left },
            },
            Notes = notes.ToArray(),
        };
    }

    private static ScheduledNote Note(Conductor conductor, int index) => conductor.Scheduled().Single(n => n.Index == index);

    [Test]
    public void An_Intensity_Change_Never_Sounds_A_Hand_Out_Of_Written_Order()
    {
        var rotation = new Rotation();
        rotation.Add(Leap(false));
        var conductor = new Conductor(rotation, new PerformancePlan(1, 0, 100, 10000) { Gestures = HouseGestures.All & ~HouseGestures.Phrasing });
        Assert.That(Note(conductor, 1).StartSample, Is.EqualTo(2051), "the level 0 leap lands past the bar");
        conductor.Mix(new float[2000], 1, 1f);
        conductor.SetIntensity(1);

        var issues = new List<string>();
        RealizedNote wanted = Performer.Realize(Leap(false), new PerformancePlan(1, 1, 100, 10000) { Gestures = HouseGestures.All & ~HouseGestures.Phrasing }, issues).Notes.Single(n => n.Index == 1);
        Assert.That(wanted.StartSample, Is.LessThan(2000), "the level 1 reading wants it before the bar");
        // The leap the old reading had not sounded yet sounds at the bar, the soonest it can,
        // with the new reading's length, and no later than the note written after it.
        ScheduledNote leap = Note(conductor, 1);
        Assert.That(leap.StartSample, Is.EqualTo(2000));
        Assert.That(leap.EndSample - leap.StartSample, Is.EqualTo(wanted.EndSample - wanted.StartSample));
        Assert.That(leap.StartSample, Is.LessThanOrEqualTo(Note(conductor, 2).StartSample));
        Assert.That(conductor.Issues(), Is.Empty);
    }

    [Test]
    public void A_Note_Moved_To_The_Bar_Damps_The_Same_Key()
    {
        var rotation = new Rotation();
        rotation.Add(Leap(true));
        var conductor = new Conductor(rotation, new PerformancePlan(1, 0, 100, 10000) { Gestures = HouseGestures.All & ~HouseGestures.Phrasing });
        conductor.Mix(new float[2000], 1, 1f);
        conductor.SetIntensity(1);
        ScheduledNote held = Note(conductor, 3);
        ScheduledNote moved = Note(conductor, 1);
        Assert.That(moved.StartSample, Is.EqualTo(2000));
        // The restrike of key 95 at the bar damps the left hand's 95. The key was already fading
        // into its level 0 damper at 2051, inside one 15 ms release of the bar, so that release
        // finishes as it was going instead of stepping to silence; its ring keeps its length.
        double fade = 0.015 * 10000;
        Assert.That(held.EndSample, Is.EqualTo(2051));
        Assert.That(held.EndSample - moved.StartSample, Is.LessThanOrEqualTo((long)fade));
        Assert.That(held.DecayEndSample, Is.GreaterThan(held.EndSample));
    }

    [Test]
    public void Two_Changes_At_One_Bar_Act_As_One()
    {
        var rotation = new Rotation();
        rotation.Add(Leap(true));
        var conductor = new Conductor(rotation, new PerformancePlan(1, 0, 100, 10000) { Gestures = HouseGestures.All & ~HouseGestures.Phrasing });
        ScheduledNote[] page = conductor.Scheduled();
        conductor.Mix(new float[2000], 1, 1f);
        conductor.SetIntensity(1);
        Assert.That(Note(conductor, 1).StartSample, Is.EqualTo(2000), "level 1 restrikes key 95 on the bar");
        Assert.That(Note(conductor, 3).EndSample, Is.EqualTo(2051), "the held 95 finishes the release it is in");
        conductor.SetIntensity(0);
        // Back to level 0 before the bar sounded: the restrike at 2000 never played, so the held
        // 95 rings to the level 0 restrike at 2051 again, and every note is where level 0 had it.
        Assert.That(conductor.Scheduled(), Is.EqualTo(page));
        Assert.That(conductor.Issues(), Is.Empty);
    }

    [Test]
    public void A_Restrike_On_The_Bar_That_Leaves_Does_Not_Cut_The_Held_Key()
    {
        // 450 bpm, 4 ticks a bar, 1 kHz: the bar falls at sample 133. At level 1 the entering
        // voice's chord on tick 3 rolls its upper key 72 onto the bar and damps the held 72 there.
        var score = new Score
        {
            Id = "restrike-leaves",
            Divisions = 4,
            BeatsPerBar = 1,
            TempoBpm = 450,
            LengthTicks = 8,
            Voices = new[]
            {
                new Voice { Id = "held", Timbre = Timbre.Piano },
                new Voice { Id = "chord", Timbre = Timbre.Piano, EnterAtLevel = 1 },
            },
            Notes = new[]
            {
                new ScoreNote { Voice = 0, Pitch = 72, Start = 0, Duration = 7, Velocity = 80 },
                new ScoreNote { Voice = 1, Pitch = 48, Start = 3, Duration = 1, Velocity = 80 },
                new ScoreNote { Voice = 1, Pitch = 72, Start = 3, Duration = 1, Velocity = 80 },
            },
        };
        var plan = new PerformancePlan(1, 1, 100, 1000) { Gestures = HouseGestures.Roll };
        var rotation = new Rotation();
        rotation.Add(score);
        var conductor = new Conductor(rotation, plan);
        long bar = 133;
        Assert.That(Note(conductor, 2).StartSample, Is.EqualTo(bar), "the rolled key lands on the bar");
        Assert.That(Note(conductor, 0).EndSample, Is.EqualTo(bar), "and damps the held key there");
        conductor.Mix(new float[bar], 1, 1f);
        conductor.SetIntensity(0);
        var issues = new List<string>();
        RealizedNote page = Performer.Realize(score, new PerformancePlan(1, 0, 100, 1000) { Gestures = HouseGestures.Roll }, issues).Notes.Single(n => n.Index == 0);
        // The chord leaves with level 1: its rolled 72 has not sounded and is dropped (its 48 already
        // sounds and finishes), so the held key rings to its level 0 end.
        Assert.That(conductor.Scheduled().Any(n => n.Index == 2), Is.False);
        Assert.That(Note(conductor, 0).EndSample, Is.EqualTo(page.EndSample));
        Assert.That(page.EndSample, Is.GreaterThan(bar));
    }

    [Test]
    public void A_Voice_That_Leaves_At_The_Bar_Makes_No_New_Attack()
    {
        // Lead: at level 1 the priority-0 voice entering at level 1 waits behind the priority-3
        // voice on tick 3 and attacks after the bar line at sample 2000.
        var score = new Score
        {
            Id = "leaves",
            Divisions = 4,
            BeatsPerBar = 1,
            TempoBpm = 300,
            LengthTicks = 8,
            Voices = new[]
            {
                new Voice { Id = "lead", Timbre = Timbre.Strings, Priority = 3 },
                new Voice { Id = "under", Timbre = Timbre.Strings, Priority = 0, EnterAtLevel = 1 },
            },
            Notes = new[]
            {
                new ScoreNote { Voice = 0, Pitch = 72, Start = 3, Duration = 2, Velocity = 80 },
                new ScoreNote { Voice = 1, Pitch = 60, Start = 3, Duration = 2, Velocity = 80 },
            },
        };
        var plan = new PerformancePlan(1, 1, 100, 10000) { Gestures = HouseGestures.Lead };
        var rotation = new Rotation();
        rotation.Add(score);
        var conductor = new Conductor(rotation, plan);
        Assert.That(Note(conductor, 1).StartSample, Is.GreaterThan(2000), "the lower rank waits past the bar");
        conductor.Mix(new float[2000], 1, 1f);
        conductor.SetIntensity(0);
        Assert.That(conductor.Scheduled().Any(n => n.Voice == 1), Is.False);
        Assert.That(conductor.Scheduled().Any(n => n.Voice == 0), Is.True);
    }

    [Test]
    public void A_Join_Mixes_The_Same_In_Chunks()
    {
        float[] Render(int chunk)
        {
            var rotation = new Rotation();
            rotation.Add(Leap(true));
            var conductor = new Conductor(rotation, new PerformancePlan(1, 0, 100, 10000));
            conductor.Mix(new float[2000], 1, 1f);
            conductor.SetIntensity(1);
            var all = new float[6000];
            for (int at = 0; at < all.Length; at += chunk)
            {
                var part = new float[Math.Min(chunk, all.Length - at)];
                conductor.Mix(part, 1, 1f);
                Array.Copy(part, 0, all, at, part.Length);
            }
            return all;
        }
        float[] whole = Render(6000);
        Assert.That(whole.Any(s => s != 0f), Is.True);
        Assert.That(Render(37), Is.EqualTo(whole));
    }

    private static Score PhraseTail() => new Score
    {
        // 60 bpm, 4 beats a bar, 1 kHz: the bar falls at sample 4000, where a phrase starts.
        Id = "phrase-tail",
        Divisions = 1,
        BeatsPerBar = 4,
        TempoBpm = 60,
        LengthTicks = 8,
        Voices = new[]
        {
            new Voice { Id = "top", Timbre = Timbre.Strings, Priority = 12, EnterAtLevel = 1 },
            new Voice { Id = "under", Timbre = Timbre.Strings, Priority = 0 },
        },
        Notes = new[]
        {
            new ScoreNote { Voice = 1, Pitch = 60, Start = 0, Duration = 4, Velocity = 80, Articulation = Articulation.Legato },
            new ScoreNote { Voice = 1, Pitch = 62, Start = 4, Duration = 4, Velocity = 80 },
            new ScoreNote { Voice = 0, Pitch = 72, Start = 4, Duration = 4, Velocity = 80 },
        },
        Phrases = new[] { new PhraseMark { Start = 0, End = 4 }, new PhraseMark { Start = 4, End = 8 } },
    };

    private static PerformancePlan PhrasePlan(int level) =>
        new PerformancePlan(1, level, 200, 1000) { Gestures = HouseGestures.Lead | HouseGestures.Breath | HouseGestures.Agogic };

    [Test]
    public void A_Lead_Change_On_A_Phrase_Start_Bar_Ends_The_Old_Tail()
    {
        var rotation = new Rotation();
        rotation.Add(PhraseTail());
        var conductor = new Conductor(rotation, PhrasePlan(1));
        ScheduledNote old = Note(conductor, 0);
        // At level 1 the top voice leads, so the under voice's phrase waits and its legato tail,
        // lifted before the delayed onset, still sounds past the bar.
        Assert.That(old.EndSample, Is.EqualTo(4132));
        var issues = new List<string>();
        RealizedNote wanted = Performer.Realize(PhraseTail(), PhrasePlan(0), issues).Notes.Single(n => n.Index == 0);
        Assert.That(wanted.EndSample, Is.EqualTo(3820), "level 0 lifts before the bar");
        conductor.Mix(new float[4000], 1, 1f);
        conductor.SetIntensity(0);
        // The tail stops at the bar and releases at the strings' own 100 ms slope from full level.
        ScheduledNote tail = Note(conductor, 0);
        Assert.That(tail.EndSample, Is.EqualTo(4100));
        Assert.That(tail.JoinSample, Is.EqualTo(4000));
        Assert.That(tail.JoinLevel, Is.EqualTo(1.0));
        Assert.That(tail.ShapeEndSample, Is.EqualTo(4132));
        Assert.That(tail.DecayEndSample, Is.EqualTo(old.DecayEndSample));
        // The tail's click-free release runs to 4100, past the bar. The entrance waits out that
        // release plus the lift (180 samples at expression 200, 1 kHz), so the breath's silence opens.
        Assert.That(Note(conductor, 1).StartSample, Is.EqualTo(4280), "the new phrase waits out the tail's release plus the lift");
        Assert.That(conductor.Issues(), Is.Empty);
    }

    [Test]
    public void A_Cut_At_The_Bar_Continues_The_Release_It_Had()
    {
        var rotation = new Rotation();
        rotation.Add(PhraseTail());
        var conductor = new Conductor(rotation, PhrasePlan(1));
        ScheduledNote old = Note(conductor, 0);
        conductor.Mix(new float[4000], 1, 1f);
        conductor.SetIntensity(0);
        ScheduledNote tail = Note(conductor, 0);
        // The note's own contribution at the bar sample is what its old envelope had there.
        Assert.That(Synth.ReleaseAt(tail, 1000, 4000), Is.EqualTo(Synth.ReleaseAt(old, 1000, 4000)));
        var before = new float[1];
        var after = new float[1];
        Synth.Add(old, 1000, 4000, 1, before, 0);
        Synth.Add(tail, 1000, 4000, 1, after, 0);
        Assert.That(after[0], Is.EqualTo(before[0]));
        // Then it falls steadily to nothing by the new end, never faster than one fade.
        double last = Synth.ReleaseAt(tail, 1000, 4000);
        for (long s = 4001; s <= tail.EndSample; s++)
        {
            double level = Synth.ReleaseAt(tail, 1000, s);
            Assert.That(level, Is.LessThanOrEqualTo(last));
            Assert.That(last - level, Is.LessThanOrEqualTo(1.0 / 100 + 1e-12));
            last = level;
        }
        Assert.That(last, Is.EqualTo(0.0));
    }

    private static Score RestrikeOnTheBar(bool heldLeaves) => new Score
    {
        // 450 bpm, 4 ticks a bar, 1 kHz: the bar falls at sample 133. At level 1 the entering
        // voice's chord on tick 3 rolls its upper key 72 onto the bar and damps the held 72 there.
        Id = "restrike-leaves",
        Divisions = 4,
        BeatsPerBar = 1,
        TempoBpm = 450,
        LengthTicks = 8,
        Voices = new[]
        {
            new Voice { Id = "held", Timbre = Timbre.Piano, EnterAtLevel = heldLeaves ? 1 : 0 },
            new Voice { Id = "chord", Timbre = Timbre.Piano, EnterAtLevel = 1 },
        },
        Notes = new[]
        {
            new ScoreNote { Voice = 0, Pitch = 72, Start = 0, Duration = 7, Velocity = 80 },
            new ScoreNote { Voice = 1, Pitch = 48, Start = 3, Duration = 1, Velocity = 80 },
            new ScoreNote { Voice = 1, Pitch = 72, Start = 3, Duration = 1, Velocity = 80 },
        },
    };

    [TestCase(false)]
    [TestCase(true)]
    public void A_Key_Undamped_At_The_Join_Rises_Back_With_Its_Strike_Decay(bool heldLeaves)
    {
        var rotation = new Rotation();
        rotation.Add(RestrikeOnTheBar(heldLeaves));
        var conductor = new Conductor(rotation, new PerformancePlan(1, 1, 100, 1000) { Gestures = HouseGestures.Roll });
        ScheduledNote old = Note(conductor, 0);
        Assert.That(old.EndSample, Is.EqualTo(133), "the rolled restrike damps the held key on the bar");
        conductor.Mix(new float[133], 1, 1f);
        conductor.SetIntensity(0);
        ScheduledNote key = Note(conductor, 0);
        // The restrike is dropped with its voice. The held key rings to its undamped end whether
        // its own voice stays or leaves with the restrike.
        Assert.That(conductor.Scheduled().Any(n => n.Index == 2), Is.False);
        Assert.That(key.EndSample, Is.EqualTo(old.UndampedEndSample));
        Assert.That(key.EndSample, Is.GreaterThan(133));
        // Its damper had already faded it to nothing at the bar: it rises back from there over the
        // 15 ms piano fade instead of jumping, and its strike's decay curve and shape stay.
        Assert.That(key.JoinSample, Is.EqualTo(133));
        Assert.That(key.JoinLevel, Is.EqualTo(0.0));
        Assert.That(key.ShapeEndSample, Is.EqualTo(133));
        Assert.That(key.DecayEndSample, Is.EqualTo(old.DecayEndSample));
        Assert.That(Synth.ReleaseAt(key, 1000, 133), Is.EqualTo(0.0));
        Assert.That(Synth.ReleaseAt(key, 1000, 140), Is.EqualTo(7.0 / 15).Within(1e-12));
        Assert.That(Synth.ReleaseAt(key, 1000, 148), Is.EqualTo(1.0));
        var one = new float[1];
        Synth.Add(key, 1000, 133, 1, one, 0);
        Assert.That(one[0], Is.EqualTo(0f));
        // After the rise the key sounds exactly as its strike would have, with the old shape.
        double dur = 133 / 1000.0;
        double decay = (old.DecayEndSample - old.StartSample) / 1000.0;
        var at = new float[1];
        Synth.Add(key, 1000, 160, 1, at, 0);
        double wave = 80 / 127.0 * HouseStyle.VoiceGain * Synth.Wave(Timbre.Piano, Synth.Frequency(72), 0.160, 10.0, Math.Max(decay, dur));
        Assert.That(at[0], Is.EqualTo((float)wave));
    }

    [Test]
    public void The_Page_Damps_Exactly_On_The_Bar()
    {
        // A restrike written on the bar by an entering voice: the page damps the held key there
        // exactly; an expressive reading releases it over one piano fade.
        Score Score() => new Score
        {
            Id = "page-damper",
            Divisions = 4,
            BeatsPerBar = 1,
            TempoBpm = 450,
            LengthTicks = 8,
            Voices = new[]
            {
                new Voice { Id = "held", Timbre = Timbre.Piano },
                new Voice { Id = "strike", Timbre = Timbre.Piano, EnterAtLevel = 1 },
            },
            Notes = new[]
            {
                new ScoreNote { Voice = 0, Pitch = 72, Start = 0, Duration = 7, Velocity = 80 },
                new ScoreNote { Voice = 1, Pitch = 72, Start = 4, Duration = 2, Velocity = 80 },
            },
        };
        long EndAfterJoin(int expression)
        {
            var rotation = new Rotation();
            rotation.Add(Score());
            var conductor = new Conductor(rotation, new PerformancePlan(1, 0, expression, 1000) { Gestures = HouseGestures.None });
            conductor.Mix(new float[133], 1, 1f);
            conductor.SetIntensity(1);
            Assert.That(Note(conductor, 1).StartSample, Is.EqualTo(133));
            return Note(conductor, 0).EndSample;
        }
        Assert.That(EndAfterJoin(0), Is.EqualTo(133));
        Assert.That(EndAfterJoin(100), Is.EqualTo(148));
    }

    private static ScheduledNote Key(int index, long start, long end, long undamped) => new ScheduledNote
    {
        Index = index,
        Voice = index,
        Pitch = 60,
        Velocity = 80,
        Timbre = Timbre.Piano,
        StartSample = start,
        EndSample = end,
        DecayEndSample = 2000,
        UndampedEndSample = undamped,
    };

    [Test]
    public void A_Later_Join_Reads_The_Release_Of_The_Splice_In_Progress()
    {
        // A key rising back from silence since sample 100 meets another bar at 105, a third of
        // the way up its 15-sample fade, and the new reading ends it at 800.
        ScheduledNote rising = Key(0, 0, 1000, 1000);
        rising.ShapeEndSample = 100;
        rising.JoinSample = 100;
        rising.JoinLevel = 0;
        RealizedNote again = new RealizedNote { Index = 0, Voice = 0, Pitch = 60, Velocity = 80, Timbre = Timbre.Piano, EndSample = 800, DecayEndSample = 2000, UndampedEndSample = 800 };
        var made = new Realization { Notes = new[] { again }, BarSamples = new long[] { 0 }, LengthSamples = 800 };
        ScheduledNote joined = Conductor.Join(new[] { rising }, made, 0, 105, 10, 1000, false).Single();
        Assert.That(joined.JoinSample, Is.EqualTo(105));
        Assert.That(joined.JoinLevel, Is.EqualTo(1.0 / 3).Within(1e-12));
        Assert.That(joined.ShapeEndSample, Is.EqualTo(100), "the shape is still the strike's");
        Assert.That(joined.EndSample, Is.EqualTo(800));
        Assert.That(joined.UndampedEndSample, Is.EqualTo(800));
        Assert.That(Synth.ReleaseAt(joined, 1000, 105), Is.EqualTo(Synth.ReleaseAt(rising, 1000, 105)));
        // A reading that keeps the end keeps the splice: the rise does not restart.
        again.EndSample = 1000;
        again.UndampedEndSample = 1000;
        made.Notes = new[] { again };
        Assert.That(Conductor.Join(new[] { rising }, made, 0, 105, 10, 1000, false).Single(), Is.EqualTo(rising));
    }

    [Test]
    public void A_Damper_That_Fired_Before_The_Bar_Finishes_Its_Fade()
    {
        // The restrike at 700 sounded and the held key fades out through 715. Both voices leave
        // at the bar at 705: the key is already damped, so its fade finishes as it was.
        ScheduledNote held = Key(0, 0, 715, 1000);
        ScheduledNote strike = Key(1, 700, 900, 900);
        var made = new Realization { Notes = Array.Empty<RealizedNote>(), BarSamples = new long[] { 0 }, LengthSamples = 0 };
        List<ScheduledNote> kept = Conductor.Join(new[] { held, strike }, made, 0, 705, 10, 1000, false);
        ScheduledNote key = kept.Single(n => n.Index == 0);
        Assert.That(key.EndSample, Is.EqualTo(715));
        Assert.That(Synth.IsJoined(key), Is.False, "the fade under way is not spliced");
        Assert.That(key.UndampedEndSample, Is.EqualTo(705), "the key remembers its damper has fired");
        Assert.That(kept.Single(n => n.Index == 1), Is.EqualTo(strike));
    }

    [Test]
    public void A_Fired_Damper_Holds_At_A_Later_Join_After_Its_Restrike_Ends()
    {
        // The restrike at 30 fades the key out through 45 and itself ends at 31. A join at 35
        // drops the finished restrike from the schedule; another at 40 must not lift the damper.
        ScheduledNote held = Key(0, 0, 45, 100);
        ScheduledNote strike = Key(1, 30, 31, 31);
        var empty = new Realization { Notes = Array.Empty<RealizedNote>(), BarSamples = new long[] { 0 }, LengthSamples = 0 };
        List<ScheduledNote> first = Conductor.Join(new[] { held, strike }, empty, 0, 35, 10, 1000, false);
        Assert.That(first.Any(n => n.Index == 1), Is.False);
        ScheduledNote key = Conductor.Join(first.ToArray(), empty, 0, 40, 10, 1000, false).Single();
        Assert.That(key.EndSample, Is.EqualTo(45));
        Assert.That(Synth.IsJoined(key), Is.False);
    }

    [Test]
    public void A_Fired_Damper_Holds_When_The_Key_Voice_Stays()
    {
        // The restrike at 32 fades the key out through 47 and ends at 36. The join at 40 drops it;
        // at 44 the key's own voice is still in the new reading, which would ring it to 100.
        ScheduledNote held = Key(0, 0, 47, 100);
        ScheduledNote strike = Key(1, 32, 36, 36);
        var empty = new Realization { Notes = Array.Empty<RealizedNote>(), BarSamples = new long[] { 0 }, LengthSamples = 0 };
        List<ScheduledNote> first = Conductor.Join(new[] { held, strike }, empty, 0, 40, 10, 1000, false);
        RealizedNote stays = new RealizedNote { Index = 0, Voice = 0, Pitch = 60, Velocity = 80, Timbre = Timbre.Piano, EndSample = 100, DecayEndSample = 2000, UndampedEndSample = 100 };
        var made = new Realization { Notes = new[] { stays }, BarSamples = new long[] { 0 }, LengthSamples = 100 };
        ScheduledNote key = Conductor.Join(first.ToArray(), made, 0, 44, 10, 1000, false).Single();
        Assert.That(key.EndSample, Is.EqualTo(47));
        Assert.That(Synth.IsJoined(key), Is.False);
    }

    [Test]
    public void A_Held_Key_The_New_Reading_Ended_Before_Its_Attack_Releases_At_The_Bar()
    {
        // Old reading [80, 130); the new reading has the key at [0, 50). The attack at 80 stays,
        // and the key releases from full level at the bar at 100 over its 15-sample piano fade.
        ScheduledNote held = Key(0, 80, 130, 130);
        RealizedNote early = new RealizedNote { Index = 0, Voice = 0, Pitch = 60, Velocity = 80, Timbre = Timbre.Piano, StartSample = 0, EndSample = 50, DecayEndSample = 50, UndampedEndSample = 50 };
        var made = new Realization { Notes = new[] { early }, BarSamples = new long[] { 0 }, LengthSamples = 50 };
        ScheduledNote key = Conductor.Join(new[] { held }, made, 0, 100, 10, 1000, false).Single();
        Assert.That(key.StartSample, Is.EqualTo(80));
        Assert.That(key.EndSample, Is.EqualTo(115));
        Assert.That(key.JoinLevel, Is.EqualTo(1.0));
        Assert.That(key.ShapeEndSample, Is.EqualTo(130));
    }

    [Test]
    public void A_Release_Tail_At_The_End_Of_64_Bit_Time_Saturates()
    {
        // A strings note ends at the last sample of 64-bit time; a join 700 samples before it.
        ScheduledNote note = new ScheduledNote
        {
            Index = 0,
            Pitch = 60,
            Velocity = 80,
            Timbre = Timbre.Strings,
            StartSample = long.MaxValue - 1000000,
            EndSample = long.MaxValue,
            DecayEndSample = long.MaxValue,
            UndampedEndSample = long.MaxValue,
        };
        long bar = long.MaxValue - 700;
        RealizedNote cut = new RealizedNote { Index = 0, Pitch = 60, Velocity = 80, Timbre = Timbre.Strings, EndSample = bar, DecayEndSample = bar, UndampedEndSample = bar };
        var made = new Realization { Notes = new[] { cut }, BarSamples = new long[] { 0 }, LengthSamples = bar };
        ScheduledNote joined = Conductor.Join(new[] { note }, made, 0, bar, 10, 10000, false).Single();
        Assert.That(joined.EndSample, Is.GreaterThan(bar).And.LessThanOrEqualTo(long.MaxValue));
        // A reading that keeps the end needs no tail at all.
        cut.EndSample = long.MaxValue;
        cut.DecayEndSample = long.MaxValue;
        cut.UndampedEndSample = long.MaxValue;
        made.Notes = new[] { cut };
        Assert.That(Conductor.Join(new[] { note }, made, 0, bar, 10, 10000, false).Single(), Is.EqualTo(note));
        // Nor does one that extends a note already ending near the end of time.
        note.EndSample = long.MaxValue - 100;
        Assert.That(Conductor.Join(new[] { note }, made, 0, bar, 10, 10000, false).Single().EndSample, Is.EqualTo(long.MaxValue));
    }

    private static ScheduledNote Bowed(long start, long end) => new ScheduledNote
    {
        Index = 0,
        Voice = 0,
        Pitch = 60,
        Velocity = 80,
        Timbre = Timbre.Strings,
        StartSample = start,
        EndSample = end,
        DecayEndSample = end,
        UndampedEndSample = end,
    };

    private static Realization BowedReading(long end) => new Realization
    {
        Notes = new[] { new RealizedNote { Index = 0, Voice = 0, Pitch = 60, Velocity = 80, Timbre = Timbre.Strings, EndSample = end, DecayEndSample = end, UndampedEndSample = end } },
        BarSamples = new long[] { 0 },
        LengthSamples = end,
    };

    [Test]
    public void A_Note_Cut_On_A_Bar_Line_Follows_A_Second_Reading_On_The_Same_Sample()
    {
        // A join at 500 cuts a strings note there: its undamped end is now the bar itself.
        ScheduledNote cut = Conductor.Join(new[] { Bowed(0, 1000) }, BowedReading(500), 0, 500, 10, 1000, false).Single();
        Assert.That(cut.UndampedEndSample, Is.EqualTo(500));
        Assert.That(cut.EndSample, Is.GreaterThan(500));
        // A second bar line on the same sample reads it held to 1200. No sample of the release has
        // played (the revival guard is a strict undamped < bar), so the newer reading holds.
        ScheduledNote again = Conductor.Join(new[] { cut }, BowedReading(1200), 0, 500, 10, 1000, false).Single();
        Assert.That(again.EndSample, Is.EqualTo(1200));
        Assert.That(again.UndampedEndSample, Is.EqualTo(1200));
        Assert.That(again.ShapeEndSample, Is.EqualTo(1000), "the shape is still the stroke's");
        Assert.That(again.JoinSample, Is.EqualTo(500));
        Assert.That(again.JoinLevel, Is.EqualTo(1.0), "the cut had not begun to fade");
        Assert.That(Synth.ReleaseAt(again, 1000, 500), Is.EqualTo(Synth.ReleaseAt(cut, 1000, 500)));
    }

    [Test]
    public void A_Note_Cut_At_An_Earlier_Join_Finishes_Its_Release_At_A_Later_One()
    {
        // A join at 500 cuts a strings note; a later bar line falls inside its release, and the
        // reading there would hold the note to 1200. Its own end has passed: it only finishes fading.
        ScheduledNote cut = Conductor.Join(new[] { Bowed(0, 1000) }, BowedReading(500), 0, 500, 10, 1000, false).Single();
        long later = 500 + (cut.EndSample - 500) / 2;
        Assert.That(later, Is.GreaterThan(500).And.LessThan(cut.EndSample), "the later bar is inside the release");
        ScheduledNote kept = Conductor.Join(new[] { cut }, BowedReading(1200), 0, later, 10, 1000, false).Single();
        Assert.That(kept.EndSample, Is.EqualTo(cut.EndSample), "no reading revives it");
        Assert.That(kept.JoinSample, Is.EqualTo(cut.JoinSample), "the release under way is not spliced again");
        Assert.That(kept.JoinLevel, Is.EqualTo(cut.JoinLevel));
        Assert.That(kept.ShapeEndSample, Is.EqualTo(cut.ShapeEndSample));
        Assert.That(kept.UndampedEndSample, Is.LessThanOrEqualTo(later), "it stays finished for any later join");
        for (long s = later; s <= cut.EndSample; s++)
            Assert.That(Synth.ReleaseAt(kept, 1000, s), Is.EqualTo(Synth.ReleaseAt(cut, 1000, s)), "sample " + s);
        // A third join, later still, keeps it fading too.
        long third = later + (cut.EndSample - later) / 2;
        ScheduledNote last = Conductor.Join(new[] { kept }, BowedReading(1200), 0, third, 10, 1000, false).Single();
        Assert.That(last.EndSample, Is.EqualTo(cut.EndSample));
    }

    [Test]
    public void A_Join_Inside_One_Mix_Call_Is_The_Same_In_Any_Chunks()
    {
        float[] Render(int chunk)
        {
            var rotation = new Rotation();
            rotation.Add(PhraseTail());
            var conductor = new Conductor(rotation, PhrasePlan(1));
            var whole = new float[6000];
            // The change is queued before the bar, so the mix that crosses the bar applies it.
            conductor.Mix(new float[1000], 1, 1f);
            conductor.SetIntensity(0);
            int done = 0;
            // chunk 0 cycles irregular sizes: 1, 997, 13, 1, ...
            int step = chunk == 0 ? 1 : chunk;
            while (done < whole.Length)
            {
                int n = Math.Min(step, whole.Length - done);
                var part = new float[n];
                conductor.Mix(part, 1, 1f);
                Array.Copy(part, 0, whole, done, n);
                done += n;
                if (chunk == 0) step = step == 1 ? 997 : step == 997 ? 13 : 1;
            }
            return whole;
        }
        float[] single = Render(6000);
        Assert.That(single.Any(s => s != 0f), Is.True);
        Assert.That(Render(1), Is.EqualTo(single));
        Assert.That(Render(0), Is.EqualTo(single));
    }

    [Test]
    public void An_Extension_Mid_Fade_Rises_From_The_Level_It_Had()
    {
        // The key is 8 samples from its end at the bar, partway down its 15-sample fade, and the
        // new reading lets it ring to 500.
        ScheduledNote fading = Key(0, 0, 108, 108);
        RealizedNote longer = new RealizedNote { Index = 0, Voice = 0, Pitch = 60, Velocity = 80, Timbre = Timbre.Piano, EndSample = 500, DecayEndSample = 2000, UndampedEndSample = 500 };
        var made = new Realization { Notes = new[] { longer }, BarSamples = new long[] { 0 }, LengthSamples = 500 };
        ScheduledNote key = Conductor.Join(new[] { fading }, made, 0, 100, 10, 1000, false).Single();
        double was = Synth.ReleaseAt(fading, 1000, 100);
        Assert.That(was, Is.GreaterThan(0.0).And.LessThan(1.0));
        Assert.That(key.JoinLevel, Is.EqualTo(was));
        Assert.That(Synth.ReleaseAt(key, 1000, 100), Is.EqualTo(was));
        var a = new float[1];
        var b = new float[1];
        Synth.Add(fading, 1000, 100, 1, a, 0);
        Synth.Add(key, 1000, 100, 1, b, 0);
        Assert.That(b[0], Is.EqualTo(a[0]));
        Assert.That(Synth.ReleaseAt(key, 1000, 115), Is.EqualTo(1.0));
        Assert.That(key.EndSample, Is.EqualTo(500));
    }

    [Test]
    public void Changing_Back_At_The_Same_Bar_Undoes_A_Splice()
    {
        var rotation = new Rotation();
        rotation.Add(RestrikeOnTheBar(false));
        var conductor = new Conductor(rotation, new PerformancePlan(1, 1, 100, 1000) { Gestures = HouseGestures.Roll });
        ScheduledNote[] page = conductor.Scheduled();
        conductor.Mix(new float[133], 1, 1f);
        conductor.SetIntensity(0);
        Assert.That(Synth.IsJoined(Note(conductor, 0)), Is.True);
        conductor.SetIntensity(1);
        Assert.That(conductor.Scheduled(), Is.EqualTo(page));
        var back = new float[200];
        conductor.Mix(back, 1, 1f);
        var straight = new Rotation();
        straight.Add(RestrikeOnTheBar(false));
        var never = new Conductor(straight, new PerformancePlan(1, 1, 100, 1000) { Gestures = HouseGestures.Roll });
        never.Mix(new float[133], 1, 1f);
        var expected = new float[200];
        never.Mix(expected, 1, 1f);
        Assert.That(back, Is.EqualTo(expected));
    }
}

public class BarCueTests
{
    private const int Rate = 8000;

    private static Rotation Lantern()
    {
        var rotation = new Rotation();
        rotation.Add(Repertoire.LanternPrelude());
        rotation.Add(Repertoire.LanternCadence());
        return rotation;
    }

    private static PerformancePlan Plan(int level, int expression = 100) => new PerformancePlan(1, level, expression, Rate);

    private static float[] Play(Conductor conductor, long frames, int chunk)
    {
        var all = new float[frames];
        long done = 0;
        while (done < frames)
        {
            var part = new float[Math.Min(chunk, frames - done)];
            conductor.Mix(part, 1, 1f);
            Array.Copy(part, 0, all, done, part.Length);
            done += part.Length;
        }
        return all;
    }

    private static long PreludeEnd(Conductor conductor)
    {
        conductor.HoldAtPieceEnd = true;
        long before;
        do
        {
            before = conductor.Position;
            conductor.Mix(new float[4096], 1, 1f);
        }
        while (conductor.Position != before);
        conductor.HoldAtPieceEnd = false;
        return conductor.Position;
    }

    [Test]
    public void A_Cue_On_Bar_One_Reads_The_Piece_At_That_Level()
    {
        var cued = new Conductor(Lantern(), Plan(0), new[] { (1L, 3) });
        var plain = new Conductor(Lantern(), Plan(3));
        Assert.That(cued.Scheduled(), Is.EqualTo(plain.Scheduled()));
        Assert.That(Play(cued, Rate * 4, 4096), Is.EqualTo(Play(plain, Rate * 4, 4096)));
    }

    [Test]
    public void A_Cue_Lands_On_Its_Bar_Line_Like_A_Change_Made_There()
    {
        var cued = new Conductor(Lantern(), Plan(0), new[] { (5L, 3) });
        var byHand = new Conductor(Lantern(), Plan(0));
        long bar5 = byHand.BarLines()[4];
        float[] head = Play(byHand, bar5, 4096);
        byHand.SetIntensity(3);
        float[] tail = Play(byHand, Rate * 8, 4096);
        float[] expected = head.Concat(tail).ToArray();
        Assert.That(Play(cued, expected.Length, 4096), Is.EqualTo(expected));
        Assert.That(cued.BarsBegun, Is.GreaterThanOrEqualTo(5));
    }

    [Test]
    public void A_Later_Cue_Follows_Bars_Moved_By_An_Earlier_Join()
    {
        var cued = new Conductor(Lantern(), Plan(3), new[] { (3L, 0), (6L, 3) });
        var byHand = new Conductor(Lantern(), Plan(3));
        float[] a = Play(byHand, byHand.BarLines()[2], 4096);
        byHand.SetIntensity(0);
        long bar6 = byHand.BarLines()[5];
        float[] b = Play(byHand, bar6 - byHand.Position, 4096);
        byHand.SetIntensity(3);
        float[] c = Play(byHand, Rate * 6, 4096);
        float[] expected = a.Concat(b).Concat(c).ToArray();
        Assert.That(Play(cued, expected.Length, 4096), Is.EqualTo(expected));
    }

    [Test]
    public void Cued_Output_Does_Not_Depend_On_The_Buffer_Size()
    {
        var probe = new Conductor(Lantern(), Plan(0), new[] { (4L, 2) });
        long bar4 = probe.BarLines()[3];
        long frames = bar4 + Rate * 3;
        float[] reference = Play(new Conductor(Lantern(), Plan(0), new[] { (4L, 2) }), frames, 4096);
        Assert.That(Play(new Conductor(Lantern(), Plan(0), new[] { (4L, 2) }), frames, 997), Is.EqualTo(reference));
        // A buffer that ends exactly on the cued bar line.
        Assert.That(Play(new Conductor(Lantern(), Plan(0), new[] { (4L, 2) }), frames, (int)bar4), Is.EqualTo(reference));
    }

    [Test]
    public void Bars_Count_Across_Pieces_And_A_First_Bar_Cue_Leaves_The_Outgoing_Piece_Alone()
    {
        var plain = new Conductor(Lantern(), Plan(3));
        long end = PreludeEnd(plain);
        Assert.That(plain.BarsBegun, Is.EqualTo(8));
        Assert.That(plain.CurrentId, Is.EqualTo(Repertoire.LanternPrelude().Id));

        var cued = new Conductor(Lantern(), Plan(3), new[] { (9L, 0) });
        Assert.That(PreludeEnd(cued), Is.EqualTo(end));
        cued.Mix(new float[1], 1, 1f);
        Assert.That(cued.CurrentId, Is.EqualTo(Repertoire.LanternCadence().Id));
        Assert.That(cued.BarsBegun, Is.EqualTo(9));
        Assert.That(cued.Plan.IntensityLevel, Is.EqualTo(0));
        var issues = new List<string>();
        Realization cadence = Performer.Realize(Repertoire.LanternCadence(), Plan(0), issues);
        Assert.That(issues, Is.Empty);
        ScheduledNote[] scheduled = cued.Scheduled();
        Assert.That(scheduled.Length, Is.EqualTo(cadence.Notes.Length));
        for (int i = 0; i < scheduled.Length; i++)
            Assert.That(scheduled[i].StartSample, Is.EqualTo(cadence.Notes[i].StartSample + end));

        // The cadence has two bars; the loop then returns to the prelude's first bar as bar 11.
        long cadenceEnd = PreludeEnd(cued);
        Assert.That(cued.BarsBegun, Is.EqualTo(10));
        Assert.That(cadenceEnd, Is.GreaterThan(end));
        cued.Mix(new float[1], 1, 1f);
        Assert.That(cued.BarsBegun, Is.EqualTo(11));
    }

    [Test]
    public void A_Buffer_Spanning_Many_Bars_Still_Lands_A_Later_Cue()
    {
        var probe = new Conductor(Lantern(), Plan(0, 0));
        long frames = PreludeEnd(probe);
        float[] small = Play(new Conductor(Lantern(), Plan(0, 0), new[] { (5L, 3) }), frames, 4096);
        var whole = new Conductor(Lantern(), Plan(0, 0), new[] { (5L, 3) });
        float[] once = Play(whole, frames, (int)frames);
        Assert.That(once, Is.EqualTo(small));
        Assert.That(whole.Plan.IntensityLevel, Is.EqualTo(3));
        Assert.That(whole.BarsBegun, Is.EqualTo(8));
    }

    [Test]
    public void One_Buffer_Into_The_Next_Piece_Counts_Every_Bar()
    {
        long end = PreludeEnd(new Conductor(Lantern(), Plan(0), new[] { (5L, 3) }));
        var conductor = new Conductor(Lantern(), Plan(0), new[] { (5L, 3) });
        Play(conductor, end + 1, (int)(end + 1));
        Assert.That(conductor.CurrentId, Is.EqualTo(Repertoire.LanternCadence().Id));
        Assert.That(conductor.BarsBegun, Is.EqualTo(9));
    }

    [Test]
    public void Skip_Counts_The_Bars_Already_Played()
    {
        var conductor = new Conductor(Lantern(), Plan(3), new[] { (100L, 0) });
        long bar3 = conductor.BarLines()[2];
        Play(conductor, bar3 + 1, (int)(bar3 + 1));
        conductor.Skip();
        // Bars 1-3 of the prelude, then the cadence's first bar.
        Assert.That(conductor.BarsBegun, Is.EqualTo(4));
        Assert.That(conductor.CurrentId, Is.EqualTo(Repertoire.LanternCadence().Id));
    }

    [Test]
    public void Cues_That_Change_Back_On_One_Bar_Leave_The_Performance_As_It_Was()
    {
        var cued = new Conductor(Lantern(), Plan(3), new[] { (5L, 0), (5L, 3) });
        var plain = new Conductor(Lantern(), Plan(3));
        long frames = plain.BarLines()[4] + Rate * 4;
        Assert.That(Play(cued, frames, 4096), Is.EqualTo(Play(plain, frames, 4096)));
    }

    [Test]
    public void A_Bar_Starting_On_The_Last_Frame_Is_Not_Begun()
    {
        var cued = new Conductor(Lantern(), Plan(0), new[] { (5L, 3) });
        long bar5 = cued.BarLines()[4];
        Play(cued, bar5, 4096);
        Assert.That(cued.BarsBegun, Is.EqualTo(4));
        Assert.That(cued.Plan.IntensityLevel, Is.EqualTo(0));
        cued.Mix(new float[1], 1, 1f);
        Assert.That(cued.BarsBegun, Is.EqualTo(5));
        Assert.That(cued.Plan.IntensityLevel, Is.EqualTo(3));
    }

    // At one sample per second and 200 quarters a minute, bar lines fall on samples 0,0,0,0,1,1,1:
    // bars 5 and 6 share sample 1, where the piece would end without the voice entering at 2.
    private static Score SharedLines() => new Score
    {
        Id = "shared",
        Divisions = 1,
        BeatsPerBar = 1,
        TempoBpm = 200,
        LengthTicks = 6,
        Voices = new[]
        {
            new Voice { Id = "low", Timbre = Timbre.Strings },
            new Voice { Id = "late", Timbre = Timbre.Strings, EnterAtLevel = 2 },
        },
        Notes = new[]
        {
            new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 1, Velocity = 80 },
            new ScoreNote { Voice = 1, Pitch = 64, Start = 5, Duration = 1, Velocity = 80 },
        },
    };

    private static Score OneBarPerSample() => new Score
    {
        Id = "plain",
        Divisions = 1,
        BeatsPerBar = 1,
        TempoBpm = 60,
        LengthTicks = 4,
        Voices = new[] { new Voice { Id = "v", Timbre = Timbre.Strings } },
        Notes = new[] { new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 4, Velocity = 80 } },
    };

    [Test]
    public void A_Cut_On_A_Shared_Bar_Line_Leaves_Every_Bar_There_Unbegun()
    {
        var rotation = new Rotation();
        rotation.Add(SharedLines());
        rotation.Add(OneBarPerSample());
        // Bar 5 changes to 3 (the late voice stays); bar 6, on the same sample, drops it and ends
        // the piece there. Neither bar plays a sample.
        var conductor = new Conductor(rotation, new PerformancePlan(1, 2, 0, 1), new[] { (5L, 3), (6L, 0) });
        Assert.That(conductor.BarLines(), Is.EqualTo(new long[] { 0, 0, 0, 0, 1, 1, 1 }));
        conductor.HoldAtPieceEnd = true;
        conductor.Mix(new float[4], 1, 1f);
        Assert.That(conductor.Position, Is.EqualTo(1));
        Assert.That(conductor.BarsBegun, Is.EqualTo(4));
        // The next piece's first bar is bar 5, read at bar 5's level; bar 6 follows on its own line.
        conductor.HoldAtPieceEnd = false;
        conductor.Mix(new float[1], 1, 1f);
        Assert.That(conductor.CurrentId, Is.EqualTo("plain"));
        Assert.That(conductor.BarsBegun, Is.EqualTo(5));
        Assert.That(conductor.Plan.IntensityLevel, Is.EqualTo(3));
        conductor.Mix(new float[1], 1, 1f);
        Assert.That(conductor.BarsBegun, Is.EqualTo(6));
        Assert.That(conductor.Plan.IntensityLevel, Is.EqualTo(0));
        Assert.That(conductor.IssuesSeen(), Is.Empty);
    }

    // A piano voice entering at level 3 rings through a pedal longer than any tick map can hold, so
    // a reading at level 3 fails; at level 0 the piece reads. One sample per second, one bar per
    // sample at 60 quarters a minute, unless a test asks for a faster tempo.
    private static Score PedalTooLong(long tempo, long length, ScoreNote[] lower) => new Score
    {
        Id = "pedal",
        Divisions = 1,
        BeatsPerBar = 1,
        TempoBpm = (int)tempo,
        LengthTicks = length,
        Voices = new[]
        {
            new Voice { Id = "low", Timbre = Timbre.Strings },
            new Voice { Id = "keys", Timbre = Timbre.Piano, EnterAtLevel = 3 },
        },
        Notes = lower.Concat(new[] { new ScoreNote { Voice = 1, Pitch = 72, Start = 0, Duration = 1, Velocity = 80 } }).ToArray(),
        Pedals = new[] { new PedalMark { Start = 0, End = Performer.MaxArrayLength + 10L, Voice = 1 } },
    };

    [Test]
    public void A_Change_That_Reads_After_A_Failed_Cue_Counts_The_Later_Bars()
    {
        var rotation = new Rotation();
        // A strings note holds through all four bars, so the failed cue on bar 2 leaves it ringing.
        rotation.Add(PedalTooLong(60, 4, new[] { new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 4, Velocity = 80 } }));
        var conductor = new Conductor(rotation, new PerformancePlan(1, 0, 0, 1), new[] { (2L, 3) });
        Assert.That(conductor.Issues(), Is.Empty);
        conductor.Mix(new float[2], 1, 1f);
        Assert.That(conductor.IssuesSeen(), Is.Not.Empty, "the cue's reading failed");
        Assert.That(conductor.BarsBegun, Is.EqualTo(2));
        // Back to level 0 from bar 3: that reading succeeds, so bars 3 and 4 begin again.
        conductor.SetIntensity(0);
        conductor.Mix(new float[1], 1, 1f);
        Assert.That(conductor.Issues(), Is.Empty);
        Assert.That(conductor.BarsBegun, Is.EqualTo(3));
        conductor.Mix(new float[1], 1, 1f);
        Assert.That(conductor.BarsBegun, Is.EqualTo(4));
    }

    [Test]
    public void A_Change_On_A_Shared_Line_Replaces_The_Cue_That_Failed_There()
    {
        var rotation = new Rotation();
        // At 120 quarters a minute the bar lines fall on samples 0,0,1,1,2: bars 3 and 4 share sample 1.
        rotation.Add(PedalTooLong(120, 4, new[] { new ScoreNote { Voice = 0, Pitch = 60, Start = 2, Duration = 2, Velocity = 80 } }));
        var conductor = new Conductor(rotation, new PerformancePlan(1, 0, 0, 1), new[] { (4L, 3) });
        Assert.That(conductor.BarLines(), Is.EqualTo(new long[] { 0, 0, 1, 1, 2 }));
        ScheduledNote[] written = conductor.Scheduled();
        conductor.HoldAtPieceEnd = true;
        conductor.Mix(new float[2], 1, 1f);
        // Bar 4's reading failed and nothing was held over its line, so playback stops there.
        Assert.That(conductor.Position, Is.EqualTo(1));
        Assert.That(conductor.IssuesSeen(), Is.Not.Empty);
        // A change back to level 0 on that sample is a second change on bar 4: it undoes the cue.
        conductor.SetIntensity(0);
        Assert.That(conductor.IssuesSeen(), Is.Empty, "the failed reading never plays");
        Assert.That(conductor.Scheduled(), Is.EqualTo(written));
        conductor.Mix(new float[1], 1, 1f);
        Assert.That(conductor.BarsBegun, Is.EqualTo(4));
    }

    [Test]
    public void A_Cut_Hands_The_Next_Piece_The_Level_Its_Line_Was_Reached_At()
    {
        var rotation = new Rotation();
        rotation.Add(SharedLines());
        rotation.Add(OneBarPerSample());
        // Only bar 6 changes. It ends the piece on the line it shares with bar 5.
        var conductor = new Conductor(rotation, new PerformancePlan(1, 2, 0, 1), new[] { (6L, 0) });
        conductor.HoldAtPieceEnd = true;
        conductor.Mix(new float[4], 1, 1f);
        Assert.That(conductor.Position, Is.EqualTo(1));
        Assert.That(conductor.BarsBegun, Is.EqualTo(4));
        Assert.That(conductor.Plan.IntensityLevel, Is.EqualTo(0), "the piece still holds the cut's reading");
        conductor.HoldAtPieceEnd = false;
        // Bar 5 is the next piece's first bar, at the level bar 5 had; bar 6 then changes to 0.
        conductor.Mix(new float[1], 1, 1f);
        Assert.That(conductor.BarsBegun, Is.EqualTo(5));
        Assert.That(conductor.Plan.IntensityLevel, Is.EqualTo(2));
        conductor.Mix(new float[1], 1, 1f);
        Assert.That(conductor.BarsBegun, Is.EqualTo(6));
        Assert.That(conductor.Plan.IntensityLevel, Is.EqualTo(0));
    }

    [Test]
    public void A_Bar_Passed_While_Only_Held_Notes_Rang_Takes_No_Number()
    {
        var rotation = new Rotation();
        rotation.Add(PedalTooLong(60, 5, new[] { new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 5, Velocity = 80 } }));
        var conductor = new Conductor(rotation, new PerformancePlan(1, 0, 0, 1), new[] { (2L, 3), (3L, 1) });
        // Bar 2's reading fails; the held note rings over written bar 3's line at sample 2.
        conductor.Mix(new float[3], 1, 1f);
        Assert.That(conductor.Position, Is.EqualTo(3));
        Assert.That(conductor.BarsBegun, Is.EqualTo(2));
        // Level 0 reads again from written bar 4, the next bar to begin: it is bar 3 and takes bar 3's cue.
        conductor.SetIntensity(0);
        conductor.Mix(new float[1], 1, 1f);
        Assert.That(conductor.BarsBegun, Is.EqualTo(3));
        Assert.That(conductor.Plan.IntensityLevel, Is.EqualTo(1));
        conductor.Mix(new float[1], 1, 1f);
        Assert.That(conductor.BarsBegun, Is.EqualTo(4));
    }

    [Test]
    public void Changes_On_A_Shared_Line_Stay_On_The_Bar_Of_The_Join()
    {
        var rotation = new Rotation();
        Score score = PedalTooLong(120, 4, new[] { new ScoreNote { Voice = 0, Pitch = 60, Start = 2, Duration = 2, Velocity = 80 } });
        // A voice entering at level 1 has a note on written bar 3, which shares its sample with bar 4.
        score.Voices = score.Voices.Concat(new[] { new Voice { Id = "mid", Timbre = Timbre.Strings, EnterAtLevel = 1 } }).ToArray();
        score.Notes = score.Notes.Concat(new[] { new ScoreNote { Voice = 2, Pitch = 67, Start = 2, Duration = 1, Velocity = 80 } }).ToArray();
        rotation.Add(score);
        var conductor = new Conductor(rotation, new PerformancePlan(1, 0, 0, 1), new[] { (4L, 3) });
        conductor.HoldAtPieceEnd = true;
        conductor.Mix(new float[2], 1, 1f);
        Assert.That(conductor.Position, Is.EqualTo(1));
        // Back to 0 undoes the cue; a further change on the same sample is still a change on bar 4,
        // so the note written on bar 3 does not enter.
        conductor.SetIntensity(0);
        conductor.SetIntensity(1);
        Assert.That(conductor.Scheduled().Any(n => n.Pitch == 67), Is.False);
        Assert.That(conductor.IssuesSeen(), Is.Empty);
    }

    private static Rotation CadenceOnly()
    {
        var rotation = new Rotation();
        rotation.Add(Repertoire.LanternCadence());
        return rotation;
    }

    [Test]
    public void A_Piece_Skipped_Before_It_Sounds_Gives_Its_First_Bar_To_The_Next()
    {
        var conductor = new Conductor(Lantern(), Plan(0), new[] { (1L, 3), (2L, 0) });
        conductor.Skip();
        Assert.That(conductor.CurrentId, Is.EqualTo(Repertoire.LanternCadence().Id));
        Assert.That(conductor.BarsBegun, Is.EqualTo(1));
        Assert.That(conductor.Plan.IntensityLevel, Is.EqualTo(3), "bar 1's cue reads the piece that plays bar 1");
        Assert.That(conductor.Scheduled(), Is.EqualTo(new Conductor(CadenceOnly(), Plan(3)).Scheduled()));
    }

    [Test]
    public void A_Piece_Removed_Before_It_Sounds_Gives_Its_First_Bar_To_The_Next()
    {
        var conductor = new Conductor(Lantern(), Plan(0), new[] { (1L, 3), (2L, 0) });
        Assert.That(conductor.Remove(Repertoire.LanternPrelude().Id), Is.EqualTo(1));
        Assert.That(conductor.CurrentId, Is.EqualTo(Repertoire.LanternCadence().Id));
        Assert.That(conductor.BarsBegun, Is.EqualTo(1));
        Assert.That(conductor.Plan.IntensityLevel, Is.EqualTo(3));
        Assert.That(conductor.Scheduled(), Is.EqualTo(new Conductor(CadenceOnly(), Plan(3)).Scheduled()));
    }

    [Test]
    public void Skips_Before_Any_Sound_Leave_The_Count_Where_It_Was()
    {
        var conductor = new Conductor(Lantern(), Plan(3));
        conductor.Skip();
        conductor.Skip();
        conductor.Skip();
        conductor.Skip();
        Assert.That(conductor.CurrentId, Is.EqualTo(Repertoire.LanternPrelude().Id));
        Assert.That(conductor.BarsBegun, Is.EqualTo(1));
        PreludeEnd(conductor);
        Assert.That(conductor.BarsBegun, Is.EqualTo(8));
        conductor.Mix(new float[1], 1, 1f);
        Assert.That(conductor.CurrentId, Is.EqualTo(Repertoire.LanternCadence().Id));
        Assert.That(conductor.BarsBegun, Is.EqualTo(9));
    }

    [Test]
    public void A_Piece_Skipped_After_One_Sample_Keeps_Its_First_Bar()
    {
        var conductor = new Conductor(Lantern(), Plan(0), new[] { (1L, 3), (2L, 0) });
        conductor.Mix(new float[1], 1, 1f);
        conductor.Skip();
        Assert.That(conductor.BarsBegun, Is.EqualTo(2));
        Assert.That(conductor.Plan.IntensityLevel, Is.EqualTo(0), "the cadence is bar 2");
    }

    [Test]
    public void A_Skip_On_A_Bar_Line_Hands_That_Bar_Across()
    {
        var conductor = new Conductor(Lantern(), Plan(0), new[] { (5L, 3) });
        Play(conductor, conductor.BarLines()[4], 4096);
        conductor.Skip();
        Assert.That(conductor.CurrentId, Is.EqualTo(Repertoire.LanternCadence().Id));
        Assert.That(conductor.BarsBegun, Is.EqualTo(5));
        Assert.That(conductor.Plan.IntensityLevel, Is.EqualTo(3));
    }

    [Test]
    public void A_Rejected_Piece_Does_Not_Take_The_First_Bar()
    {
        var rotation = new Rotation();
        rotation.Add(new Score { Id = "broken", Divisions = 0, BeatsPerBar = 1, TempoBpm = 60, Voices = Array.Empty<Voice>(), Notes = Array.Empty<ScoreNote>() });
        rotation.Add(Repertoire.LanternPrelude());
        var conductor = new Conductor(rotation, Plan(0), new[] { (1L, 3) });
        Assert.That(conductor.BarsBegun, Is.EqualTo(0));
        conductor.Mix(new float[1], 1, 1f);
        Assert.That(conductor.CurrentId, Is.EqualTo(Repertoire.LanternPrelude().Id));
        Assert.That(conductor.BarsBegun, Is.EqualTo(1));
        Assert.That(conductor.Plan.IntensityLevel, Is.EqualTo(3));
    }

    [Test]
    public void A_Change_After_The_First_Bar_Cue_Survives_A_Skip_Before_Any_Sound()
    {
        var conductor = new Conductor(Lantern(), Plan(0), new[] { (1L, 3) });
        conductor.SetIntensity(1);
        conductor.Skip();
        Assert.That(conductor.BarsBegun, Is.EqualTo(1));
        Assert.That(conductor.Plan.IntensityLevel, Is.EqualTo(1), "the host's change came after the cue");
        Assert.That(conductor.Scheduled(), Is.EqualTo(new Conductor(CadenceOnly(), Plan(1)).Scheduled()));
    }

    [Test]
    public void Cli_Change_Renders_And_Reports_Unreached_Bars()
    {
        string dir = Path.Combine(Path.GetTempPath(), "mondocanto-cue-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var stdout = new StringWriter();
            var stderr = new StringWriter();
            string path = Path.Combine(dir, "cue.wav");
            int code = Mondocanto.Cli.Program.Run(new[] { "render", "--out", path, "--rate", "8000", "--change", "5:0", "--change", "9:1" }, stdout, stderr);
            Assert.That(code, Is.EqualTo(0));
            Assert.That(File.Exists(path), Is.True);
            Assert.That(stderr.ToString(), Does.Contain("notice: --change 9:1: the render ends before bar 9"));
            Assert.That(stderr.ToString(), Does.Not.Contain("--change 5:0"));

            // A one-pass render with a cue ends where the joined prelude ends.
            var conductor = new Conductor(Lantern(), new PerformancePlan(1, 3, 40, 8000), new[] { (5L, 0) });
            long end = PreludeEnd(conductor);
            Assert.That(new FileInfo(path).Length, Is.EqualTo(44 + end * 2));

            // A file WAV cannot hold is refused before any rehearsal.
            Assert.Throws<IOException>(() => Mondocanto.Cli.Program.Run(new[] { "render", "--out", Path.Combine(dir, "huge.wav"), "--seconds", "100000", "--change", "5:0" }, stdout, stderr));
            Assert.That(File.Exists(Path.Combine(dir, "huge.wav")), Is.False);
            Assert.Throws<ArgumentException>(() => Mondocanto.Cli.Program.Run(new[] { "render", "--out", Path.Combine(dir, "a.wav"), "--change", "0:1" }, stdout, stderr));
            Assert.Throws<ArgumentException>(() => Mondocanto.Cli.Program.Run(new[] { "render", "--out", Path.Combine(dir, "b.wav"), "--change", "5" }, stdout, stderr));
            Assert.Throws<ArgumentException>(() => Mondocanto.Cli.Program.Run(new[] { "render", "--out", Path.Combine(dir, "c.wav"), "--change" }, stdout, stderr));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    private static Score OriginCut() => new Score
    {
        Id = "origincut",
        Divisions = 1,
        BeatsPerBar = 1,
        TempoBpm = 240,
        LengthTicks = 2,
        Voices = new[] { new Voice { Id = "v", Timbre = Timbre.Strings, EnterAtLevel = 2 } },
        Notes = new[] { new ScoreNote { Voice = 0, Pitch = 60, Start = 1, Duration = 1, Velocity = 80 } },
    };

    [Test]
    public void A_Host_Override_On_A_Handed_Bar_Survives_Repeated_Skips()
    {
        var rotation = new Rotation();
        var a = OneBarPerSample(); a.Id = "a";
        var b = OneBarPerSample(); b.Id = "b";
        var c = OneBarPerSample(); c.Id = "c";
        rotation.Add(a); rotation.Add(b); rotation.Add(c);
        var conductor = new Conductor(rotation, new PerformancePlan(1, 0, 0, 1), new[] { (1L, 3) });
        conductor.SetIntensity(1);
        conductor.Skip();
        Assert.That(conductor.CurrentId, Is.EqualTo("b"));
        Assert.That(conductor.Plan.IntensityLevel, Is.EqualTo(1));
        conductor.Skip();
        Assert.That(conductor.CurrentId, Is.EqualTo("c"));
        Assert.That(conductor.Plan.IntensityLevel, Is.EqualTo(1), "the host override stays on the handed-over bar until it plays");
    }

    [Test]
    public void A_Newer_Host_Change_Supersedes_The_Handed_Bar_Override()
    {
        var rotation = new Rotation();
        var a = OneBarPerSample(); a.Id = "a";
        var broken = new Score { Id = "broken", Divisions = 0, BeatsPerBar = 1, TempoBpm = 60, Voices = Array.Empty<Voice>(), Notes = Array.Empty<ScoreNote>() };
        var c = OneBarPerSample(); c.Id = "c";
        rotation.Add(a); rotation.Add(broken); rotation.Add(c);
        var conductor = new Conductor(rotation, new PerformancePlan(1, 0, 0, 1), new[] { (1L, 3) });
        conductor.SetIntensity(1);
        conductor.Skip();
        Assert.That(conductor.CurrentId, Is.EqualTo("broken"));
        conductor.SetIntensity(2);
        conductor.Skip();
        Assert.That(conductor.CurrentId, Is.EqualTo("c"));
        Assert.That(conductor.Plan.IntensityLevel, Is.EqualTo(2), "the newer host change wins over the saved override");
    }

    [Test]
    public void A_Skip_After_An_Origin_Cut_Does_Not_Mistake_The_Cue_For_A_Host_Change()
    {
        var rotation = new Rotation();
        rotation.Add(OriginCut());
        var next = OneBarPerSample(); next.Id = "next";
        rotation.Add(next);
        var conductor = new Conductor(rotation, new PerformancePlan(1, 2, 0, 1), new[] { (1L, 2), (2L, 0) });
        conductor.HoldAtPieceEnd = true;
        conductor.Mix(new float[1], 1, 1f);
        Assert.That(conductor.Position, Is.EqualTo(0));
        Assert.That(conductor.BarsBegun, Is.EqualTo(0), "the piece sounded nothing, so it begins no bar");
        conductor.HoldAtPieceEnd = false;
        conductor.Skip();
        Assert.That(conductor.CurrentId, Is.EqualTo("next"));
        Assert.That(conductor.BarsBegun, Is.EqualTo(1));
        Assert.That(conductor.Plan.IntensityLevel, Is.EqualTo(2), "bar 2's cut was a cue, not a host change");
    }

    [Test]
    public void An_Origin_Cut_Piece_Begins_No_Bar_On_Automatic_Advance()
    {
        var rotation = new Rotation();
        rotation.Add(OriginCut());
        var next = OneBarPerSample(); next.Id = "next";
        rotation.Add(next);
        var conductor = new Conductor(rotation, new PerformancePlan(1, 2, 0, 1), new[] { (1L, 2), (2L, 0) });
        // The first piece is cut to nothing at its origin, so it begins no bar: the next piece
        // takes bar 1, the same number a skip before any sound would hand it.
        conductor.Mix(new float[1], 1, 1f);
        Assert.That(conductor.CurrentId, Is.EqualTo("next"));
        Assert.That(conductor.BarsBegun, Is.EqualTo(1));
        Assert.That(conductor.Plan.IntensityLevel, Is.EqualTo(2));
    }

    [Test]
    public void A_Rotation_Of_Origin_Cut_Pieces_Does_Not_Spin()
    {
        var rotation = new Rotation();
        for (int i = 0; i < 3; i++) { var s = OriginCut(); s.Id = "oc" + i; rotation.Add(s); }
        var conductor = new Conductor(rotation, new PerformancePlan(1, 2, 0, 1), new[] { (1L, 2), (2L, 0) });
        // Every piece cuts to nothing at the origin: the no-progress guard ends the call in silence.
        conductor.Mix(new float[8], 1, 1f);
        Assert.That(conductor.Position, Is.EqualTo(0));
        Assert.That(conductor.BarsBegun, Is.EqualTo(0), "no candidate played, so no bar is begun");
        Assert.That(conductor.IssuesSeen(), Is.Empty);
    }

    [Test]
    public void A_Cue_On_A_Coincident_Bar_Does_Not_Erase_The_Host_Override()
    {
        var rotation = new Rotation();
        var a = OneBarPerSample(); a.Id = "a";
        rotation.Add(a);
        rotation.Add(OriginCut());
        var c = OneBarPerSample(); c.Id = "c";
        rotation.Add(c);
        var conductor = new Conductor(rotation, new PerformancePlan(1, 0, 0, 1), new[] { (1L, 2), (2L, 0) });
        conductor.SetIntensity(3);
        conductor.Skip();
        Assert.That(conductor.CurrentId, Is.EqualTo("origincut"));
        Assert.That(conductor.Plan.IntensityLevel, Is.EqualTo(3));
        conductor.Mix(new float[1], 1, 1f);
        Assert.That(conductor.CurrentId, Is.EqualTo("c"));
        Assert.That(conductor.Plan.IntensityLevel, Is.EqualTo(3), "the cue cut did not erase the host's level");
    }

    [Test]
    public void A_Host_Change_On_An_Origin_Cut_Piece_Survives_Its_Cue()
    {
        var rotation = new Rotation();
        rotation.Add(OriginCut());
        var next = OneBarPerSample(); next.Id = "next";
        rotation.Add(next);
        var conductor = new Conductor(rotation, new PerformancePlan(1, 2, 0, 1), new[] { (1L, 2), (2L, 0) });
        conductor.SetIntensity(3);
        conductor.Mix(new float[1], 1, 1f);
        Assert.That(conductor.CurrentId, Is.EqualTo("next"));
        Assert.That(conductor.Plan.IntensityLevel, Is.EqualTo(3), "the host's level survives the cue cut");
    }

    [Test]
    public void An_Override_Survives_Fallback_Silence()
    {
        var rotation = new Rotation();
        var p1 = PedalTooLong(60, 4, new[] { new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 4, Velocity = 80 } }); p1.Id = "p1";
        var p2 = PedalTooLong(60, 4, new[] { new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 4, Velocity = 80 } }); p2.Id = "p2";
        rotation.Add(p1); rotation.Add(p2);
        var conductor = new Conductor(rotation, new PerformancePlan(1, 0, 0, 1), new[] { (1L, 0) });
        conductor.SetIntensity(3);
        conductor.Skip();
        conductor.Mix(new float[4], 1, 1f);
        conductor.Mix(new float[4], 1, 1f);
        conductor.SetIntensity(2);
        conductor.Skip();
        Assert.That(conductor.Plan.IntensityLevel, Is.EqualTo(2), "the newer host request is honored after silence");
    }

    [Test]
    public void A_Rollback_On_An_Ending_Line_Hands_On_The_Carry_Level()
    {
        var rotation = new Rotation();
        rotation.Add(PedalTooLong(60, 5, new[] { new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 3, Velocity = 80 } }));
        var next = PedalTooLong(60, 5, new[] { new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 3, Velocity = 80 } });
        next.Id = "next";
        rotation.Add(next);
        var conductor = new Conductor(rotation, new PerformancePlan(1, 0, 0, 1), new[] { (2L, 3), (3L, 3) });
        conductor.Mix(new float[3], 1, 1f);
        conductor.SetIntensity(0);
        conductor.Mix(new float[1], 1, 1f);
        // The rollback ends the piece on its line, so the carry hands the pre-cue level (0) on.
        // The next piece takes bar 3's cue (3) and rejects it; its level falls back to the carry.
        Assert.That(conductor.Plan.IntensityLevel, Is.EqualTo(0), "the carry reverts to the pre-cue level");
    }

    [Test]
    public void The_Last_Cue_On_A_Recovery_Bar_Wins()
    {
        var rotation = new Rotation();
        rotation.Add(PedalTooLong(60, 5, new[] { new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 5, Velocity = 80 } }));
        var conductor = new Conductor(rotation, new PerformancePlan(1, 0, 0, 1), new[] { (2L, 3), (3L, 3), (3L, 1), (3L, 3) });
        conductor.Mix(new float[3], 1, 1f);
        conductor.SetIntensity(0);
        conductor.Mix(new float[1], 1, 1f);
        Assert.That(conductor.BarsBegun, Is.EqualTo(2), "the last cue restores the failed reading; bar 3 did not begin");
        Assert.That(conductor.Plan.IntensityLevel, Is.EqualTo(3));
    }

    [Test]
    public void A_Cue_That_Cancels_A_Recovery_Does_Not_Keep_Its_Bar()
    {
        var rotation = new Rotation();
        rotation.Add(PedalTooLong(60, 5, new[] { new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 5, Velocity = 80 } }));
        var conductor = new Conductor(rotation, new PerformancePlan(1, 0, 0, 1), new[] { (2L, 3), (3L, 3) });
        conductor.Mix(new float[3], 1, 1f);
        Assert.That(conductor.BarsBegun, Is.EqualTo(2));
        conductor.SetIntensity(0);
        conductor.Mix(new float[1], 1, 1f);
        Assert.That(conductor.BarsBegun, Is.EqualTo(2), "the cue restored the failed reading; its bar did not begin");
    }

    [Test]
    public void An_Origin_Cut_Carry_Hands_The_Level_Before_The_First_Bar_Cue()
    {
        var rotation = new Rotation();
        rotation.Add(OriginCut());
        var broken = new Score { Id = "broken", Divisions = 0, BeatsPerBar = 1, TempoBpm = 60, Voices = Array.Empty<Voice>(), Notes = Array.Empty<ScoreNote>() };
        rotation.Add(broken);
        var conductor = new Conductor(rotation, new PerformancePlan(1, 0, 0, 1), new[] { (1L, 2), (2L, 0) });
        conductor.HoldAtPieceEnd = true;
        conductor.Mix(new float[1], 1, 1f);
        conductor.HoldAtPieceEnd = false;
        conductor.Skip();
        Assert.That(conductor.CurrentId, Is.EqualTo("broken"));
        Assert.That(conductor.Plan.IntensityLevel, Is.EqualTo(0), "the carry is the level before the first bar's cue");
    }

    [Test]
    public void A_Host_Change_After_An_Ending_Line_Rollback_Is_Not_Undone()
    {
        var rotation = new Rotation();
        rotation.Add(PedalTooLong(60, 5, new[] { new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 3, Velocity = 80 } }));
        var next = OneBarPerSample(); next.Id = "next";
        rotation.Add(next);
        var conductor = new Conductor(rotation, new PerformancePlan(1, 0, 0, 1), new[] { (2L, 3), (3L, 3) });
        conductor.HoldAtPieceEnd = true;
        conductor.Mix(new float[3], 1, 1f);
        conductor.SetIntensity(0);
        conductor.Mix(new float[1], 1, 1f);
        conductor.SetIntensity(0);
        conductor.Mix(new float[4], 1, 1f);
        Assert.That(conductor.Plan.IntensityLevel, Is.EqualTo(0), "the host's change is not undone by a replayed cue");
    }
}

public class PageClockTests
{
    // The per-tick clock as it stood in v0.7.0: the reference the batched clock must match exactly.
    private static PageTime[]? PerTick(Score score, List<long> ticks, out long denom)
    {
        denom = 1;
        var times = new PageTime[ticks.Count];
        if (ticks.Count == 0) return times;
        TempoMark[] tempos = score.TempoMarks ?? Array.Empty<TempoMark>();
        try
        {
            denom = checked((long)score.TempoBpm * score.Divisions * 1000L);
            long micros = 0, remainder = 0, inexact = 0;
            int next = 0;
            for (long tick = 0; next < ticks.Count; tick++)
            {
                if (tick == ticks[next]) times[next++] = new PageTime { Inexact = inexact, Micros = micros, Remainder = remainder };
                if (next >= ticks.Count) break;
                int tempo = Performer.TempoPerMilleAt(tempos, tick);
                long numer;
                if (tempo == 1000) numer = checked(PageClock.MicrosPerSecond * 60L * 1000L);
                else
                {
                    System.Numerics.BigInteger lost;
                    numer = (long)System.Numerics.BigInteger.DivRem((System.Numerics.BigInteger)PageClock.MicrosPerSecond * 60L * 1000L * 1000L, tempo, out lost);
                    if (!lost.IsZero) inexact++;
                }
                remainder = checked(remainder + numer);
                micros = checked(micros + remainder / denom);
                remainder %= denom;
            }
        }
        catch (OverflowException)
        {
            return null;
        }
        return times;
    }

    private static void Same(Score score, List<long> ticks)
    {
        PageTime[]? expected = PerTick(score, ticks, out long expectedDenom);
        PageTime[]? actual = PageClock.Times(score, ticks, out long actualDenom);
        Assert.That(actualDenom, Is.EqualTo(expectedDenom));
        if (expected == null)
        {
            Assert.That(actual, Is.Null);
            return;
        }
        Assert.That(actual, Is.Not.Null);
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.That(actual![i].Micros, Is.EqualTo(expected[i].Micros), "micros at tick " + ticks[i]);
            Assert.That(actual[i].Remainder, Is.EqualTo(expected[i].Remainder), "remainder at tick " + ticks[i]);
            Assert.That(actual[i].Inexact, Is.EqualTo(expected[i].Inexact), "inexact at tick " + ticks[i]);
        }
    }

    [Test]
    public void Steady_Spans_Match_The_Per_Tick_Clock()
    {
        var score = new Score
        {
            TempoBpm = 97, Divisions = 7,
            TempoMarks = new[]
            {
                new TempoMark { Start = 10, End = 400, FromPerMille = 1003, ToPerMille = 1003 },
                new TempoMark { Start = 50, End = 90, FromPerMille = 700, ToPerMille = 1300 },
                new TempoMark { Start = 50, End = 120, FromPerMille = 333, ToPerMille = 333 },
                new TempoMark { Start = 600, End = 601, FromPerMille = 999, ToPerMille = 1 },
            },
        };
        Same(score, new List<long> { 0, 1, 9, 10, 11, 49, 50, 89, 90, 119, 120, 399, 400, 600, 601, 5000 });
        Same(score, new List<long> { 7000 });
    }

    [Test]
    public void Overflow_Is_Reported_Where_The_Per_Tick_Clock_Reports_It()
    {
        // The share at tempo 1 per mille plus a remainder below denom passes 64 bits: the per-tick
        // clock returns null at tick 153723, and the batched one must too.
        var score = new Score
        {
            TempoBpm = 2147483647, Divisions = 4294967,
            TempoMarks = new[] { new TempoMark { Start = 0, End = 1000000, FromPerMille = 1, ToPerMille = 1 } },
        };
        Assert.That(PerTick(score, new List<long> { 153723 }, out _), Is.Null);
        Same(score, new List<long> { 153723 });
        Same(score, new List<long> { 153722 });
        Same(score, new List<long> { 1, 100, 153000 });

        var slow = new Score { TempoBpm = 1, Divisions = 1, TempoMarks = new[] { new TempoMark { Start = 0, End = long.MaxValue, FromPerMille = 1, ToPerMille = 1 } } };
        Assert.That(PageClock.Times(slow, new List<long> { long.MaxValue - 1 }, out _), Is.Null);
    }

    [Test]
    public void Unvalidated_Marks_Match_The_Per_Tick_Clock()
    {
        // A steady mark from far before tick 0: its ramp formula overflows at tick 1, so both clocks return null.
        var early = new Score { TempoBpm = 1, Divisions = 1, TempoMarks = new[] { new TempoMark { Start = -long.MaxValue, End = 2 } } };
        Assert.That(PerTick(early, new List<long> { 2 }, out _), Is.Null);
        Same(early, new List<long> { 2 });
        // Null and reversed marks.
        var odd = new Score
        {
            TempoBpm = 120, Divisions = 4,
            TempoMarks = new[]
            {
                null!,
                new TempoMark { Start = 30, End = 10, FromPerMille = 500, ToPerMille = 500 },
                new TempoMark { Start = 20, End = 40, FromPerMille = 1250, ToPerMille = 1250 },
            },
        };
        Same(odd, new List<long> { 5, 10, 25, 30, 41, 90 });
        // Negative tempos and denominators take the unchanged per-tick step.
        Same(new Score { TempoBpm = -3, Divisions = 4 }, new List<long> { 7 });
        Same(new Score { TempoBpm = 60, Divisions = 4, TempoMarks = new[] { new TempoMark { Start = 0, End = 5, FromPerMille = -7, ToPerMille = -7 } } }, new List<long> { 3, 9 });
    }

    [Test]
    public void A_Steady_Clock_Reaches_The_Last_Ticks_Exactly()
    {
        // 999 per mille truncates every share. The closed form is the per-tick sum the old loop
        // could never finish: micros and remainder of t * share / denom, and every tick inexact.
        var score = new Score
        {
            TempoBpm = 2000000, Divisions = 1000000,
            TempoMarks = new[] { new TempoMark { Start = 0, End = long.MaxValue, FromPerMille = 999, ToPerMille = 999 } },
        };
        var ticks = new List<long> { long.MaxValue - 1, long.MaxValue };
        PageTime[]? times = PageClock.Times(score, ticks, out long denom);
        Assert.That(times, Is.Not.Null);
        System.Numerics.BigInteger share = (System.Numerics.BigInteger)PageClock.MicrosPerSecond * 60L * 1000L * 1000L / 999;
        System.Numerics.BigInteger first = share * (long.MaxValue - 1);
        Assert.That((System.Numerics.BigInteger)times![0].Micros, Is.EqualTo(first / denom));
        Assert.That((System.Numerics.BigInteger)times[0].Remainder, Is.EqualTo(first % denom));
        Assert.That(times[0].Inexact, Is.EqualTo(long.MaxValue - 1));
        // The step into the last tick starts inside the mark, so it is rounded too.
        Assert.That(times[1].Inexact, Is.EqualTo(long.MaxValue));
        System.Numerics.BigInteger last = first + share;
        Assert.That((System.Numerics.BigInteger)times[1].Micros, Is.EqualTo(last / denom));
        Assert.That((System.Numerics.BigInteger)times[1].Remainder, Is.EqualTo(last % denom));
    }

    [Test]
    public void Random_Scores_Match_The_Per_Tick_Clock()
    {
        var rng = new MusicRng(20261206, "page-clock");
        for (int round = 0; round < 300; round++)
        {
            int marks = rng.NextInt(5);
            var tempos = new TempoMark[marks];
            for (int m = 0; m < marks; m++)
            {
                long start = rng.NextInt(300);
                int from = 1 + rng.NextInt(3000);
                tempos[m] = new TempoMark
                {
                    Start = start,
                    End = start + 1 + rng.NextInt(300),
                    FromPerMille = from,
                    ToPerMille = rng.NextInt(2) == 0 ? from : 1 + rng.NextInt(3000),
                };
            }
            var score = new Score { TempoBpm = 1 + rng.NextInt(400), Divisions = 1 + rng.NextInt(960), TempoMarks = tempos };
            var ticks = new List<long>();
            long tick = rng.NextInt(5);
            int count = 1 + rng.NextInt(12);
            for (int i = 0; i < count; i++)
            {
                ticks.Add(tick);
                tick += 1 + rng.NextInt(120);
            }
            Same(score, ticks);
        }
    }
}
