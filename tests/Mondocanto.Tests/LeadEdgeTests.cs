// Copyright 2026 🪿 MAXIMUM GOOSE LABORATORY
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using Mondocanto;

namespace Mondocanto.Tests;

/// <summary>
/// The lead edge at a shared breath entrance: when the entrance waits out a held release plus the
/// lift, the whole onset re-times so the melody still leads. Lower-priority struck voices at the
/// onset move with it (their lead spacing preserved) and piano damping is re-settled at the moved
/// attacks; a lower-priority breathing voice waits with its whole pending spacing. Higher-priority
/// voices and notes that already sounded never move.
/// </summary>
public class LeadEdgeTests
{
    // 300 bpm, four ticks per quarter, 10 kHz: one tick is 500 samples, the bar (16 ticks) 8000.
    // The bell (priority 10) tops the onset, so the strings melody (priority 1) enters nine ranks
    // down — late enough that its breath-cut predecessor still releases at the bar and the entrance
    // must wait it out. At level 3 the response is 649: the lead is 129 samples a rank.
    private const int LeadAtLevel3 = 129;

    private static Score EntranceScore(bool withHeldPiano, bool withHorn)
    {
        var voices = new List<Voice>
        {
            new Voice { Id = "strings", Timbre = Timbre.Strings, Priority = 1 },
            new Voice { Id = "piano", Timbre = Timbre.Piano, Priority = 0 },
            new Voice { Id = "bell", Timbre = Timbre.Bell, Priority = 10 },
        };
        var notes = new List<ScoreNote>
        {
            new ScoreNote { Voice = 0, Pitch = 62, Start = 12, Duration = 8, Velocity = 80 },   // 0 held
            new ScoreNote { Voice = 0, Pitch = 69, Start = 16, Duration = 4, Velocity = 80 },   // 1 entrance
            new ScoreNote { Voice = 1, Pitch = 60, Start = 16, Duration = 1, Velocity = 80 },   // 2 restrike
            new ScoreNote { Voice = 2, Pitch = 84, Start = 16, Duration = 1, Velocity = 80 },   // 3 bell
        };
        if (withHeldPiano)
            notes.Add(new ScoreNote { Voice = 1, Pitch = 60, Start = 12, Duration = 8, Velocity = 80 }); // 4
        if (withHorn)
        {
            voices.Add(new Voice { Id = "horn", Timbre = Timbre.Horn, Priority = 0 });
            notes.Add(new ScoreNote { Voice = 3, Pitch = 57, Start = 16, Duration = 2, Velocity = 80 }); // 5
            notes.Add(new ScoreNote { Voice = 3, Pitch = 57, Start = 20, Duration = 2, Velocity = 80 }); // 6
        }
        return new Score
        {
            Id = "lead-edge",
            Divisions = 4,
            BeatsPerBar = 4,
            TempoBpm = 300,
            LengthTicks = 32,
            Voices = voices.ToArray(),
            Phrases = new[] { new PhraseMark { Start = 16, End = 32 } },
            Notes = notes.ToArray(),
        };
    }

    private static Conductor Joined(Score score)
    {
        var rotation = new Rotation();
        rotation.Add(score);
        var conductor = new Conductor(rotation, new PerformancePlan(1, 0, 100, 10000) { Gestures = HouseGestures.Breath | HouseGestures.Lead });
        conductor.Mix(new float[100], 1, 1f);
        conductor.SetIntensity(3);
        conductor.Mix(new float[7901], 1, 1f);
        return conductor;
    }

    private static ScheduledNote Find(Conductor conductor, int index)
    {
        foreach (ScheduledNote note in conductor.Scheduled())
            if (note.Index == index) return note;
        Assert.Fail("missing scheduled note " + index);
        return default;
    }

    [Test]
    public void The_Delayed_Entrance_Carries_The_Lower_Struck_Voice_With_Its_Lead()
    {
        Conductor conductor = Joined(EntranceScore(false, false));
        ScheduledNote held = Find(conductor, 0);
        ScheduledNote entrance = Find(conductor, 1);
        ScheduledNote piano = Find(conductor, 2);
        // The entrance waits out the held release plus the lift, past its fresh reading (9161).
        Assert.That(entrance.StartSample, Is.GreaterThan(9161));
        Assert.That(held.EndSample, Is.LessThanOrEqualTo(entrance.StartSample));
        // The piano shared the onset one rank below the melody: it moves with the entrance, keeping
        // its lead, instead of speaking first at its fresh attack (9290).
        Assert.That(piano.StartSample, Is.EqualTo(entrance.StartSample + LeadAtLevel3), "the melody still leads the struck voice");
        Assert.That(piano.StartSample, Is.GreaterThan(9290), "the struck voice waited, not spoke first");
    }

    [Test]
    public void A_Moved_Restrike_Damps_At_Its_New_Attack()
    {
        Conductor conductor = Joined(EntranceScore(true, false));
        ScheduledNote heldPiano = Find(conductor, 4);
        ScheduledNote restrike = Find(conductor, 2);
        Assert.That(restrike.StartSample, Is.GreaterThan(9290), "the restrike moved with the entrance");
        Assert.That(heldPiano.EndSample, Is.EqualTo(restrike.StartSample), "damping re-settled at the moved restrike");
    }

    [Test]
    public void A_Higher_Priority_Voice_Keeps_Its_Attack()
    {
        Conductor conductor = Joined(EntranceScore(false, false));
        ScheduledNote bell = Find(conductor, 3);
        Assert.That(bell.StartSample, Is.EqualTo(8000), "the bell outranks the melody and speaks on the written attack");
    }

    [Test]
    public void A_Lower_Breathing_Voice_Waits_With_Its_Whole_Spacing()
    {
        Conductor conductor = Joined(EntranceScore(false, true));
        ScheduledNote entrance = Find(conductor, 1);
        ScheduledNote hornFirst = Find(conductor, 4);
        ScheduledNote hornLater = Find(conductor, 5);
        Assert.That(hornFirst.StartSample, Is.EqualTo(entrance.StartSample + LeadAtLevel3), "the horn waits behind the melody with its lead");
        // The horn's later note (fresh 10000, no lead at its own onset) moves with it: the spacing
        // from its fresh entrance (9290) is preserved.
        Assert.That(hornLater.StartSample - hornFirst.StartSample, Is.EqualTo(10000 - 9290), "the breathing spacing is preserved");
        Assert.That(hornLater.StartSample, Is.GreaterThan(10000), "the later note waited too");
    }

    [Test]
    public void A_Moved_Struck_Follower_Still_Damps_And_Is_Damped()
    {
        // Finding 5 probe: the entrance piano (key 60) shares its key with a note one beat later
        // (tick 20) that does NOT move. At level 100 the response is tiny, so the entrance wait
        // outlasts that beat and the moved entrance attacks AFTER the later strike. Damping must
        // stay consistent: the later strike is damped at the moved attack; the moved entrance (now
        // the latest strike) rings to its own end.
        var score = EntranceScore(false, false);
        var notes = new List<ScoreNote>(score.Notes)
        {
            new ScoreNote { Voice = 1, Pitch = 60, Start = 17, Duration = 4, Velocity = 80 },   // 4 later strike
        };
        score.Notes = notes.ToArray();
        var rotation = new Rotation();
        rotation.Add(score);
        var conductor = new Conductor(rotation, new PerformancePlan(1, 0, 100, 10000) { Gestures = HouseGestures.Breath | HouseGestures.Lead });
        conductor.Mix(new float[100], 1, 1f);
        conductor.SetIntensity(100);
        conductor.Mix(new float[7901], 1, 1f);
        ScheduledNote entrance = Find(conductor, 2);
        ScheduledNote later = Find(conductor, 4);
        Assert.That(entrance.StartSample, Is.GreaterThan(later.StartSample), "the wait outlasts the beat");
        Assert.That(later.EndSample, Is.EqualTo(entrance.StartSample), "the later strike is damped at the moved attack");
        Assert.That(entrance.EndSample, Is.EqualTo(entrance.UndampedEndSample), "the moved entrance rings to its own end");
    }

    [Test]
    public void Extending_A_Held_Piano_Keeps_The_Release_Continuous()
    {
        // Finding 6 probe: a held piano the join never spliced (its end was unchanged at the join),
        // damped just past the bar inside its 15 ms fade. The breath moves its restrike later, so
        // ResettleDamping extends the held end. The envelope must continue from the level it had at
        // the bar, not step back toward full (a click).
        long barAt = 8000;
        var held = new ScheduledNote
        {
            Index = 0, Voice = 0, Pitch = 60, Velocity = 100, Timbre = Timbre.Piano, Tick = 12,
            StartSample = 6000, EndSample = 8100, DecayEndSample = 10000, UndampedEndSample = 10000,
        };
        var restrike = new ScheduledNote
        {
            Index = 1, Voice = 0, Pitch = 60, Velocity = 100, Timbre = Timbre.Piano, Tick = 16,
            StartSample = 9500, EndSample = 10500, DecayEndSample = 10500, UndampedEndSample = 10500,
        };
        var before = new[] { held };
        var kept = new List<ScheduledNote> { held, restrike };
        var made = new Realization { Notes = Array.Empty<RealizedNote>(), BarSamples = new long[] { 0, barAt }, LengthSamples = 10500 };
        double levelAtBar = Synth.ReleaseAt(held, 10000, barAt);
        Conductor.ResettleDamping(kept, before, made, 0, barAt, 16, 10000);
        Assert.That(kept[0].EndSample, Is.EqualTo(9500), "the held key rings on to the moved restrike");
        // The release multiplier at the bar must continue from the level the already-mixed pre-bar
        // samples had, not recompute over the longer duration and step back toward full.
        double levelAfter = Synth.ReleaseAt(kept[0], 10000, barAt);
        Assert.That(levelAfter, Is.EqualTo(levelAtBar).Within(0.02),
            $"the extension must continue the release (before {levelAtBar:F3}, after {levelAfter:F3})");
    }

    [Test]
    public void A_Follower_Past_64_Bit_Time_Is_A_Failure()
    {
        long barAt = long.MaxValue - 9100;
        var phrases = new[] { new PhraseMark { Start = 0, End = 16 }, new PhraseMark { Start = 16, End = 32 } };
        var voices = new[]
        {
            new Voice { Id = "strings", Timbre = Timbre.Strings, Priority = 1 },
            new Voice { Id = "piano", Timbre = Timbre.Piano, Priority = 0 },
        };
        var before = new[]
        {
            new ScheduledNote { Index = 0, Voice = 0, Pitch = 62, Timbre = Timbre.Strings, Tick = 0, StartSample = barAt - 500, EndSample = long.MaxValue - 9000, DecayEndSample = long.MaxValue - 9000, UndampedEndSample = long.MaxValue - 9000 },
        };
        var kept = new List<ScheduledNote>
        {
            before[0],
            new ScheduledNote { Index = 1, Voice = 0, Pitch = 62, Timbre = Timbre.Strings, Tick = 16, StartSample = barAt, EndSample = barAt + 2000, DecayEndSample = barAt + 2000, UndampedEndSample = barAt + 2000 },
            new ScheduledNote { Index = 2, Voice = 1, Pitch = 60, Timbre = Timbre.Piano, Tick = 16, StartSample = barAt + 129, EndSample = long.MaxValue - 100, DecayEndSample = long.MaxValue - 100, UndampedEndSample = long.MaxValue - 100 },
        };
        var plan = new PerformancePlan(1, 0, 100, 10000) { Gestures = HouseGestures.Breath };
        Assert.That(Performer.BreatheJoined(kept, phrases, voices, plan, 1000, barAt, before), Is.False);
    }
}