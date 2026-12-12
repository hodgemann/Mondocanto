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
        // D bar [0,8): bass D2(38) on beat 1 (tick 0) at the downbeat weight 80*1100/1000=88,
        // triad D3 F#3 A3 (50,54,57) on beat 2 (tick 4) at the on-beat chord weight 75.
        Assert.That(n[0].Pitch, Is.EqualTo(38));
        Assert.That(n[0].Start, Is.EqualTo(0));
        Assert.That(n[0].Velocity, Is.EqualTo(88), "the downbeat carries the metric weight");
        Assert.That(n[0].Duration, Is.EqualTo(2), "an eighth-length strike");
        Assert.That(n.Skip(1).Take(3).Select(x => x.Pitch), Is.EqualTo(new[] { 50, 54, 57 }));
        Assert.That(n[1].Start, Is.EqualTo(4));
        Assert.That(n[1].Velocity, Is.EqualTo(75));
        // An active bass: a chromatic approach into the next root on the last eighth (tick 6).
        Assert.That(n.Any(x => x.Start == 6 && x.Pitch == 37), Is.True, "C#2 approaches the next bass D2");
        // G is voice-led to least motion from D: G/D (bass D2=38, upper D3 G3 B3 = 50,55,59).
        Assert.That(n.Any(x => x.Start == 8 && x.Pitch == 38), Is.True, "the G bass is voice-led to D2");
        Assert.That(n.Where(x => x.Start == 12).Select(x => x.Pitch), Is.EqualTo(new[] { 50, 55, 59 }));
        // A pedal window per symbol, on the harmony voice.
        int idx = Array.IndexOf(score.Voices, acc);
        Assert.That(score.Pedals.Count(p => p.Voice == idx), Is.EqualTo(2), "one pedal window per chord span");
        Assert.That(issues.Any(i => i.Contains("stride accompaniment")), Is.True);
    }

    [Test]
    public void Slow_Lead_Sheet_Holds_Sustained_Blocks()
    {
        var issues = new List<string>();
        // Below the sustained threshold (60) a slow score holds blocks rather than arpeggiating.
        Score score = Read(LeadSheet(50, Harmony("D", "major"), Harmony("G", "major")), issues);
        List<ScoreNote> n = NotesOf(score, Accompaniment(score));
        // D bar: bass + triad held the whole span [0,8), the downbeat weight on both roles.
        Assert.That(n.Count, Is.EqualTo(8), "two block chords of four notes");
        Assert.That(n[0].Pitch, Is.EqualTo(38));
        Assert.That(n[0].Duration, Is.EqualTo(8));
        Assert.That(n.Take(4).Select(x => x.Pitch), Is.EqualTo(new[] { 38, 50, 54, 57 }));
        Assert.That(n.Take(4).All(x => x.Start == 0), Is.True);
        Assert.That(n[0].Velocity, Is.EqualTo(88), "bass downbeat weight 80*1100/1000");
        Assert.That(n[1].Velocity, Is.EqualTo(82), "chord downbeat weight 75*1100/1000");
        Assert.That(issues.Any(i => i.Contains("sustained accompaniment")), Is.True);
    }

    [Test]
    public void Minor_Kind_Voices_The_Minor_Triad()
    {
        var issues = new List<string>();
        Score score = Read(LeadSheet(50, Harmony("B", "minor"), Harmony("B", "minor")), issues);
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
        Score score = Read(LeadSheet(50, Harmony("D", "major", bass), Harmony("D", "major", bass)), issues);
        List<ScoreNote> n = NotesOf(score, Accompaniment(score));
        Assert.That(n[0].Pitch, Is.EqualTo(41), "bass F2 (36+5) under the D major triad");
        Assert.That(n.Skip(1).Take(3).Select(x => x.Pitch), Is.EqualTo(new[] { 50, 54, 57 }));
    }

    [Test]
    public void Root_Alter_Shifts_The_Chord()
    {
        var issues = new List<string>();
        string flat = "<harmony><root><root-step>B</root-step><root-alter>-1</root-alter></root><kind>major</kind></harmony>";
        Score score = Read(LeadSheet(50, flat, flat), issues);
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

    // A lead sheet of one-bar measures in the given meter, each carrying one harmony over a held
    // melody note, so the accompaniment is generated (the melody writes no chords of its own).
    private static string Sheet(int tempo, int beats, int beatType, int div, params string[] harmonies)
    {
        long barDur = (long)div * beats * 4 / beatType;
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < harmonies.Length; i++)
        {
            string attrs = i == 0 ? MusicXmlText.Attrs(div, beats, beatType) + MusicXmlText.SoundTempo(tempo) : "";
            sb.Append("<measure number=\"" + (i + 1) + "\">" + attrs + harmonies[i] + MusicXmlText.Note("C", 4, barDur) + "</measure>");
        }
        return MusicXmlText.Score(MusicXmlText.ScorePart("P1", "Melody"), MusicXmlText.Part("P1", sb.ToString()));
    }

    [Test]
    public void A_Triple_Meter_Comps_A_Waltz()
    {
        var issues = new List<string>();
        Score score = Read(Sheet(120, 3, 4, 4, Harmony("D", "major"), Harmony("G", "major")), issues);
        List<ScoreNote> n = NotesOf(score, Accompaniment(score));
        // D bar [0,12): bass on beat 1 only, the chord on beats 2 and 3.
        Assert.That(n.Count(x => x.Start == 0 && x.Pitch == 38), Is.EqualTo(1), "bass D2 on beat 1");
        Assert.That(n.Where(x => x.Start == 4).Select(x => x.Pitch), Is.EqualTo(new[] { 50, 54, 57 }), "chord on beat 2");
        Assert.That(n.Where(x => x.Start == 8).Select(x => x.Pitch), Is.EqualTo(new[] { 50, 54, 57 }), "chord on beat 3");
        Assert.That(n.Any(x => x.Start == 4 && x.Pitch == 38), Is.False, "no bass on beat 2 in a waltz");
        Assert.That(issues.Any(i => i.Contains("waltz accompaniment")), Is.True);
    }

    [Test]
    public void A_Fast_Quadruple_Meter_Comps_Pop_On_The_Offbeats()
    {
        var issues = new List<string>();
        Score score = Read(Sheet(170, 4, 4, 4, Harmony("D", "major")), issues);
        List<ScoreNote> n = NotesOf(score, Accompaniment(score));
        // Bass on the strong beats (1 and 3), the chord pushed onto every offbeat eighth.
        Assert.That(n.Where(x => x.Start == 2).Select(x => x.Pitch), Is.EqualTo(new[] { 50, 54, 57 }), "chord on the 'and' of 1");
        Assert.That(n.Where(x => x.Start == 6).Select(x => x.Pitch), Is.EqualTo(new[] { 50, 54, 57 }), "chord on the 'and' of 2");
        Assert.That(n.Where(x => x.Start == 10).Select(x => x.Pitch), Is.EqualTo(new[] { 50, 54, 57 }), "chord on the 'and' of 3");
        Assert.That(n.Where(x => x.Start == 14).Select(x => x.Pitch), Is.EqualTo(new[] { 50, 54, 57 }), "chord on the 'and' of 4");
        Assert.That(n.Any(x => x.Start == 4 && x.Pitch == 50), Is.False, "no chord on the beat in pop comping");
        Assert.That(issues.Any(i => i.Contains("pop comping accompaniment")), Is.True);
    }

    [Test]
    public void A_Slow_Score_Arpeggiates_One_Tone_Per_Beat()
    {
        var issues = new List<string>();
        Score score = Read(Sheet(70, 4, 4, 4, Harmony("D", "major")), issues);
        List<ScoreNote> n = NotesOf(score, Accompaniment(score));
        // Bass on the downbeat, then one voice-led chord tone per beat (not a full block).
        Assert.That(n.Any(x => x.Start == 0 && x.Pitch == 38), Is.True, "bass D2 on beat 1");
        Assert.That(n.Where(x => x.Start == 4).Select(x => x.Pitch), Is.EqualTo(new[] { 50 }), "one tone on beat 2");
        Assert.That(n.Where(x => x.Start == 8).Select(x => x.Pitch), Is.EqualTo(new[] { 54 }), "one tone on beat 3");
        Assert.That(n.Where(x => x.Start == 12).Select(x => x.Pitch), Is.EqualTo(new[] { 57 }), "one tone on beat 4");
        Assert.That(issues.Any(i => i.Contains("arpeggiated ballad accompaniment")), Is.True);
    }

    [Test]
    public void Voice_Leading_Picks_The_Least_Motion_Inversion()
    {
        var issues = new List<string>();
        // D -> A: the A chord moves least in first inversion (C# in the bass), not root position.
        Score score = Read(Sheet(120, 4, 4, 4, Harmony("D", "major"), Harmony("A", "major")), issues);
        List<ScoreNote> n = NotesOf(score, Accompaniment(score));
        Assert.That(n.Any(x => x.Start == 16 && x.Pitch == 37), Is.True, "A bass is C#2 (first inversion), least motion from D");
        Assert.That(n.Any(x => x.Start == 16 && x.Pitch == 45), Is.False, "not the root A2");
        // The upper structure D3 F#3 A3 (50,54,57) moves to C#3 E3 A3 (49,52,57).
        Assert.That(n.Where(x => x.Start == 20).Select(x => x.Pitch), Is.EqualTo(new[] { 49, 52, 57 }));
    }

    [Test]
    public void A_Written_Bass_Wins_Over_Voice_Leading()
    {
        var issues = new List<string>();
        string aRoot = Harmony("A", "major", "<bass><bass-step>A</bass-step></bass>");
        Score score = Read(Sheet(120, 4, 4, 4, Harmony("D", "major"), aRoot), issues);
        List<ScoreNote> n = NotesOf(score, Accompaniment(score));
        // Voice leading would invert A to C#, but the written root bass A2 is the page and wins.
        Assert.That(n.Any(x => x.Start == 16 && x.Pitch == 45), Is.True, "written bass A2 kept");
        Assert.That(n.Any(x => x.Start == 16 && x.Pitch == 37), Is.False, "voice leading does not override the written bass");
    }

    [Test]
    public void A_Long_Span_Walks_Its_Bass()
    {
        // One D symbol over two 4/4 bars: the bass walks root, fifth, root, fifth on the strong beats.
        string m1 = MusicXmlText.Attrs(4, 4, 4) + MusicXmlText.SoundTempo(120) + Harmony("D", "major") + MusicXmlText.Note("C", 4, 16);
        string m2 = MusicXmlText.Note("C", 4, 16);
        string xml = MusicXmlText.Score(MusicXmlText.ScorePart("P1", "Melody"),
            MusicXmlText.Part("P1", "<measure number=\"1\">" + m1 + "</measure><measure number=\"2\">" + m2 + "</measure>"));
        var issues = new List<string>();
        Score score = Read(xml, issues);
        List<ScoreNote> n = NotesOf(score, Accompaniment(score));
        Assert.That(n.Any(x => x.Start == 0 && x.Pitch == 38), Is.True, "root D2 on beat 1");
        Assert.That(n.Any(x => x.Start == 8 && x.Pitch == 45), Is.True, "fifth A2 on the half-bar (walking)");
        Assert.That(n.Any(x => x.Start == 16 && x.Pitch == 38), Is.True, "root D2 on the next downbeat");
        Assert.That(n.Any(x => x.Start == 24 && x.Pitch == 45), Is.True, "fifth A2 again");
    }

    [Test]
    public void The_Last_Chord_Has_No_Approach()
    {
        var issues = new List<string>();
        Score score = Read(Sheet(120, 2, 4, 4, Harmony("D", "major")), issues);
        List<ScoreNote> n = NotesOf(score, Accompaniment(score));
        // A single symbol: bass on 1, chord on 2, no approach into a next chord that does not exist.
        Assert.That(n.Count, Is.EqualTo(4), "bass + triad, no approach note");
        Assert.That(n.Any(x => x.Start == 6), Is.False, "no approach on the last eighth");
    }

    [Test]
    public void Pedal_Windows_Span_Each_Chord_And_Lift_At_The_Change()
    {
        var issues = new List<string>();
        Score score = Read(Sheet(120, 2, 4, 4, Harmony("D", "major"), Harmony("G", "major")), issues);
        Voice acc = Accompaniment(score);
        int idx = Array.IndexOf(score.Voices, acc);
        PedalMark[] p = score.Pedals.Where(x => x.Voice == idx).OrderBy(x => x.Start).ToArray();
        Assert.That(p.Length, Is.EqualTo(2), "one window per symbol");
        Assert.That(p[0].Start, Is.EqualTo(1), "opens one tick in so a release on the change stays dry");
        Assert.That(p[0].End, Is.EqualTo(8), "lifts at the next symbol");
        Assert.That(p[1].Start, Is.EqualTo(9));
        Assert.That(p[1].End, Is.EqualTo(16));
    }

    [Test]
    public void A_Non_Piano_Harmony_Takes_No_Pedal()
    {
        // Program 49 (1-based) = GM 48 = strings ensemble: a sustained timbre needs no pedal.
        string m1 = MusicXmlText.Attrs(4, 2, 4) + MusicXmlText.SoundTempo(120) + Harmony("D", "major") + MusicXmlText.Note("C", 4, 8);
        string m2 = Harmony("G", "major") + MusicXmlText.Note("D", 4, 8);
        string xml = MusicXmlText.Score(MusicXmlText.ScorePart("P1", "Melody", 49),
            MusicXmlText.Part("P1", "<measure number=\"1\">" + m1 + "</measure><measure number=\"2\">" + m2 + "</measure>"));
        var issues = new List<string>();
        Score score = Read(xml, issues);
        Voice acc = Accompaniment(score);
        Assert.That(acc.Timbre, Is.EqualTo(Timbre.Strings));
        Assert.That(score.Pedals.Length, Is.EqualTo(0), "no pedal on a non-piano harmony");
    }

    [Test]
    public void The_Metric_Weight_Falls_On_The_Downbeat_And_Half_Bar()
    {
        var issues = new List<string>();
        Score score = Read(Sheet(120, 4, 4, 4, Harmony("D", "major")), issues);
        List<ScoreNote> n = NotesOf(score, Accompaniment(score));
        // Stride in 4/4: bass on 1 (downbeat 88) and 3 (half-bar 84, walking fifth), chord on 2 and 4 (75).
        Assert.That(n.First(x => x.Start == 0 && x.Pitch == 38).Velocity, Is.EqualTo(88), "downbeat bass 80*1100/1000");
        Assert.That(n.First(x => x.Start == 8).Velocity, Is.EqualTo(84), "half-bar bass 80*1050/1000");
        Assert.That(n.First(x => x.Start == 4 && x.Pitch == 50).Velocity, Is.EqualTo(75), "on-beat chord as written");
    }

    [Test]
    public void The_Living_Reading_Is_Deterministic()
    {
        string xml = Sheet(120, 4, 4, 4, Harmony("D", "major"), Harmony("A", "major"), Harmony("B", "minor"), Harmony("G", "major"));
        var a = new List<string>();
        var b = new List<string>();
        Score sa = Read(xml, a);
        Score sb = Read(xml, b);
        Assert.That(sa.Notes.Select(x => (x.Voice, x.Pitch, x.Start, x.Duration, x.Velocity)),
            Is.EqualTo(sb.Notes.Select(x => (x.Voice, x.Pitch, x.Start, x.Duration, x.Velocity))));
        Assert.That(sa.Pedals.Select(x => (x.Start, x.End, x.Voice)), Is.EqualTo(sb.Pedals.Select(x => (x.Start, x.End, x.Voice))));
    }

    // --- Grok review findings (each reproduced here before its fix) ---

    [Test]
    public void The_Pedal_Does_Not_Latch_The_Change_Into_The_Next_Chord()
    {
        var issues = new List<string>();
        Score score = Read(Sheet(120, 4, 4, 4, Harmony("D", "major"), Harmony("G", "major")), issues);
        Voice acc = Accompaniment(score);
        int idx = Array.IndexOf(score.Voices, acc);
        // No pedal window may cover the change tick (16): a release exactly on the change stays dry.
        Assert.That(score.Pedals.All(p => !(p.Start <= 16 && 16 < p.End)), Is.True, "the change tick is in no pedal window");
        // The approach (C#2 at tick 14) must stop at the change, not ring under the G chord.
        var plan = new PerformancePlan(1, 0, 0, 48000);
        var ri = new List<string>();
        Realization r = Performer.Realize(score, plan, ri);
        RealizedNote approach = r.Notes.First(x => x.Tick == 14 && x.Pitch == 37);
        RealizedNote gBass = r.Notes.First(x => x.Tick == 16 && x.Voice == idx && x.Pitch == 38);
        Assert.That(approach.EndSample, Is.LessThanOrEqualTo(gBass.StartSample), "the approach does not ring into the next chord");
    }

    [Test]
    public void A_Ninth_Chord_Voices_Ascending_With_The_Root_In_The_Bass()
    {
        var issues = new List<string>();
        // C major then C dominant-ninth, sustained so the whole chord is inspectable.
        Score score = Read(Sheet(50, 4, 4, 4, Harmony("C", "major"), Harmony("C", "dominant-ninth")), issues);
        List<ScoreNote> n = NotesOf(score, Accompaniment(score));
        var c9 = n.Where(x => x.Start == 16).OrderBy(x => x.Pitch).Select(x => x.Pitch).ToArray();
        // Root-position C9: bass C2 (36), upper C3 E3 G3 Bb3 D4 (48,52,55,58,62), ascending.
        Assert.That(c9, Is.EqualTo(new[] { 36, 48, 52, 55, 58, 62 }), "ascending C9 with the root, not the 9th, in the bass");
    }

    [Test]
    public void A_Written_Root_Position_Inversion_Locks_The_Bass()
    {
        var issues = new List<string>();
        string cRoot = Harmony("C", "major", "<inversion>0</inversion>");
        Score score = Read(Sheet(120, 4, 4, 4, Harmony("E", "major"), cRoot), issues);
        List<ScoreNote> n = NotesOf(score, Accompaniment(score));
        Assert.That(n.Any(x => x.Start == 16 && x.Pitch == 36), Is.True, "written root position keeps C2 in the bass");
        Assert.That(n.Any(x => x.Start == 16 && x.Pitch == 40), Is.False, "voice leading does not invert a written root position");
    }

    [Test]
    public void A_Sus_Chord_Walks_To_Its_Fifth_Not_Its_Suspension()
    {
        // Csus4 over two 4/4 bars: the strong beats walk C2 (36) and G2 (43), not F2 (the fourth).
        string m1 = MusicXmlText.Attrs(4, 4, 4) + MusicXmlText.SoundTempo(120) + Harmony("C", "suspended-fourth") + MusicXmlText.Note("C", 4, 16);
        string m2 = MusicXmlText.Note("C", 4, 16);
        string xml = MusicXmlText.Score(MusicXmlText.ScorePart("P1", "Melody"),
            MusicXmlText.Part("P1", "<measure number=\"1\">" + m1 + "</measure><measure number=\"2\">" + m2 + "</measure>"));
        var issues = new List<string>();
        Score score = Read(xml, issues);
        List<ScoreNote> n = NotesOf(score, Accompaniment(score));
        Assert.That(n.Any(x => x.Start == 0 && x.Pitch == 36), Is.True, "root C2 on beat 1");
        Assert.That(n.Any(x => x.Start == 8 && x.Pitch == 43), Is.True, "walks to the fifth G2");
        Assert.That(n.Any(x => x.Start == 8 && x.Pitch == 41), Is.False, "not the suspension F2");
    }

    [Test]
    public void Motion_Pairs_Voices_In_Order_When_The_Tone_Counts_Match()
    {
        // B7 in third inversion (A3 B3 D#4 F#4) then G7: root position moves 4, first inversion 8.
        // Nearest-neighbour abandons the A and scores the inversion 3, wrongly preferring it.
        int[] prev = { 57, 59, 63, 66 };
        int[] root = { 55, 59, 62, 65 };
        int[] firstInv = { 59, 62, 65, 67 };
        Assert.That(HarmonyAccompaniment.Motion(root, prev), Is.LessThan(HarmonyAccompaniment.Motion(firstInv, prev)),
            "the root position is the smoother voice leading");
    }

    [Test]
    public void Divisions_Of_One_Has_No_Offbeat_Grid()
    {
        var issues = new List<string>();
        // 4/4 at 170 with divisions 1: an eighth equals a quarter, so pop must not push chords onto
        // the beats themselves (colliding with the bass); it plays the on-beat pattern instead.
        Score score = Read(Sheet(170, 4, 4, 1, Harmony("D", "major")), issues);
        List<ScoreNote> n = NotesOf(score, Accompaniment(score));
        Assert.That(n.Where(x => x.Start == 1).Select(x => x.Pitch), Is.EqualTo(new[] { 50, 54, 57 }), "chord on the weak beat 2");
        Assert.That(n.Any(x => x.Start == 0 && x.Pitch == 50), Is.False, "no chord on the downbeat when there is no offbeat grid");
    }
}
