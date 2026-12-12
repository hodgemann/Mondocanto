// Copyright 2026 🪿 MAXIMUM GOOSE LABORATORY
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using System.Linq;
using Mondocanto;

namespace Mondocanto.Tests;

/// <summary>
/// The performer's own phrasing where the page writes none: phrase spans read from the notes of
/// every stretch no written mark covers, a dynamic arch over each, and a metric accent for a voice
/// of flat velocity. Expression 0 stays the page; written marks always win where they are.
/// </summary>
public class PhraseInferenceTests
{
    private const HouseGestures Unphrased = HouseGestures.All & ~HouseGestures.Phrasing;

    // 4/4, four ticks a quarter, so a bar is 16 ticks. Two two-bar lines of quarter notes, each
    // closing on a half note, separated by a whole bar of rest.
    private static Score Tune(Timbre timbre = Timbre.Piano, bool flat = true)
    {
        var notes = new List<ScoreNote>();
        int[] first = { 60, 62, 64, 65, 67, 65, 64 };
        int[] second = { 67, 69, 71, 72, 74, 72, 71 };
        void Line(int[] pitches, long at)
        {
            for (int i = 0; i < 6; i++)
                notes.Add(new ScoreNote { Voice = 0, Pitch = pitches[i], Start = at + 4 * i, Duration = 4, Velocity = flat ? 80 : 70 + 5 * (i % 3) });
            notes.Add(new ScoreNote { Voice = 0, Pitch = pitches[6], Start = at + 24, Duration = 8, Velocity = 80 });
        }
        Line(first, 0);
        Line(second, 48);
        return new Score
        {
            Id = "tune",
            Divisions = 4,
            BeatsPerBar = 4,
            TempoBpm = 60,
            Voices = new[] { new Voice { Id = "v", Timbre = timbre } },
            Notes = notes.ToArray(),
        };
    }

    private static PerformancePlan Plan(int expression, HouseGestures gestures = HouseGestures.All, int level = 0)
        => new PerformancePlan(1, level, expression, 10000) { Gestures = gestures };

    private static Realization Play(Score score, PerformancePlan plan)
    {
        var issues = new List<string>();
        Realization made = Performer.Realize(score, plan, issues);
        Assert.That(issues, Is.Empty);
        return made;
    }

    [Test]
    public void An_Unmarked_Tune_Reads_A_Phrase_Per_Line_Split_At_The_Rest()
    {
        PhraseMark[] phrases = PhraseInference.Infer(Tune());
        Assert.That(phrases.Select(p => (p.Start, p.End)), Is.EqualTo(new[] { (0L, 32L), (48L, 80L) }));
        Assert.That(phrases.All(p => p.DynamicFromPerMille == 1000 && p.DynamicToPerMille == 1000), "inferring never writes a dynamic");
    }

    [Test]
    public void A_Fully_Marked_Score_Infers_Nothing()
    {
        Score score = Tune();
        score.Phrases = new[] { new PhraseMark { Start = 0, End = 80 } };
        Assert.That(PhraseInference.Infer(score), Is.Empty);
        Assert.That(PhraseInference.Infer(Repertoire.LanternPrelude()), Is.Empty);
        Assert.That(PhraseInference.Infer(Repertoire.LanternCadence()), Is.Empty);
        Assert.That(PhraseInference.Infer(Repertoire.LanternStride()), Is.Empty);
        Assert.That(PhraseInference.Infer(Repertoire.LanternStrings()), Is.Empty);
    }

    [Test]
    public void Inferred_Phrases_Fill_Only_The_Stretch_The_Page_Leaves_Open()
    {
        Score score = Tune();
        score.Phrases = new[] { new PhraseMark { Start = 0, End = 32, DynamicFromPerMille = 700, DynamicToPerMille = 700 } };
        PhraseMark[] inferred = PhraseInference.Infer(score);
        Assert.That(inferred.Select(p => (p.Start, p.End)), Is.EqualTo(new[] { (48L, 80L) }));
        // The written dynamic still sounds under its mark; the open stretch is shaped by the reading.
        Realization made = Play(score, Plan(100));
        Assert.That(made.Notes.Where(n => n.Tick < 32).All(n => n.Velocity == 56), Is.True);
    }

    [Test]
    public void A_Short_Gap_Between_Written_Marks_Is_Left_Alone()
    {
        Score score = Tune();
        // Ticks 32..48 are open but hold no note; ticks 64..68 hold one quarter, shorter than two bars.
        score.Phrases = new[]
        {
            new PhraseMark { Start = 0, End = 64 },
            new PhraseMark { Start = 68, End = 80 },
        };
        Assert.That(PhraseInference.Infer(score), Is.Empty);
    }

    [Test]
    public void Inferred_Spans_Never_Overlap_A_Written_Mark_Or_Each_Other()
    {
        var rng = new Random(7);
        for (int trial = 0; trial < 50; trial++)
        {
            var notes = new List<ScoreNote>();
            long t = rng.Next(0, 4);
            for (int i = 0; i < 120; i++)
            {
                int dur = new[] { 1, 2, 2, 4, 4, 8, 12 }[rng.Next(7)];
                notes.Add(new ScoreNote { Voice = 0, Pitch = 48 + rng.Next(36), Start = t, Duration = dur, Velocity = 80 });
                t += dur + (rng.Next(6) == 0 ? rng.Next(1, 12) : 0);
            }
            var written = new List<PhraseMark>();
            for (int i = 0; i < 4; i++)
            {
                long s = rng.Next(0, (int)t);
                written.Add(new PhraseMark { Start = s, End = s + rng.Next(1, 64) });
            }
            var score = new Score
            {
                Id = "random", Divisions = 4, BeatsPerBar = 3, TempoBpm = 90,
                Voices = new[] { new Voice { Id = "v" } }, Notes = notes.ToArray(), Phrases = written.ToArray(),
            };
            PhraseMark[] inferred = PhraseInference.Infer(score);
            for (int i = 0; i < inferred.Length; i++)
            {
                Assert.That(inferred[i].End, Is.GreaterThan(inferred[i].Start));
                if (i > 0) Assert.That(inferred[i].Start, Is.GreaterThanOrEqualTo(inferred[i - 1].End));
                foreach (PhraseMark w in written)
                    Assert.That(inferred[i].End <= w.Start || inferred[i].Start >= w.End, Is.True, "trial " + trial);
            }
            Assert.That(PhraseInference.Infer(score).Select(p => (p.Start, p.End)), Is.EqualTo(inferred.Select(p => (p.Start, p.End))));
            Play(score, Plan(100));
        }
    }

    [Test]
    public void The_Grouping_Matches_Weighing_Every_Pair()
    {
        var rng = new Random(11);
        for (int trial = 0; trial < 400; trial++)
        {
            long div = new[] { 1, 2, 4, 12 }[rng.Next(4)];
            long bar = div * rng.Next(1, 7);
            long minLength = Math.Max(bar * 2, div * 4), maxLength = Math.Max(bar * 8, div * 16);
            int m = rng.Next(1, 200);
            var anchor = new long[m + 1];
            var boundary = new int[m];
            long t = 0;
            for (int i = 0; i < m; i++)
            {
                // Some onsets share an anchor (pickups snap to the bar line); gaps vary widely.
                t += rng.Next(4) == 0 ? 0 : rng.Next(1, (int)(bar * (rng.Next(6) == 0 ? 12 : 1)) + 1);
                anchor[i] = t;
                boundary[i] = i == 0 ? 0 : rng.Next(0, 12);
            }
            anchor[m] = t + rng.Next(1, (int)bar * 3);
            Assert.That(PhraseInference.Group(anchor, boundary, bar, minLength, maxLength),
                Is.EqualTo(PhraseInference.GroupPairwise(anchor, boundary, bar, minLength, maxLength)), "trial " + trial);
        }
    }

    [Test]
    public void A_Dense_Stretch_Reads_Quickly()
    {
        // 200,000 one-tick onsets at 25,000 ticks a quarter: the whole stretch fits in two bars, so a
        // pairwise grouping would weigh about twenty billion candidates.
        var notes = new ScoreNote[200000];
        for (int i = 0; i < notes.Length; i++) notes[i] = new ScoreNote { Voice = 0, Pitch = 40 + i % 50, Start = i, Duration = 1 };
        var score = new Score
        {
            Id = "dense", Divisions = 25000, BeatsPerBar = 4, TempoBpm = 60,
            Voices = new[] { new Voice { Id = "v" } }, Notes = notes,
        };
        var watch = System.Diagnostics.Stopwatch.StartNew();
        PhraseMark[] phrases = PhraseInference.Infer(score);
        watch.Stop();
        Assert.That(phrases.Length, Is.GreaterThan(0));
        Assert.That(watch.Elapsed.TotalSeconds, Is.LessThan(30));
    }

    [Test]
    public void A_Note_Longer_Than_The_Longest_Phrase_Is_Never_Split()
    {
        var score = new Score
        {
            Id = "drone", Divisions = 4, BeatsPerBar = 4, TempoBpm = 60,
            Voices = new[] { new Voice { Id = "v" } },
            Notes = new[]
            {
                new ScoreNote { Voice = 0, Pitch = 48, Start = 0, Duration = 16 * 20 },
                new ScoreNote { Voice = 0, Pitch = 50, Start = 16 * 20, Duration = 4 },
            },
        };
        // The drone is one phrase, whole, however long; the note after it starts the next.
        PhraseMark[] phrases = PhraseInference.Infer(score);
        Assert.That(phrases.Select(p => (p.Start, p.End)), Is.EqualTo(new[] { (0L, 16L * 20), (16L * 20, 16L * 20 + 4) }));
    }

    [Test]
    public void Perpetual_Motion_Groups_In_Four_Bars()
    {
        var notes = new List<ScoreNote>();
        for (int i = 0; i < 16 * 16 / 2; i++)
            notes.Add(new ScoreNote { Voice = 0, Pitch = 60 + (i % 4) * 4, Start = i * 2, Duration = 2 });
        var score = new Score
        {
            Id = "motion", Divisions = 4, BeatsPerBar = 4, TempoBpm = 120,
            Voices = new[] { new Voice { Id = "v" } }, Notes = notes.ToArray(),
        };
        Assert.That(PhraseInference.Infer(score).Select(p => p.Start), Is.EqualTo(new[] { 0L, 64L, 128L, 192L }));
    }

    [Test]
    public void A_Pickup_Belongs_To_The_Phrase_It_Leads_Into()
    {
        Score score = Tune();
        var notes = score.Notes.ToList();
        // An eighth-note pickup to the second line, a beat before its bar.
        notes.Add(new ScoreNote { Voice = 0, Pitch = 65, Start = 44, Duration = 2 });
        notes.Add(new ScoreNote { Voice = 0, Pitch = 66, Start = 46, Duration = 2 });
        score.Notes = notes.ToArray();
        Assert.That(PhraseInference.Infer(score).Select(p => p.Start), Is.EqualTo(new[] { 0L, 44L }));
    }

    [Test]
    public void Expression_Zero_Is_The_Page_With_Or_Without_Phrasing()
    {
        foreach (Timbre timbre in new[] { Timbre.Piano, Timbre.Strings, Timbre.Horn })
        {
            Realization with = Play(Tune(timbre), Plan(0));
            Realization without = Play(Tune(timbre), Plan(0, Unphrased));
            Assert.That(with.Notes, Is.EqualTo(without.Notes));
            Assert.That(with.LengthSamples, Is.EqualTo(without.LengthSamples));
        }
    }

    [Test]
    public void Expression_Now_Shapes_An_Unmarked_Score()
    {
        // Before the reading, a one-voice piano line with no phrase marks played the same at every
        // expression: no chord to roll, no span to ease.
        Realization page = Play(Tune(), Plan(0));
        Realization unphrased = Play(Tune(), Plan(100, Unphrased));
        Assert.That(unphrased.Notes.Select(n => n.StartSample), Is.EqualTo(page.Notes.Select(n => n.StartSample)));
        Assert.That(unphrased.Notes.Select(n => n.Velocity), Is.EqualTo(page.Notes.Select(n => n.Velocity)));

        Realization shaped = Play(Tune(), Plan(100));
        Assert.That(shaped.Notes.Select(n => n.StartSample), Is.Not.EqualTo(page.Notes.Select(n => n.StartSample)), "rubato has spans");
        Assert.That(shaped.Notes.Select(n => n.Velocity), Is.Not.EqualTo(page.Notes.Select(n => n.Velocity)), "the arch and accent shape the level");
        Realization more = Play(Tune(), Plan(200));
        Assert.That(more.Notes.Select(n => n.StartSample), Is.Not.EqualTo(shaped.Notes.Select(n => n.StartSample)), "expression scales it");
    }

    [Test]
    public void The_Arch_Swells_Then_Tapers()
    {
        // A non-flat voice gets the arch alone. Phrase 0..32: the peak sits at 60 % (tick 19).
        Score score = Tune(flat: false);
        Realization made = Play(score, Plan(100, HouseGestures.Phrasing));
        int Shaped(long tick) => made.Notes.Single(n => n.Tick == tick).Velocity;
        int Written(long tick) => score.Notes.Single(n => n.Start == tick).Velocity;
        // Start 940 ‰, at tick 16 (u = 500) 1090 ‰, the last onset (tick 24, u = 750) 1045 ‰.
        Assert.That(Shaped(0), Is.EqualTo(Written(0) * 940 / 1000));
        Assert.That(Shaped(16), Is.EqualTo(Written(16) * 1090 / 1000));
        Assert.That(Shaped(24), Is.EqualTo(Written(24) * 1045 / 1000));
    }

    [Test]
    public void A_Flat_Voice_Takes_A_Metric_Accent()
    {
        var notes = new List<ScoreNote>();
        for (int i = 0; i < 32; i++) notes.Add(new ScoreNote { Voice = 0, Pitch = 60 + i % 5, Start = i * 2, Duration = 2, Velocity = 100 });
        var score = new Score
        {
            Id = "meter", Divisions = 4, BeatsPerBar = 4, TempoBpm = 120,
            Voices = new[] { new Voice { Id = "v" } }, Notes = notes.ToArray(),
        };
        Assert.That(PhraseInference.FlatVoices(score), Is.EqualTo(new[] { true }));
        Realization made = Play(score, Plan(100, HouseGestures.Phrasing));
        // One four-bar phrase, 0..64. Arch × metric, each in parts per thousand.
        long Expected(long tick, long metric)
        {
            long u = tick * 1000 / 64;
            long arch = u <= 600 ? 940 + 180 * u / 600 : 1120 - 200 * (u - 600) / 400;
            return 100L * (arch * metric / 1000) / 1000;
        }
        int At(long tick) => made.Notes.Single(n => n.Tick == tick).Velocity;
        Assert.That(At(16), Is.EqualTo(Expected(16, 1100)), "downbeat");
        Assert.That(At(24), Is.EqualTo(Expected(24, 1050)), "half-bar");
        Assert.That(At(20), Is.EqualTo(Expected(20, 1000)), "beat");
        Assert.That(At(18), Is.EqualTo(Expected(18, 950)), "between the beats");
        // A voice that writes its own weights gets no metric accent.
        score.Notes[0].Velocity = 101;
        Assert.That(PhraseInference.FlatVoices(score), Is.EqualTo(new[] { false }));
    }

    [Test]
    public void The_Shape_Scales_With_The_Intensity_Response()
    {
        Score score = Tune();
        int full = Play(score, Plan(100, HouseGestures.Phrasing)).Notes.Single(n => n.Tick == 16).Velocity;
        int level3 = Play(score, Plan(100, HouseGestures.Phrasing, level: 3)).Notes.Single(n => n.Tick == 16).Velocity;
        Assert.That(level3, Is.GreaterThan(80));
        Assert.That(level3, Is.LessThan(full));
    }

    [Test]
    public void Strings_Breathe_Into_Each_Inferred_Phrase()
    {
        Realization made = Play(Tune(Timbre.Strings), Plan(100));
        Assert.That(made.Notes.Where(n => n.BreathPerMille > 0).Select(n => n.Tick), Is.EqualTo(new[] { 0L, 48L }));
        Realization unphrased = Play(Tune(Timbre.Strings), Plan(100, Unphrased));
        Assert.That(unphrased.Notes.Any(n => n.BreathPerMille > 0), Is.False);
    }

    [Test]
    public void Written_Phrasing_Plays_As_Before()
    {
        foreach (Score score in new[] { Repertoire.LanternPrelude(), Repertoire.LanternCadence(), Repertoire.LanternStride(), Repertoire.LanternStrings() })
        {
            Realization with = Play(score, Plan(100));
            Realization without = Play(score, Plan(100, Unphrased));
            Assert.That(with.Notes, Is.EqualTo(without.Notes), score.Id);
        }
    }

    [Test]
    public void Written_Phrase_Draws_Do_Not_Move_When_Gaps_Are_Inferred()
    {
        Score score = Tune();
        score.Phrases = new[] { new PhraseMark { Start = 0, End = 32 } };
        Realization with = Play(score, Plan(100));
        Realization without = Play(score, Plan(100, Unphrased));
        Assert.That(with.Notes.Where(n => n.Tick < 32).Select(n => n.StartSample),
            Is.EqualTo(without.Notes.Where(n => n.Tick < 32).Select(n => n.StartSample)));
    }

    [Test]
    public void The_Reading_Ignores_Intensity()
    {
        Score score = Tune();
        score.Voices = new[] { score.Voices[0], new Voice { Id = "late", EnterAtLevel = 5 } };
        var notes = score.Notes.ToList();
        notes.Add(new ScoreNote { Voice = 1, Pitch = 40, Start = 36, Duration = 8 });
        score.Notes = notes.ToArray();
        PhraseMark[] phrases = PhraseInference.Infer(score);
        Assert.That(phrases.Length, Is.GreaterThan(0));
        // The level-5 voice is on the page at level 0 too: the spans read from every voice.
        Assert.That(Play(score, Plan(100)).Notes.Length, Is.EqualTo(14));
    }

    [Test]
    public void A_Conductor_Change_Breathes_Against_The_Same_Inferred_Spans()
    {
        Score score = Tune(Timbre.Strings);
        score.Voices = new[] { score.Voices[0], new Voice { Id = "bass", Timbre = Timbre.Strings, EnterAtLevel = 1 } };
        var notes = score.Notes.ToList();
        notes.Add(new ScoreNote { Voice = 1, Pitch = 43, Start = 48, Duration = 32 });
        score.Notes = notes.ToArray();
        var rotation = new Rotation();
        rotation.Add(score);
        var conductor = new Conductor(rotation, Plan(100));
        conductor.Mix(new float[20000], 1, 1f);
        conductor.SetIntensity(1);
        conductor.Mix(new float[60000], 1, 1f);
        Assert.That(conductor.Issues(), Is.Empty);
    }

    [Test]
    public void Notices_Say_What_The_Reading_Shapes()
    {
        var notices = new List<string>();
        Assert.That(PhraseInference.Check(Tune(), Plan(40), notices), Is.True);
        Assert.That(notices, Is.EqualTo(new[] { "music.phrase: the score has no phrase marks: the performer reads 2 phrases from the notes, with a metric accent on 1 voice of flat velocity" }));

        notices.Clear();
        PhraseInference.Check(Tune(flat: false), Plan(40), notices);
        Assert.That(notices, Is.EqualTo(new[] { "music.phrase: the score has no phrase marks: the performer reads 2 phrases from the notes" }));

        notices.Clear();
        PhraseInference.Check(Tune(), Plan(40, Unphrased), notices);
        Assert.That(notices, Is.EqualTo(new[] { "music.phrase: the score has no phrase marks and phrasing is isolated out: rubato and breath have nothing to shape" }));

        notices.Clear();
        Score partly = Tune();
        partly.Phrases = new[] { new PhraseMark { Start = 0, End = 32 } };
        PhraseInference.Check(partly, Plan(40), notices);
        Assert.That(notices, Is.EqualTo(new[] { "music.phrase: the written phrase marks leave stretches open: the performer reads 1 phrase there from the notes" }));

        notices.Clear();
        PhraseInference.Check(Tune(), Plan(0), notices);
        PhraseInference.Check(Repertoire.LanternPrelude(), Plan(40), notices);
        Assert.That(notices, Is.Empty, "expression 0 plays the page; a fully marked page needs no notice");

        Assert.That(PhraseInference.Check(new Score(), Plan(40), notices), Is.False);
        Assert.That(PhraseInference.Infer(null), Is.Empty);
        Assert.That(PhraseInference.FlatVoices(null), Is.Empty);
    }
}
