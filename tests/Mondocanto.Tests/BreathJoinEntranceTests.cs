// Copyright 2026 🪿 MAXIMUM GOOSE LABORATORY
// SPDX-License-Identifier: Apache-2.0

using Mondocanto;

namespace Mondocanto.Tests;

/// <summary>
/// A voice that enters partway through a phrase at a bar-line join must still speak with the
/// breath swell (bow bite / breath bloom), not only the lift. The fresh reading puts the swell
/// on the voice's first onset inside the phrase; when that onset is before the join bar and the
/// voice was not playing before it, the join drops the onset and the surviving mid-phrase entrance
/// carries no swell. BreatheJoined re-derives the entrance on the joined schedule, so it must give
/// the swell there too. Written and inferred phrases alike.
/// </summary>
public class BreathJoinEntranceTests
{
    private static ScheduledNote Find(Conductor conductor, int index)
    {
        foreach (ScheduledNote note in conductor.Scheduled())
            if (note.Index == index) return note;
        Assert.Fail("missing note " + index);
        return default;
    }

    [Test]
    public void A_MidPhrase_Entrance_At_A_Join_Breathes_Direct()
    {
        // 60 bpm, div 1, 1 kHz: a tick is 1000 samples, the bar (4 ticks) 4000. P0=[0,4), P1=[4,8).
        // A strings note sounded in P0 before the bar and is held over it (end 5500). The voice's
        // tick-5 entrance is mid-P1: a new phrase for it, so the entrance waits out the held release
        // plus the 90-sample lift (5590) and must carry the swell.
        long barAt = 4000;
        var phrases = new[] { new PhraseMark { Start = 0, End = 4 }, new PhraseMark { Start = 4, End = 8 } };
        var held = new ScheduledNote { Index = 0, Voice = 0, Pitch = 62, Timbre = Timbre.Strings, Tick = 1, StartSample = 1000, EndSample = 5500, DecayEndSample = 5500, UndampedEndSample = 5500, BowEndSample = 5500 };
        var entrance = new ScheduledNote { Index = 1, Voice = 0, Pitch = 64, Timbre = Timbre.Strings, Tick = 5, StartSample = 5000, EndSample = 6000, DecayEndSample = 6000, UndampedEndSample = 6000, BowEndSample = 6000, BreathPerMille = 0 };
        var before = new[] { held };
        var kept = new List<ScheduledNote> { held, entrance };
        var plan = new PerformancePlan(1, 0, 100, 1000) { Gestures = HouseGestures.Breath };
        var voices = new[] { new Voice { Id = "strings", Timbre = Timbre.Strings } };
        Assert.That(Performer.BreatheJoined(kept, phrases, voices, plan, 1000, barAt, before), Is.True);
        Assert.That(kept[1].StartSample, Is.EqualTo(5590), "the entrance waits out the held release plus the lift");
        Assert.That(kept[1].BreathPerMille, Is.GreaterThan(0), "the mid-phrase entrance speaks with the breath swell");
    }

    [Test]
    public void A_Level_Join_Entering_Voice_MidPhrase_Breathes_Written()
    {
        // The strings enter at level 1. Their first written note (tick 2) is before the join bar
        // (tick 4) and inside the phrase P[0,8); the old level-0 reading never played it, so the join
        // drops it. The surviving tick-5 entrance is mid-phrase and must still breathe.
        var score = new Score
        {
            Id = "enter-midphrase-written",
            Divisions = 1,
            BeatsPerBar = 4,
            TempoBpm = 60,
            LengthTicks = 8,
            Voices = new[]
            {
                new Voice { Id = "pno", Timbre = Timbre.Piano },
                new Voice { Id = "str", Timbre = Timbre.Strings, EnterAtLevel = 1 },
            },
            Phrases = new[] { new PhraseMark { Start = 0, End = 8 } },
            Notes = new[]
            {
                new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 8, Velocity = 80 },
                new ScoreNote { Voice = 1, Pitch = 62, Start = 2, Duration = 1, Velocity = 80 },
                new ScoreNote { Voice = 1, Pitch = 64, Start = 5, Duration = 2, Velocity = 80 },
            },
        };
        var rotation = new Rotation();
        rotation.Add(score);
        var conductor = new Conductor(rotation, new PerformancePlan(1, 0, 100, 1000));
        conductor.Mix(new float[100], 1, 1f);
        conductor.SetIntensity(1);
        conductor.Mix(new float[3901], 1, 1f);   // 0->1 at the tick-4 bar
        Assert.That(Find(conductor, 2).BreathPerMille, Is.GreaterThan(0), "the entering voice's mid-phrase entrance breathes");
    }

    [Test]
    public void A_Level_Join_Entering_Voice_MidPhrase_Breathes_Inferred()
    {
        // No written phrase marks: the performer infers one phrase over the two-bar span. The strings
        // enter at level 1; their first note (tick 2) is before the join bar (tick 4) and inside the
        // inferred phrase, so the join drops it. The surviving tick-5 entrance is mid-phrase and must
        // still breathe.
        var score = new Score
        {
            Id = "enter-midphrase-inferred",
            Divisions = 1,
            BeatsPerBar = 4,
            TempoBpm = 60,
            LengthTicks = 8,
            Voices = new[]
            {
                new Voice { Id = "pno", Timbre = Timbre.Piano },
                new Voice { Id = "str", Timbre = Timbre.Strings, EnterAtLevel = 1 },
            },
            Notes = new[]
            {
                new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 8, Velocity = 80 },
                new ScoreNote { Voice = 1, Pitch = 62, Start = 2, Duration = 1, Velocity = 80 },
                new ScoreNote { Voice = 1, Pitch = 64, Start = 5, Duration = 2, Velocity = 80 },
            },
        };
        var rotation = new Rotation();
        rotation.Add(score);
        var conductor = new Conductor(rotation, new PerformancePlan(1, 0, 100, 1000));
        conductor.Mix(new float[100], 1, 1f);
        conductor.SetIntensity(1);
        conductor.Mix(new float[3901], 1, 1f);   // 0->1 at the tick-4 bar
        Assert.That(Find(conductor, 2).BreathPerMille, Is.GreaterThan(0), "the entering voice's mid-inferred-phrase entrance breathes");
    }
}
