// Copyright 2026 🪿 MAXIMUM GOOSE LABORATORY
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using Mondocanto;

namespace Mondocanto.Tests;

/// <summary>
/// One bow's carry: the opt-in BowCarry gesture. A slur longer than one bow can sound changes
/// bow — mid-note as a brief dip and re-grip when the bow runs out inside a note, at the note
/// boundary with the reversal interval when it runs out before an attack. The gesture is not in
/// All, so the shipped renders never see it; expression 0 is the page.
/// </summary>
public class BowCarryTests
{
    // 300 bpm, four ticks per quarter, 10 kHz: one tick is 500 samples (50 ms). The 8 s carry is
    // 80000 samples (160 ticks); the 120 ms bow change is 1200 samples at expression 100.
    private const long Carry = 80000;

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

    private static ScheduledNote Find(Conductor conductor, int index)
    {
        foreach (ScheduledNote note in conductor.Scheduled())
            if (note.Index == index) return note;
        Assert.Fail("missing scheduled note " + index);
        return default;
    }

    [Test]
    public void BowCarry_Is_Opt_In_And_Expression_Zero_Is_The_Page()
    {
        Assert.That(HouseGestures.All & HouseGestures.BowCarry, Is.EqualTo(HouseGestures.None),
            "BowCarry must not be in All: the shipped renders never see it");
        Score study = Strings(At(62, 0, 400, Articulation.Legato));
        Realization page = Play(study, Plan(0, HouseGestures.None));
        Realization zero = Play(study, Plan(0, HouseGestures.All | HouseGestures.BowCarry));
        Assert.That(zero.Notes.Length, Is.EqualTo(page.Notes.Length));
        for (int i = 0; i < page.Notes.Length; i++)
        {
            Assert.That(zero.Notes[i].StartSample, Is.EqualTo(page.Notes[i].StartSample));
            Assert.That(zero.Notes[i].EndSample, Is.EqualTo(page.Notes[i].EndSample));
            Assert.That(zero.Notes[i].BowChanges, Is.Null);
        }
        // The shipped prelude's long slur raises nothing under the default gesture set.
        Realization prelude = Play(Repertoire.LanternPrelude(), Plan(100, HouseGestures.All, level: 3));
        foreach (RealizedNote note in prelude.Notes)
            Assert.That(note.BowChanges, Is.Null, "note " + note.Index);
    }

    [Test]
    public void A_Slur_Within_One_Bow_Is_Untouched()
    {
        // Four seconds of contiguous legato: one bow carries it, no change, no dip.
        Score score = Strings(At(62, 0, 40, Articulation.Legato), At(64, 40, 40, Articulation.Legato));
        Realization made = Play(score, Plan(100, HouseGestures.BowCarry));
        Realization none = Play(score, Plan(100, HouseGestures.None));
        Assert.That(made.Notes.Length, Is.EqualTo(none.Notes.Length));
        for (int i = 0; i < made.Notes.Length; i++)
        {
            Assert.That(made.Notes[i].StartSample, Is.EqualTo(none.Notes[i].StartSample));
            Assert.That(made.Notes[i].EndSample, Is.EqualTo(none.Notes[i].EndSample));
            Assert.That(made.Notes[i].BowChanges, Is.Null);
        }
    }

    [Test]
    public void A_Long_Note_Changes_Bow_Mid_Note_With_A_Dip()
    {
        // Ten seconds on one bow: the bow runs out at 8 s, inside the note. The attack and end
        // stay as written; the change is a dip at 80000, not a late attack.
        Score score = Strings(At(62, 0, 200, Articulation.Legato));
        Realization made = Play(score, Plan(100, HouseGestures.BowCarry));
        RealizedNote note = Written(made, 0);
        Assert.That(note.StartSample, Is.EqualTo(0));
        Assert.That(note.EndSample, Is.EqualTo(100000));
        Assert.That(note.BowChanges, Is.EqualTo(new[] { Carry }));
    }

    [Test]
    public void A_Very_Long_Note_Changes_Bow_Repeatedly()
    {
        // Twenty seconds: the bow changes at 8 s and 16 s, each measured from the last change.
        Score score = Strings(At(62, 0, 400, Articulation.Legato));
        Realization made = Play(score, Plan(100, HouseGestures.BowCarry));
        Assert.That(Written(made, 0).BowChanges, Is.EqualTo(new[] { Carry, 2 * Carry }));
    }

    [Test]
    public void The_Bow_Restarts_At_A_Note_Boundary()
    {
        // The first note ends exactly at the carry (no mid-note dip: the bow reaches the boundary
        // still on the string). The next slurred note starts a fresh bow there, so its own carry
        // runs from 80000 and dips at 160000 — not at the old bow's 80000, which is its attack.
        Score score = Strings(At(62, 0, 160, Articulation.Legato), At(64, 160, 200, Articulation.Legato));
        Realization made = Play(score, Plan(100, HouseGestures.BowCarry));
        Assert.That(Written(made, 0).BowChanges, Is.Null);
        RealizedNote second = Written(made, 1);
        Assert.That(second.StartSample, Is.EqualTo(Carry), "a boundary change after a long note needs no reversal wait");
        Assert.That(second.BowChanges, Is.EqualTo(new[] { 2 * Carry }));
    }

    [Test]
    public void A_Boundary_Change_The_Bow_Cannot_Manage_Arrives_Late()
    {
        // The bow runs out exactly at the third note's attack (80000), and the short note before
        // it attacked only 500 samples earlier: the new bow must wait the 1200-sample reversal
        // from that attack, landing at 80700. The lateness carries into the next slurred note.
        Score score = Strings(
            At(62, 0, 159, Articulation.Legato),
            At(64, 159, 1, Articulation.Legato),
            At(65, 160, 4, Articulation.Legato),
            At(67, 164, 4, Articulation.Legato));
        Realization made = Play(score, Plan(100, HouseGestures.BowCarry));
        RealizedNote third = Written(made, 2);
        RealizedNote fourth = Written(made, 3);
        Assert.That(third.StartSample, Is.EqualTo(Carry + 700), "the boundary change waits the reversal from the last attack");
        Assert.That(fourth.StartSample, Is.EqualTo(164 * 500 + 700), "the lateness carries into the slur");
    }

    [Test]
    public void The_Dip_Sounds_As_A_Brief_Notch_And_Recovers()
    {
        var note = new ScheduledNote
        {
            Index = 0, Voice = 0, Pitch = 62, Velocity = 80, Timbre = Timbre.Strings,
            StartSample = 0, EndSample = 100000, DecayEndSample = 100000,
            BowChanges = new[] { Carry },
        };
        var dst = new float[100000];
        Synth.Add(note, 10000, 0, dst.Length, dst, 0);
        double sustain = Rms(dst, 70000, 9000);
        double notch = Rms(dst, 80030, 80);
        double recovered = Rms(dst, 81000, 9000);
        Assert.That(notch, Is.LessThan(sustain * 0.7), "the bow change dips the tone");
        Assert.That(recovered, Is.GreaterThan(sustain * 0.9), "the re-grip recovers to full");
        // Without the change the same note renders exactly as the page.
        var plain = note;
        plain.BowChanges = null;
        var page = new float[100000];
        Synth.Add(plain, 10000, 0, page.Length, page, 0);
        var page2 = new float[100000];
        Synth.Add(Timbre.Strings, 62, 80, 0, 100000, 10000, 0, page2.Length, page2, 0);
        Assert.That(page, Is.EqualTo(page2));
        Assert.That(dst, Is.Not.EqualTo(page));
    }

    [Test]
    public void The_Dip_Is_Chunk_Independent_And_Sound_Agnostic()
    {
        var note = new ScheduledNote
        {
            Index = 0, Voice = 0, Pitch = 62, Velocity = 80, Timbre = Timbre.Strings,
            StartSample = 0, EndSample = 100000, DecayEndSample = 100000,
            BowChanges = new[] { Carry },
        };
        foreach (Sound sound in new[] { Sound.House, Sound.Rich })
        {
            var whole = new float[100000];
            Synth.Add(note, 10000, 0, whole.Length, whole, 0, sound);
            var chunked = new float[100000];
            for (int at = 0; at < whole.Length; at += 97)
            {
                int n = Math.Min(97, whole.Length - at);
                Synth.Add(note, 10000, at, n, chunked, at, sound);
            }
            Assert.That(chunked, Is.EqualTo(whole), sound.ToString());
            double sustain = Rms(whole, 70000, 9000);
            double notch = Rms(whole, 80030, 80);
            Assert.That(notch, Is.LessThan(sustain * 0.7), sound + " must carry the dip");
        }
    }

    [Test]
    public void A_Join_Recomputes_The_Dips_From_The_Sounded_Bow()
    {
        // Two ten-second slurred notes; the bar is 8000 samples. A change at bar 7 (56000) holds
        // note 0 (its dip at 80000 still pending) and re-reads note 1. The bow start the join
        // seeds must be the scheduled dip (80000), so note 1 dips at 160000 — not at its own
        // attack plus a fresh carry, and not twice at 80000.
        Score score = Strings(At(62, 0, 200, Articulation.Legato), At(64, 200, 200, Articulation.Legato));
        score.LengthTicks = 400;
        var rotation = new Rotation();
        rotation.Add(score);
        var conductor = new Conductor(rotation, Plan(100, HouseGestures.BowCarry));
        conductor.Mix(new float[100], 1, 1f);
        conductor.SetIntensity(3);
        conductor.Mix(new float[55901], 1, 1f);
        ScheduledNote held = Find(conductor, 0);
        ScheduledNote next = Find(conductor, 1);
        Assert.That(held.BowChanges, Is.EqualTo(new[] { Carry }), "the held note keeps its scheduled change");
        Assert.That(next.BowChanges, Is.EqualTo(new[] { 2 * Carry }), "the next bow measures from the carried dip");
    }

    [Test]
    public void The_Bow_Start_Carries_Across_Successive_Joins()
    {
        // Three ten-second slurred notes. A change at bar 13 (104000) drops note 0 (finished) and
        // holds note 1 (dip at 160000 pending); a second change at bar 15 (120000) must still
        // measure note 2's bow from 160000 — the dropped note's history carries in the seed.
        Score score = Strings(
            At(62, 0, 200, Articulation.Legato),
            At(64, 200, 200, Articulation.Legato),
            At(65, 400, 200, Articulation.Legato));
        score.LengthTicks = 600;
        var rotation = new Rotation();
        rotation.Add(score);
        var conductor = new Conductor(rotation, Plan(100, HouseGestures.BowCarry));
        conductor.Mix(new float[100], 1, 1f);
        conductor.SetIntensity(3);
        conductor.Mix(new float[103901], 1, 1f);
        conductor.SetIntensity(0);
        conductor.Mix(new float[16001], 1, 1f);
        ScheduledNote last = Find(conductor, 2);
        Assert.That(last.BowChanges, Is.EqualTo(new[] { 3 * Carry }),
            "the bow start survives the dropped note and the second join");
    }

    [Test]
    public void A_Boundary_Change_At_The_End_Of_Time_Reports_The_Bow()
    {
        // The bow runs out before the pending attack and the reversal wait would push its sounding
        // end past the end of 64-bit time: a timing issue, not a wrapped stroke.
        var notes = new[]
        {
            new ScoreNote { Voice = 0, Pitch = 62, Start = 0, Duration = 4, Velocity = 80, Articulation = Articulation.Legato },
            new ScoreNote { Voice = 0, Pitch = 64, Start = 4, Duration = 4, Velocity = 80, Articulation = Articulation.Legato },
        };
        var plan = new BowPlan { Desk = new[] { 0, 0 }, Desks = 1 };
        long barAt = long.MaxValue - 1000;
        var before = new[]
        {
            new ScheduledNote { Index = 0, Voice = 0, Pitch = 62, Timbre = Timbre.Strings, Tick = 0, StartSample = long.MaxValue - 100000, EndSample = long.MaxValue - 50, DecayEndSample = long.MaxValue - 50, UndampedEndSample = long.MaxValue - 50, BowEndSample = long.MaxValue - 50 },
        };
        var kept = new List<ScheduledNote>
        {
            new ScheduledNote { Index = 1, Voice = 0, Pitch = 64, Timbre = Timbre.Strings, Tick = 4, StartSample = barAt, EndSample = long.MaxValue - 50, DecayEndSample = long.MaxValue - 50, UndampedEndSample = long.MaxValue - 50, BowEndSample = long.MaxValue - 50 },
        };
        var made = new Realization
        {
            Notes = new[] { new RealizedNote { Index = 1, StartSample = barAt, EndSample = long.MaxValue - 50, BowEndSample = long.MaxValue - 50 } },
            BarSamples = new long[] { 0, barAt },
            LengthSamples = long.MaxValue - 50,
        };
        Assert.That(BowPerformer.Rejoin(kept, before, made, 0, notes, plan, 10000, 1000, barAt, null, true), Is.False);
    }

    [Test]
    public void A_Breath_Cut_Drops_The_Change_It_Removes_And_Restarts_The_Next_Bow()
    {
        // Finding 1: the carry boundary (80000) falls inside the breath lift that cuts note A to
        // 79600. That change never sounds, so it must be dropped, and note B (a breath entrance)
        // starts a fresh bow measured from its own attack (80500), dipping at 160500.
        Score score = Strings(At(62, 0, 161, Articulation.Legato), At(64, 161, 200, Articulation.Legato));
        score.Phrases = new[] { new PhraseMark { Start = 161, End = 361 } };
        score.LengthTicks = 361;
        Realization made = Play(score, Plan(100, HouseGestures.BowCarry | HouseGestures.Breath));
        RealizedNote a = Written(made, 0);
        RealizedNote b = Written(made, 1);
        Assert.That(a.EndSample, Is.EqualTo(79600), "the breath lift cuts A");
        Assert.That(a.BowChanges, Is.Null, "the change past the cut end never sounds and must be dropped");
        Assert.That(b.BowChanges, Is.EqualTo(new[] { 160500 }), "the breath entrance starts a fresh bow");
    }

    [Test]
    public void A_Join_Ignores_A_Seed_Change_Past_The_Sounded_Notes_End()
    {
        // Finding 2: a held note carries a change (80000) past its own bow end (9000) — it never
        // sounded. The seed must ignore it, so the pending slur measures from the note's attack (0)
        // and dips at 80000, not from the stale 80000 clock (which would dip at 160000).
        var notes = new[]
        {
            new ScoreNote { Voice = 0, Pitch = 62, Start = 0, Duration = 4, Velocity = 80, Articulation = Articulation.Legato },
            new ScoreNote { Voice = 0, Pitch = 64, Start = 4, Duration = 200, Velocity = 80, Articulation = Articulation.Legato },
        };
        var plan = new BowPlan { Desk = new[] { 0, 0 }, Desks = 1 };
        long barAt = 8000;
        var before = new[]
        {
            new ScheduledNote { Index = 0, Voice = 0, Pitch = 62, Timbre = Timbre.Strings, Tick = 0, StartSample = 0, EndSample = 9000, DecayEndSample = 9000, UndampedEndSample = 9000, BowEndSample = 9000, BowChanges = new[] { Carry } },
        };
        var kept = new List<ScheduledNote>
        {
            new ScheduledNote { Index = 1, Voice = 0, Pitch = 64, Timbre = Timbre.Strings, Tick = 4, StartSample = barAt, EndSample = 100000, DecayEndSample = 100000, UndampedEndSample = 100000, BowEndSample = 100000 },
        };
        var made = new Realization
        {
            Notes = new[] { new RealizedNote { Index = 1, StartSample = barAt, EndSample = 100000, BowEndSample = 100000 } },
            BarSamples = new long[] { 0, barAt },
            LengthSamples = 100000,
        };
        Assert.That(BowPerformer.Rejoin(kept, before, made, 0, notes, plan, 10000, 1000, barAt, null, true), Is.True);
        Assert.That(kept[0].BowChanges, Is.EqualTo(new[] { Carry }), "the pending bow measures from the real attack, not the stale change");
    }

    [Test]
    public void A_Breath_Delay_Recomputes_Dips_Instead_Of_Sliding_Them()
    {
        // Finding 3: a long breath-entrance note is moved by the entrance wait. Its dip must be
        // recomputed from its moved attack (a breath entrance starts a fresh bow), not slid by the
        // delay from the pre-move bow clock. The bell tops the onset so the strings entrance waits.
        var score = new Score
        {
            Id = "carry-breath",
            Divisions = 4,
            BeatsPerBar = 4,
            TempoBpm = 300,
            LengthTicks = 416,
            Voices = new[]
            {
                new Voice { Id = "strings", Timbre = Timbre.Strings, Priority = 1 },
                new Voice { Id = "bell", Timbre = Timbre.Bell, Priority = 10 },
            },
            Phrases = new[] { new PhraseMark { Start = 16, End = 416 } },
            Notes = new[]
            {
                new ScoreNote { Voice = 0, Pitch = 62, Start = 12, Duration = 8, Velocity = 80 },
                new ScoreNote { Voice = 0, Pitch = 69, Start = 16, Duration = 400, Velocity = 80, Articulation = Articulation.Legato },
                new ScoreNote { Voice = 1, Pitch = 84, Start = 16, Duration = 1, Velocity = 80 },
            },
        };
        var rotation = new Rotation();
        rotation.Add(score);
        var conductor = new Conductor(rotation, Plan(100, HouseGestures.BowCarry | HouseGestures.Breath | HouseGestures.Lead));
        conductor.Mix(new float[100], 1, 1f);
        conductor.SetIntensity(3);
        conductor.Mix(new float[7901], 1, 1f);
        ScheduledNote next = Find(conductor, 1);
        Assert.That(next.StartSample, Is.GreaterThan(9161), "the entrance waited out the held release");
        Assert.That(next.BowChanges, Is.Not.Null);
        Assert.That(next.BowChanges![0], Is.EqualTo(next.StartSample + Carry),
            "the dip is recomputed from the moved attack, not slid by the delay");
    }

    private static double Rms(float[] b, int from, int count)
    {
        double s = 0;
        for (int i = from; i < from + count; i++) s += (double)b[i] * b[i];
        return Math.Sqrt(s / count);
    }
}