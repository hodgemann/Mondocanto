// Copyright 2026 🪿 MAXIMUM GOOSE LABORATORY
// SPDX-License-Identifier: Apache-2.0

using Mondocanto;

namespace Mondocanto.Tests;

/// <summary>Voicing of MusicXML chord kinds and degree edits (the pure theory).</summary>
public class HarmonyVoicingTests
{
    private static int[] Intervals(string kind, params (int Value, int Alter, string Type)[] degrees)
    {
        var list = new List<MusicXmlDegree>();
        foreach ((int v, int a, string t) in degrees) list.Add(new MusicXmlDegree { Value = v, Alter = a, Type = t });
        int[]? iv = HarmonyVoicing.Intervals(kind, list);
        Assert.That(iv, Is.Not.Null, "kind '" + kind + "' should voice");
        return iv!;
    }

    [Test]
    public void Triads_And_Sevenths_Match_The_Spec()
    {
        Assert.That(Intervals("major"), Is.EqualTo(new[] { 0, 4, 7 }));
        Assert.That(Intervals("minor"), Is.EqualTo(new[] { 0, 3, 7 }));
        Assert.That(Intervals("augmented"), Is.EqualTo(new[] { 0, 4, 8 }));
        Assert.That(Intervals("diminished"), Is.EqualTo(new[] { 0, 3, 6 }));
        Assert.That(Intervals("dominant"), Is.EqualTo(new[] { 0, 4, 7, 10 }));
        Assert.That(Intervals("major-seventh"), Is.EqualTo(new[] { 0, 4, 7, 11 }));
        Assert.That(Intervals("minor-seventh"), Is.EqualTo(new[] { 0, 3, 7, 10 }));
        Assert.That(Intervals("diminished-seventh"), Is.EqualTo(new[] { 0, 3, 6, 9 }));
        Assert.That(Intervals("augmented-seventh"), Is.EqualTo(new[] { 0, 4, 8, 10 }));
        Assert.That(Intervals("half-diminished"), Is.EqualTo(new[] { 0, 3, 6, 10 }));
        Assert.That(Intervals("major-minor"), Is.EqualTo(new[] { 0, 3, 7, 11 }));
        Assert.That(Intervals("major-sixth"), Is.EqualTo(new[] { 0, 4, 7, 9 }));
        Assert.That(Intervals("minor-sixth"), Is.EqualTo(new[] { 0, 3, 7, 9 }));
        Assert.That(Intervals("suspended-fourth"), Is.EqualTo(new[] { 0, 5, 7 }));
        Assert.That(Intervals("suspended-second"), Is.EqualTo(new[] { 0, 2, 7 }));
        Assert.That(Intervals("power"), Is.EqualTo(new[] { 0, 7 }));
    }

    [Test]
    public void Ninths_Elevenths_Thirteenth_And_Tristan()
    {
        Assert.That(Intervals("dominant-ninth"), Is.EqualTo(new[] { 0, 4, 7, 10, 14 }));
        Assert.That(Intervals("major-ninth"), Is.EqualTo(new[] { 0, 4, 7, 11, 14 }));
        Assert.That(Intervals("minor-ninth"), Is.EqualTo(new[] { 0, 3, 7, 10, 14 }));
        Assert.That(Intervals("dominant-11th"), Is.EqualTo(new[] { 0, 4, 7, 10, 14, 17 }));
        Assert.That(Intervals("major-11th"), Is.EqualTo(new[] { 0, 4, 7, 11, 14, 17 }));
        Assert.That(Intervals("minor-11th"), Is.EqualTo(new[] { 0, 3, 7, 10, 14, 17 }));
        Assert.That(Intervals("dominant-13th"), Is.EqualTo(new[] { 0, 4, 7, 10, 14, 17, 21 }));
        Assert.That(Intervals("Tristan"), Is.EqualTo(new[] { 0, 6, 10, 15 }));
        Assert.That(Intervals("Italian"), Is.EqualTo(new[] { 0, 4, 10 }));
        Assert.That(Intervals("French"), Is.EqualTo(new[] { 0, 4, 6, 10 }));
        Assert.That(Intervals("German"), Is.EqualTo(new[] { 0, 4, 7, 10 }));
        Assert.That(Intervals("Neapolitan"), Is.EqualTo(new[] { 0, 4, 7 }));
    }

    [Test]
    public void Added_Seventh_Is_Minor_By_Default()
    {
        // An add's alter is relative to a dominant chord: an added 7 with alter 0 is a minor seventh.
        Assert.That(Intervals("major", (7, 0, "add")), Is.EqualTo(new[] { 0, 4, 7, 10 }));
        Assert.That(Intervals("major", (7, 1, "add")), Is.EqualTo(new[] { 0, 4, 7, 11 }));
        Assert.That(Intervals("major", (9, 0, "add")), Is.EqualTo(new[] { 0, 4, 7, 14 }));
    }

    [Test]
    public void Alter_Is_Relative_To_The_Kinds_Tone()
    {
        // A minor third (3) raised by 1 becomes a major third (4); a dominant ninth (14) lowered 1 → 13.
        Assert.That(Intervals("minor", (3, 1, "alter")), Is.EqualTo(new[] { 0, 4, 7 }));
        Assert.That(Intervals("dominant-ninth", (9, -1, "alter")), Is.EqualTo(new[] { 0, 4, 7, 10, 13 }));
        Assert.That(Intervals("major", (5, -1, "alter")), Is.EqualTo(new[] { 0, 4, 6 }));
    }

    [Test]
    public void Subtract_Removes_A_Degree()
    {
        Assert.That(Intervals("dominant", (3, 0, "subtract")), Is.EqualTo(new[] { 0, 7, 10 }));
        Assert.That(Intervals("major", (5, 0, "subtract")), Is.EqualTo(new[] { 0, 4 }));
    }

    [Test]
    public void Other_Is_Defined_By_Degrees()
    {
        Assert.That(Intervals("other", (1, 0, "add"), (3, 0, "add"), (5, 0, "add")), Is.EqualTo(new[] { 0, 4, 7 }));
        Assert.That(HarmonyVoicing.Intervals("other", new List<MusicXmlDegree>()), Is.Null, "other with no degrees has no chord");
    }

    [Test]
    public void Unvoiceable_Kinds_Are_Null()
    {
        Assert.That(HarmonyVoicing.Intervals("none", new List<MusicXmlDegree>()), Is.Null);
        Assert.That(HarmonyVoicing.Intervals("nonsense", new List<MusicXmlDegree>()), Is.Null);
        Assert.That(HarmonyVoicing.Intervals("diminished-ninth", new List<MusicXmlDegree>()), Is.Null, "not a MusicXML kind");
    }
}

/// <summary>The reader realizing chord symbols as an accompaniment.</summary>
public class HarmonyReaderTests
{
    private static Score Read(string xml, List<string> issues) =>
        new MusicXmlScoreReader().Read(new MemoryStream(MusicXmlText.Bytes(xml)), issues);

    private static string Harmony(string rootStep, string kind, string extra = "") =>
        "<harmony><root><root-step>" + rootStep + "</root-step></root><kind>" + kind + "</kind>" + extra + "</harmony>";

    // A lead sheet: a single-line melody part carrying chord symbols, two 2/4 bars at the given tempo.
    private static string LeadSheet(int tempo, string harmony1, string harmony2, int program = -1)
    {
        string m1 = MusicXmlText.Attrs(4, 2, 4) + MusicXmlText.SoundTempo(tempo) + harmony1 + MusicXmlText.Note("C", 4, 8);
        string m2 = harmony2 + MusicXmlText.Note("D", 4, 8);
        string body = "<measure number=\"1\">" + m1 + "</measure><measure number=\"2\">" + m2 + "</measure>";
        return MusicXmlText.Score(MusicXmlText.ScorePart("P1", "Melody", program), MusicXmlText.Part("P1", body));
    }

    private static Voice Accompaniment(Score score)
    {
        foreach (Voice v in score.Voices) if (v.Id == "harmony") return v;
        Assert.Fail("no accompaniment voice");
        return null!;
    }

    private static List<ScoreNote> NotesOf(Score score, Voice v)
    {
        int idx = Array.IndexOf(score.Voices, v);
        var list = new List<ScoreNote>();
        foreach (ScoreNote n in score.Notes) if (n.Voice == idx) list.Add(n);
        list.Sort((a, b) => a.Start != b.Start ? a.Start.CompareTo(b.Start) : a.Pitch.CompareTo(b.Pitch));
        return list;
    }

    [Test]
    public void Fast_Lead_Sheet_Comps_Bass_And_Chord()
    {
        var issues = new List<string>();
        Score score = Read(LeadSheet(120, Harmony("D", "major"), Harmony("G", "major")), issues);
        Voice acc = Accompaniment(score);
        Assert.That(acc.Timbre, Is.EqualTo(Timbre.Piano));
        Assert.That(acc.Priority, Is.LessThan(0), "the accompaniment sits below the melody so the tune leads");
        List<ScoreNote> n = NotesOf(score, acc);
        // D bar [0,8): bass D2(38) on beat 1 (tick 0), triad D3 F#3 A3 (50,54,57) on beat 2 (tick 4).
        Assert.That(n[0].Pitch, Is.EqualTo(38));
        Assert.That(n[0].Start, Is.EqualTo(0));
        Assert.That(n[0].Velocity, Is.EqualTo(80));
        Assert.That(n[0].Duration, Is.EqualTo(2), "an eighth-length strike");
        Assert.That(n.Skip(1).Take(3).Select(x => x.Pitch), Is.EqualTo(new[] { 50, 54, 57 }));
        Assert.That(n[1].Start, Is.EqualTo(4));
        Assert.That(n[1].Velocity, Is.EqualTo(75));
        // G bar [8,16): bass G2(43) at 8, triad G3 B3 D4 (55,59,62) at 12.
        Assert.That(n[4].Pitch, Is.EqualTo(43));
        Assert.That(n[4].Start, Is.EqualTo(8));
        Assert.That(n.Skip(5).Take(3).Select(x => x.Pitch), Is.EqualTo(new[] { 55, 59, 62 }));
        Assert.That(issues.Any(i => i.Contains("comping accompaniment")), Is.True);
    }

    [Test]
    public void Slow_Lead_Sheet_Holds_Sustained_Blocks()
    {
        var issues = new List<string>();
        Score score = Read(LeadSheet(60, Harmony("D", "major"), Harmony("G", "major")), issues);
        List<ScoreNote> n = NotesOf(score, Accompaniment(score));
        // D bar: bass + triad held the whole span [0,8).
        Assert.That(n.Count, Is.EqualTo(8), "two block chords of four notes");
        Assert.That(n[0].Pitch, Is.EqualTo(38));
        Assert.That(n[0].Duration, Is.EqualTo(8));
        Assert.That(n.Take(4).Select(x => x.Pitch), Is.EqualTo(new[] { 38, 50, 54, 57 }));
        Assert.That(n.Take(4).All(x => x.Start == 0 && x.Velocity == 80), Is.True);
        Assert.That(issues.Any(i => i.Contains("sustained accompaniment")), Is.True);
    }

    [Test]
    public void Minor_Kind_Voices_The_Minor_Triad()
    {
        var issues = new List<string>();
        Score score = Read(LeadSheet(60, Harmony("B", "minor"), Harmony("B", "minor")), issues);
        List<ScoreNote> n = NotesOf(score, Accompaniment(score));
        // Bm: bass B2(47), triad B3 D4 F#4 (59,62,66).
        Assert.That(n.Take(4).Select(x => x.Pitch), Is.EqualTo(new[] { 47, 59, 62, 66 }));
    }

    [Test]
    public void A_Written_Accompaniment_Is_Not_Doubled()
    {
        // A second part writes chords: the harmony is already realized, so no accompaniment is generated.
        string m1 = MusicXmlText.Attrs(4, 2, 4) + MusicXmlText.SoundTempo(120) + Harmony("D", "major") + MusicXmlText.Note("C", 4, 8);
        string body = "<measure number=\"1\">" + m1 + "</measure>";
        string accomp = "<measure number=\"1\">" + MusicXmlText.Attrs(4, 2, 4)
            + MusicXmlText.Note("D", 3, 8) + MusicXmlText.Note("F", 3, 8, "<chord/>") + MusicXmlText.Note("A", 3, 8, "<chord/>") + "</measure>";
        string xml = MusicXmlText.Score(
            MusicXmlText.ScorePart("P1", "Melody") + MusicXmlText.ScorePart("P2", "Piano"),
            MusicXmlText.Part("P1", body) + MusicXmlText.Part("P2", accomp));
        var issues = new List<string>();
        Score score = Read(xml, issues);
        Assert.That(score.Voices.Any(v => v.Id == "harmony"), Is.False, "no generated accompaniment over a written one");
        Assert.That(issues.Any(i => i.Contains("writes its own")), Is.True);
    }

    [Test]
    public void A_Rest_Only_Harmony_Part_Still_Comps()
    {
        // ACE's shape: the chord symbols sit in a rest-only part beside a single-line melody.
        string vocal = "<measure number=\"1\">" + MusicXmlText.Attrs(4, 2, 4) + MusicXmlText.SoundTempo(120)
            + Harmony("D", "major") + MusicXmlText.Rest(8) + "</measure>";
        string ins = "<measure number=\"1\">" + MusicXmlText.Attrs(4, 2, 4) + MusicXmlText.Note("F", 4, 8) + "</measure>";
        string xml = MusicXmlText.Score(
            MusicXmlText.ScorePart("PV", "Vocal") + MusicXmlText.ScorePart("PI", "Ins"),
            MusicXmlText.Part("PV", vocal) + MusicXmlText.Part("PI", ins));
        var issues = new List<string>();
        Score score = Read(xml, issues);
        List<ScoreNote> n = NotesOf(score, Accompaniment(score));
        Assert.That(n[0].Pitch, Is.EqualTo(38), "bass D2");
        Assert.That(n.Skip(1).Take(3).Select(x => x.Pitch), Is.EqualTo(new[] { 50, 54, 57 }));
    }

    [Test]
    public void Unvoiceable_Kinds_Are_Noticed_Not_Dropped()
    {
        var issues = new List<string>();
        Score score = Read(LeadSheet(120, Harmony("D", "none"), Harmony("D", "frobnicate")), issues);
        Assert.That(score.Voices.Any(v => v.Id == "harmony"), Is.False, "nothing voiceable");
        Assert.That(issues.Any(i => i.Contains("'none'") && i.Contains("not voiced")), Is.True);
        Assert.That(issues.Any(i => i.Contains("'frobnicate'") && i.Contains("not voiced")), Is.True);
    }

    [Test]
    public void A_Slash_Chord_Takes_Its_Bass()
    {
        var issues = new List<string>();
        string bass = "<bass><bass-step>F</bass-step></bass>";
        Score score = Read(LeadSheet(60, Harmony("D", "major", bass), Harmony("D", "major", bass)), issues);
        List<ScoreNote> n = NotesOf(score, Accompaniment(score));
        Assert.That(n[0].Pitch, Is.EqualTo(41), "bass F2 (36+5) under the D major triad");
        Assert.That(n.Skip(1).Take(3).Select(x => x.Pitch), Is.EqualTo(new[] { 50, 54, 57 }));
    }

    [Test]
    public void Root_Alter_Shifts_The_Chord()
    {
        var issues = new List<string>();
        string flat = "<harmony><root><root-step>B</root-step><root-alter>-1</root-alter></root><kind>major</kind></harmony>";
        Score score = Read(LeadSheet(60, flat, flat), issues);
        List<ScoreNote> n = NotesOf(score, Accompaniment(score));
        // Bb major: bass Bb2 (46), triad Bb3 D4 F4 (58,62,65).
        Assert.That(n.Take(4).Select(x => x.Pitch), Is.EqualTo(new[] { 46, 58, 62, 65 }));
    }

    [Test]
    public void The_Instrument_Follows_The_Harmony_Part()
    {
        var issues = new List<string>();
        // Program 49 (1-based) = GM 48 = strings ensemble.
        Score score = Read(LeadSheet(60, Harmony("D", "major"), Harmony("D", "major"), program: 49), issues);
        Assert.That(Accompaniment(score).Timbre, Is.EqualTo(Timbre.Strings));
    }

    [Test]
    public void A_Huge_Offset_Is_Reported_Not_Hung_Or_Silenced()
    {
        // A malformed offset must not walk billions of bars or push notes past the tempo map.
        string m1 = MusicXmlText.Attrs(4, 2, 4) + MusicXmlText.SoundTempo(120) + Harmony("D", "major") + MusicXmlText.Note("C", 4, 8);
        string m2 = "<harmony><root><root-step>G</root-step></root><kind>major</kind><offset>100000</offset></harmony>" + MusicXmlText.Note("D", 4, 8);
        string xml = MusicXmlText.Score(MusicXmlText.ScorePart("P1", "Melody"),
            MusicXmlText.Part("P1", "<measure number=\"1\">" + m1 + "</measure><measure number=\"2\">" + m2 + "</measure>"));
        var issues = new List<string>();
        Score score = Read(xml, issues);
        Assert.That(score.Notes.Length, Is.GreaterThan(0), "the melody still plays");
        List<ScoreNote> n = NotesOf(score, Accompaniment(score));
        Assert.That(n.Count, Is.LessThanOrEqualTo(16), "the accompaniment is not stretched over the bogus offset");
        Assert.That(issues.Any(i => i.Contains("past") || i.Contains("outside") || i.Contains("not voiced")), Is.True, "the out-of-range chord is reported");
    }

    [Test]
    public void Two_Parts_With_The_Symbol_At_One_Tick_Do_Not_Double()
    {
        string body = "<measure number=\"1\">" + MusicXmlText.Attrs(4, 2, 4) + MusicXmlText.SoundTempo(120)
            + Harmony("D", "major") + MusicXmlText.Note("C", 4, 8) + "</measure>";
        string xml = MusicXmlText.Score(
            MusicXmlText.ScorePart("P1", "Guitar") + MusicXmlText.ScorePart("P2", "Piano"),
            MusicXmlText.Part("P1", body) + MusicXmlText.Part("P2", body));
        var issues = new List<string>();
        Score score = Read(xml, issues);
        List<ScoreNote> n = NotesOf(score, Accompaniment(score));
        Assert.That(n.Select(x => (x.Start, x.Pitch)).Distinct().Count(), Is.EqualTo(n.Count), "no duplicate notes");
        Assert.That(n.Count(x => x.Start == 0 && x.Pitch == 38), Is.EqualTo(1), "one bass at tick 0");
    }

    [Test]
    public void The_Last_Chord_Fills_A_Rest_Only_Final_Bar()
    {
        // 2/4, div 4: melody in bar 1, bar 2 a whole rest under G. G must comp both beats (bass 8, chord 12).
        string m1 = MusicXmlText.Attrs(4, 2, 4) + MusicXmlText.SoundTempo(120) + Harmony("D", "major") + MusicXmlText.Note("C", 4, 8);
        string m2 = Harmony("G", "major") + MusicXmlText.Rest(8);
        string xml = MusicXmlText.Score(MusicXmlText.ScorePart("P1", "Melody"),
            MusicXmlText.Part("P1", "<measure number=\"1\">" + m1 + "</measure><measure number=\"2\">" + m2 + "</measure>"));
        var issues = new List<string>();
        Score score = Read(xml, issues);
        List<ScoreNote> n = NotesOf(score, Accompaniment(score));
        Assert.That(n.Any(x => x.Start == 12 && x.Pitch == 55), Is.True, "G chord strikes beat 2 of the rest-only bar");
    }

    [Test]
    public void Inversion_Picks_The_Chord_Tone_Not_The_Sorted_Interval()
    {
        // C major + added 2, first inversion: the bass is the third (E2=40), not the added 2 (D2=38).
        string h = "<harmony><root><root-step>C</root-step></root><kind>major</kind>"
            + "<degree><degree-value>2</degree-value><degree-alter>0</degree-alter><degree-type>add</degree-type></degree>"
            + "<inversion>1</inversion></harmony>";
        var issues = new List<string>();
        Score score = Read(LeadSheet(60, h, h), issues);
        List<ScoreNote> n = NotesOf(score, Accompaniment(score));
        Assert.That(n[0].Pitch, Is.EqualTo(40), "bass E2 (the third)");
    }

    [Test]
    public void An_Explicit_Root_Position_Neapolitan_Is_Respected()
    {
        // Db Neapolitan with written inversion 0: bass Db2 (37), not the default first-inversion F2 (41).
        string h = "<harmony><root><root-step>D</root-step><root-alter>-1</root-alter></root><kind>Neapolitan</kind><inversion>0</inversion></harmony>";
        var issues = new List<string>();
        Score score = Read(LeadSheet(60, h, h), issues);
        List<ScoreNote> n = NotesOf(score, Accompaniment(score));
        Assert.That(n[0].Pitch, Is.EqualTo(37), "bass Db2 (written root position)");
    }

    [Test]
    public void A_Malformed_Degree_Is_Noticed()
    {
        string h = "<harmony><root><root-step>C</root-step></root><kind>major</kind>"
            + "<degree><degree-value>x</degree-value><degree-alter>0</degree-alter><degree-type>add</degree-type></degree></harmony>";
        var issues = new List<string>();
        Score score = Read(LeadSheet(60, h, h), issues);
        Assert.That(issues.Any(i => i.Contains("degree")), Is.True, "the bad degree is reported");
    }

    [Test]
    public void A_Short_Symbol_Is_One_Block_Even_When_Fast()
    {
        // A harmony lasting one beat is a block, not a lone bass strike.
        string m1 = MusicXmlText.Attrs(4, 2, 4) + MusicXmlText.SoundTempo(120)
            + Harmony("D", "major") + MusicXmlText.Note("C", 4, 4)
            + Harmony("G", "major") + MusicXmlText.Note("D", 4, 4);
        string xml = MusicXmlText.Score(MusicXmlText.ScorePart("P1", "Melody"),
            MusicXmlText.Part("P1", "<measure number=\"1\">" + m1 + "</measure>"));
        var issues = new List<string>();
        Score score = Read(xml, issues);
        List<ScoreNote> n = NotesOf(score, Accompaniment(score));
        // D [0,4): block bass+triad; G [4,8): block bass+triad.
        Assert.That(n.Count, Is.EqualTo(8));
        Assert.That(n[0].Duration, Is.EqualTo(4));
        Assert.That(n.Take(4).Select(x => x.Pitch), Is.EqualTo(new[] { 38, 50, 54, 57 }));
    }
}
