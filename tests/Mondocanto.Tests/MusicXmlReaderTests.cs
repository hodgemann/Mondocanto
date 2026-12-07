// Copyright 2026 🪿 MAXIMUM GOOSE LABORATORY
// SPDX-License-Identifier: Apache-2.0

using System.IO.Compression;
using System.Text;
using Mondocanto;

namespace Mondocanto.Tests;

/// <summary>Hand-built MusicXML strings for the reader tests. No downloads, no fixtures on disk.</summary>
internal static class MusicXmlText
{
    public static byte[] Bytes(string xml) => Encoding.UTF8.GetBytes(xml);

    public static string Score(string partList, string parts) =>
        "<?xml version=\"1.0\" encoding=\"UTF-8\"?><score-partwise version=\"3.1\"><part-list>"
        + partList + "</part-list>" + parts + "</score-partwise>";

    public static string Part(string id, string measures) => "<part id=\"" + id + "\">" + measures + "</part>";
    public static string Measure(string content) => "<measure number=\"1\">" + content + "</measure>";

    public static string Attrs(int divisions, int beats = 0, int beatType = 0)
    {
        string time = beats > 0 ? "<time><beats>" + beats + "</beats><beat-type>" + beatType + "</beat-type></time>" : "";
        return "<attributes><divisions>" + divisions + "</divisions>" + time + "</attributes>";
    }

    public static string ScorePart(string id, string name, int program = -1, int channel = -1)
    {
        string midi = "";
        if (program >= 0 || channel >= 0)
        {
            midi = "<midi-instrument id=\"" + id + "-I1\">"
                + (channel >= 0 ? "<midi-channel>" + channel + "</midi-channel>" : "")
                + (program >= 0 ? "<midi-program>" + program + "</midi-program>" : "")
                + "</midi-instrument>";
        }
        string inst = program >= 0 || channel >= 0
            ? "<score-instrument id=\"" + id + "-I1\"><instrument-name>" + name + "</instrument-name></score-instrument>"
            : "";
        return "<score-part id=\"" + id + "\"><part-name>" + name + "</part-name>" + inst + midi + "</score-part>";
    }

    public static string Note(string step, int octave, long duration, string extra = "", string alter = "")
    {
        string pitch = "<pitch><step>" + step + "</step>"
            + (alter != "" ? "<alter>" + alter + "</alter>" : "")
            + "<octave>" + octave + "</octave></pitch>";
        return "<note>" + extra + pitch + "<duration>" + duration + "</duration></note>";
    }

    public static string Rest(long duration) => "<note><rest/><duration>" + duration + "</duration></note>";

    public static string Direction(string content) => "<direction>" + content + "</direction>";
    public static string Dynamics(string name) => Direction("<direction-type><dynamics><" + name + "/></dynamics></direction-type>");
    public static string Wedge(string type) => Direction("<direction-type><wedge type=\"" + type + "\"/></direction-type>");
    public static string Pedal(string type) => Direction("<direction-type><pedal type=\"" + type + "\"/></direction-type>");
    public static string SoundTempo(double tempo) => Direction("<sound tempo=\"" + tempo.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\"/>");

    /// <summary>
    /// Ode to Joy (Beethoven, public domain), the melody's first eight bars in C major, matching
    /// listening/ode-to-joy.mid: 480 ticks per quarter, 120 bpm, 4/4, one piano voice, velocity 90,
    /// with a slur over each four-bar phrase (what MIDI cannot carry).
    /// </summary>
    public static string OdeToJoy()
    {
        const int q = 480;
        (int Pitch, int Ticks)[] melody =
        {
            (64, q), (64, q), (65, q), (67, q),
            (67, q), (65, q), (64, q), (62, q),
            (60, q), (60, q), (62, q), (64, q),
            (64, q + q / 2), (62, q / 2), (62, 2 * q),
            (64, q), (64, q), (65, q), (67, q),
            (67, q), (65, q), (64, q), (62, q),
            (60, q), (60, q), (62, q), (64, q),
            (62, q + q / 2), (60, q / 2), (60, 2 * q),
        };
        var measures = new List<string>();
        var cur = new StringBuilder();
        cur.Append(Attrs(q, 4, 4));
        cur.Append(SoundTempo(120));
        long tick = 0;
        for (int i = 0; i < melody.Length; i++)
        {
            if (tick > 0 && tick % (4 * q) == 0) { measures.Add(cur.ToString()); cur = new StringBuilder(); }
            (int pitch, int ticks) = melody[i];
            string notations = i switch
            {
                0 => "<notations><slur type=\"start\" number=\"1\"/></notations>",
                14 => "<notations><slur type=\"stop\" number=\"1\"/></notations>",
                15 => "<notations><slur type=\"start\" number=\"1\"/></notations>",
                29 => "<notations><slur type=\"stop\" number=\"1\"/></notations>",
                _ => "",
            };
            cur.Append(NoteXml(pitch, ticks, 90, notations));
            tick += ticks;
        }
        measures.Add(cur.ToString());
        string partBody = string.Concat(measures.Select((m, n) => "<measure number=\"" + (n + 1) + "\">" + m + "</measure>"));
        return Score(ScorePart("P1", "Piano", 1, 1), Part("P1", partBody));
    }

    private static string NoteXml(int pitch, long ticks, int velocity, string notations)
    {
        int octave = pitch / 12 - 1;
        int semitone = pitch % 12;
        string[] steps = { "C", "C", "D", "D", "E", "F", "F", "G", "G", "A", "A", "B" };
        string[] alters = { "", "1", "", "1", "", "", "1", "", "1", "", "1", "" };
        string step = steps[semitone];
        string alter = alters[semitone];
        string type = ticks == 960 ? "half" : ticks == 240 ? "eighth" : "quarter";
        string dot = ticks == 720 ? "<dot/>" : "";
        string pitchXml = "<pitch><step>" + step + "</step>"
            + (alter != "" ? "<alter>" + alter + "</alter>" : "")
            + "<octave>" + octave + "</octave></pitch>";
        return "<note>" + pitchXml + "<duration>" + ticks + "</duration><velocity>" + velocity + "</velocity>"
            + "<type>" + type + "</type>" + dot + notations + "</note>";
    }

    /// <summary>A compressed .mxl holding the given MusicXML as its rootfile.</summary>
    public static byte[] Mxl(string xml)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
        {
            ZipArchiveEntry container = zip.CreateEntry("META-INF/container.xml");
            using (var cs = container.Open())
            {
                byte[] cb = Bytes("<?xml version=\"1.0\" encoding=\"UTF-8\"?><container><rootfiles>"
                    + "<rootfile full-path=\"score.musicxml\" media-type=\"application/vnd.recordare.musicxml+xml\"/>"
                    + "</rootfiles></container>");
                cs.Write(cb, 0, cb.Length);
            }
            ZipArchiveEntry root = zip.CreateEntry("score.musicxml");
            using Stream rs = root.Open();
            byte[] rb = Bytes(xml);
            rs.Write(rb, 0, rb.Length);
        }
        return ms.ToArray();
    }
}

public class MusicXmlReaderTests
{
    private static Score Read(string xml, List<string> issues) =>
        new MusicXmlScoreReader().Read(new MemoryStream(MusicXmlText.Bytes(xml)), issues);

    private static string OnePart(string measureContent, int program = -1, int channel = -1) =>
        MusicXmlText.Score(MusicXmlText.ScorePart("P1", "Piano", program, channel),
            MusicXmlText.Part("P1", MusicXmlText.Measure(measureContent)));

    [Test]
    public void Minimal_Reads_One_Piano_Note()
    {
        string xml = OnePart(MusicXmlText.Attrs(4) + MusicXmlText.Note("C", 4, 4));
        var issues = new List<string>();
        Score score = Read(xml, issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.Divisions, Is.EqualTo(4));
        Assert.That(score.TempoBpm, Is.EqualTo(120));
        Assert.That(score.BeatsPerBar, Is.EqualTo(4));
        Assert.That(score.LengthTicks, Is.EqualTo(4));
        Assert.That(score.Voices.Length, Is.EqualTo(1));
        Assert.That(score.Voices[0].Id, Is.EqualTo("P1"));
        Assert.That(score.Voices[0].Timbre, Is.EqualTo(Timbre.Piano));
        Assert.That(score.Voices[0].EnterAtLevel, Is.EqualTo(0));
        Assert.That(score.Voices[0].Priority, Is.EqualTo(0));
        Assert.That(score.Voices[0].Hand, Is.EqualTo(PianoHand.Auto));
        Assert.That(score.Notes.Length, Is.EqualTo(1));
        ScoreNote note = score.Notes[0];
        Assert.That(note.Voice, Is.EqualTo(0));
        Assert.That(note.Pitch, Is.EqualTo(60));
        Assert.That(note.Start, Is.EqualTo(0));
        Assert.That(note.Duration, Is.EqualTo(4));
        Assert.That(note.Velocity, Is.EqualTo(80));
        Assert.That(note.Articulation, Is.EqualTo(Articulation.Sustain));
        Assert.That(score.Phrases, Is.Empty);
        Assert.That(score.TempoMarks, Is.Empty);
        Assert.That(score.Pedals, Is.Empty);
    }

    [Test]
    public void Pitch_Steps_And_Alter_Map_To_Midi()
    {
        string xml = OnePart(MusicXmlText.Attrs(4)
            + MusicXmlText.Note("C", 4, 1)
            + MusicXmlText.Note("C", 4, 1, "", "1")
            + MusicXmlText.Note("B", 3, 1, "", "-1")
            + MusicXmlText.Note("A", 4, 1));
        var issues = new List<string>();
        Score score = Read(xml, issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.Notes.Select(n => n.Pitch), Is.EqualTo(new[] { 60, 61, 58, 69 }));
    }

    [Test]
    public void Velocity_Reads_From_The_Element()
    {
        string xml = OnePart(MusicXmlText.Attrs(4) + MusicXmlText.Note("C", 4, 4, "<velocity>100</velocity>"));
        var issues = new List<string>();
        Score score = Read(xml, issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.Notes[0].Velocity, Is.EqualTo(100));
    }

    [Test]
    public void Divisions_Normalize_Across_Parts()
    {
        string xml = MusicXmlText.Score(
            MusicXmlText.ScorePart("P1", "One") + MusicXmlText.ScorePart("P2", "Two"),
            MusicXmlText.Part("P1", MusicXmlText.Measure(MusicXmlText.Attrs(2) + MusicXmlText.Note("C", 4, 2)))
            + MusicXmlText.Part("P2", MusicXmlText.Measure(MusicXmlText.Attrs(4) + MusicXmlText.Note("G", 4, 4))));
        var issues = new List<string>();
        Score score = Read(xml, issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.Divisions, Is.EqualTo(4), "the least common multiple of 2 and 4");
        Assert.That(score.Notes.Length, Is.EqualTo(2));
        Assert.That(score.Notes[0].Duration, Is.EqualTo(4), "one quarter in part 1");
        Assert.That(score.Notes[1].Duration, Is.EqualTo(4), "one quarter in part 2");
    }

    [Test]
    public void Divisions_Change_Within_A_Part()
    {
        string xml = OnePart(
            MusicXmlText.Attrs(4) + MusicXmlText.Note("C", 4, 4)
            + "<attributes><divisions>8</divisions></attributes>" + MusicXmlText.Note("D", 4, 8));
        var issues = new List<string>();
        Score score = Read(xml, issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.Divisions, Is.EqualTo(8));
        Assert.That(score.Notes[0].Duration, Is.EqualTo(8));
        Assert.That(score.Notes[1].Duration, Is.EqualTo(8));
        Assert.That(score.Notes[1].Start, Is.EqualTo(8));
    }

    [Test]
    public void One_Voice_Per_Part()
    {
        string xml = MusicXmlText.Score(
            MusicXmlText.ScorePart("P1", "Piano") + MusicXmlText.ScorePart("P2", "Violin", 41, 2),
            MusicXmlText.Part("P1", MusicXmlText.Measure(MusicXmlText.Attrs(4) + MusicXmlText.Note("C", 4, 4)))
            + MusicXmlText.Part("P2", MusicXmlText.Measure(MusicXmlText.Attrs(4) + MusicXmlText.Note("G", 4, 4))));
        var issues = new List<string>();
        Score score = Read(xml, issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.Voices.Length, Is.EqualTo(2));
        Assert.That(score.Voices[0].Timbre, Is.EqualTo(Timbre.Piano));
        Assert.That(score.Voices[1].Timbre, Is.EqualTo(Timbre.Strings), "GM program 40 (1-based 41) is strings");
        Assert.That(score.Notes[0].Voice, Is.EqualTo(0));
        Assert.That(score.Notes[1].Voice, Is.EqualTo(1));
    }

    [Test]
    public void A_Part_Splits_Into_Voices()
    {
        string xml = OnePart(MusicXmlText.Attrs(4)
            + MusicXmlText.Note("C", 4, 4, "<voice>1</voice>")
            + MusicXmlText.Note("E", 4, 4, "<voice>2</voice>"));
        var issues = new List<string>();
        Score score = Read(xml, issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.Voices.Length, Is.EqualTo(2));
        Assert.That(score.Voices[0].Id, Is.EqualTo("P1-v1"));
        Assert.That(score.Voices[1].Id, Is.EqualTo("P1-v2"));
    }

    [Test]
    public void The_Percussion_Channel_Reads_As_Bells()
    {
        string xml = OnePart(MusicXmlText.Attrs(4) + MusicXmlText.Note("C", 4, 4), program: 1, channel: 10);
        var issues = new List<string>();
        Score score = Read(xml, issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.Voices[0].Timbre, Is.EqualTo(Timbre.Bell));
    }

    [Test]
    public void Ties_Merge_Into_One_Note()
    {
        string xml = OnePart(MusicXmlText.Attrs(4)
            + MusicXmlText.Note("C", 4, 4, "<tie type=\"start\"/>")
            + MusicXmlText.Note("C", 4, 4, "<tie type=\"stop\"/>"));
        var issues = new List<string>();
        Score score = Read(xml, issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.Notes.Length, Is.EqualTo(1));
        Assert.That(score.Notes[0].Duration, Is.EqualTo(8));
        Assert.That(score.LengthTicks, Is.EqualTo(8));
    }

    [Test]
    public void A_Tie_Chain_Merges_Through_Many_Notes()
    {
        string xml = OnePart(MusicXmlText.Attrs(4)
            + MusicXmlText.Note("C", 4, 4, "<tie type=\"start\"/>")
            + MusicXmlText.Note("C", 4, 4, "<tie type=\"start\"/><tie type=\"stop\"/>")
            + MusicXmlText.Note("C", 4, 4, "<tie type=\"stop\"/>"));
        var issues = new List<string>();
        Score score = Read(xml, issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.Notes.Length, Is.EqualTo(1));
        Assert.That(score.Notes[0].Duration, Is.EqualTo(12));
    }

    [Test]
    public void Chords_Share_An_Onset()
    {
        string xml = OnePart(MusicXmlText.Attrs(4)
            + MusicXmlText.Note("C", 4, 4)
            + MusicXmlText.Note("E", 4, 4, "<chord/>")
            + MusicXmlText.Note("G", 4, 4, "<chord/>")
            + MusicXmlText.Note("D", 4, 4));
        var issues = new List<string>();
        Score score = Read(xml, issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.Notes.Length, Is.EqualTo(4));
        Assert.That(score.Notes[0].Start, Is.EqualTo(0));
        Assert.That(score.Notes[1].Start, Is.EqualTo(0));
        Assert.That(score.Notes[2].Start, Is.EqualTo(0));
        Assert.That(score.Notes[3].Start, Is.EqualTo(4));
        Assert.That(score.LengthTicks, Is.EqualTo(8));
    }

    [Test]
    public void Rests_Advance_The_Cursor()
    {
        string xml = OnePart(MusicXmlText.Attrs(4) + MusicXmlText.Rest(4) + MusicXmlText.Note("C", 4, 4));
        var issues = new List<string>();
        Score score = Read(xml, issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.Notes.Length, Is.EqualTo(1));
        Assert.That(score.Notes[0].Start, Is.EqualTo(4));
    }

    [Test]
    public void Backup_And_Forward_Move_The_Cursor()
    {
        string xml = OnePart(MusicXmlText.Attrs(4)
            + MusicXmlText.Note("C", 4, 4)
            + MusicXmlText.Note("D", 4, 4)
            + "<backup><duration>8</duration></backup>"
            + MusicXmlText.Note("E", 4, 4)
            + "<forward><duration>8</duration></forward>"
            + MusicXmlText.Note("F", 4, 4));
        var issues = new List<string>();
        Score score = Read(xml, issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.Notes.First(n => n.Pitch == 60).Start, Is.EqualTo(0));
        Assert.That(score.Notes.First(n => n.Pitch == 62).Start, Is.EqualTo(4));
        Assert.That(score.Notes.First(n => n.Pitch == 64).Start, Is.EqualTo(0), "backup returns to the start");
        Assert.That(score.Notes.First(n => n.Pitch == 65).Start, Is.EqualTo(12), "forward skips past the backed-over notes");
    }

    [Test]
    public void Articulations_Map()
    {
        string xml = OnePart(MusicXmlText.Attrs(4)
            + MusicXmlText.Note("C", 4, 1, "<notations><articulations><staccato/></articulations></notations>")
            + MusicXmlText.Note("D", 4, 1, "<notations><articulations><accent/></articulations></notations>")
            + MusicXmlText.Note("E", 4, 1, "<notations><articulations><tenuto/></articulations></notations>")
            + MusicXmlText.Note("F", 4, 1));
        var issues = new List<string>();
        Score score = Read(xml, issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.Notes[0].Articulation, Is.EqualTo(Articulation.Staccato));
        Assert.That(score.Notes[1].Articulation, Is.EqualTo(Articulation.Accent));
        Assert.That(score.Notes[2].Articulation, Is.EqualTo(Articulation.Tenuto));
        Assert.That(score.Notes[3].Articulation, Is.EqualTo(Articulation.Sustain));
    }

    [Test]
    public void A_Slur_Makes_Notes_Legato_And_A_Phrase_Mark()
    {
        string xml = OnePart(MusicXmlText.Attrs(4)
            + MusicXmlText.Note("C", 4, 4, "<notations><slur type=\"start\" number=\"1\"/></notations>")
            + MusicXmlText.Note("D", 4, 4)
            + MusicXmlText.Note("E", 4, 4, "<notations><slur type=\"stop\" number=\"1\"/></notations>"));
        var issues = new List<string>();
        Score score = Read(xml, issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.Notes[0].Articulation, Is.EqualTo(Articulation.Legato));
        Assert.That(score.Notes[1].Articulation, Is.EqualTo(Articulation.Legato));
        Assert.That(score.Notes[2].Articulation, Is.EqualTo(Articulation.Legato));
        Assert.That(score.Phrases.Length, Is.EqualTo(1));
        Assert.That(score.Phrases[0].Start, Is.EqualTo(0));
        Assert.That(score.Phrases[0].End, Is.EqualTo(12));
        Assert.That(score.Phrases[0].DynamicFromPerMille, Is.EqualTo(1000));
    }

    [Test]
    public void An_Explicit_Articulation_Wins_Over_The_Slur()
    {
        string xml = OnePart(MusicXmlText.Attrs(4)
            + MusicXmlText.Note("C", 4, 4, "<notations><slur type=\"start\"/><articulations><staccato/></articulations></notations>")
            + MusicXmlText.Note("D", 4, 4, "<notations><slur type=\"stop\"/></notations>"));
        var issues = new List<string>();
        Score score = Read(xml, issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.Notes[0].Articulation, Is.EqualTo(Articulation.Staccato));
        Assert.That(score.Notes[1].Articulation, Is.EqualTo(Articulation.Legato));
    }

    [Test]
    public void Dynamics_Become_Flat_Phrase_Spans()
    {
        string xml = OnePart(MusicXmlText.Attrs(4)
            + MusicXmlText.Dynamics("p")
            + MusicXmlText.Note("C", 4, 4) + MusicXmlText.Note("D", 4, 4)
            + MusicXmlText.Dynamics("f")
            + MusicXmlText.Note("E", 4, 4) + MusicXmlText.Note("F", 4, 4));
        var issues = new List<string>();
        Score score = Read(xml, issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.Phrases.Length, Is.EqualTo(2));
        Assert.That(score.Phrases[0].Start, Is.EqualTo(0));
        Assert.That(score.Phrases[0].End, Is.EqualTo(8));
        Assert.That(score.Phrases[0].DynamicFromPerMille, Is.EqualTo(600));
        Assert.That(score.Phrases[0].DynamicToPerMille, Is.EqualTo(600));
        Assert.That(score.Phrases[1].Start, Is.EqualTo(8));
        Assert.That(score.Phrases[1].End, Is.EqualTo(16));
        Assert.That(score.Phrases[1].DynamicFromPerMille, Is.EqualTo(1200));
    }

    [Test]
    public void A_Wedge_Ramps_Between_The_Levels()
    {
        string xml = OnePart(MusicXmlText.Attrs(4)
            + MusicXmlText.Dynamics("p") + MusicXmlText.Wedge("crescendo")
            + MusicXmlText.Note("C", 4, 4) + MusicXmlText.Note("D", 4, 4)
            + MusicXmlText.Wedge("stop") + MusicXmlText.Dynamics("f")
            + MusicXmlText.Note("E", 4, 4) + MusicXmlText.Note("F", 4, 4));
        var issues = new List<string>();
        Score score = Read(xml, issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.Phrases.Length, Is.EqualTo(2));
        Assert.That(score.Phrases[0].Start, Is.EqualTo(0));
        Assert.That(score.Phrases[0].End, Is.EqualTo(8));
        Assert.That(score.Phrases[0].DynamicFromPerMille, Is.EqualTo(600));
        Assert.That(score.Phrases[0].DynamicToPerMille, Is.EqualTo(1200));
        Assert.That(score.Phrases[1].DynamicFromPerMille, Is.EqualTo(1200));
        Assert.That(score.Phrases[1].DynamicToPerMille, Is.EqualTo(1200));
    }

    [Test]
    public void A_Slur_Does_Not_Erase_The_Dynamics_Under_It()
    {
        string xml = OnePart(MusicXmlText.Attrs(4)
            + MusicXmlText.Dynamics("p")
            + MusicXmlText.Note("C", 4, 4, "<notations><slur type=\"start\"/></notations>")
            + MusicXmlText.Note("D", 4, 4)
            + MusicXmlText.Dynamics("f")
            + MusicXmlText.Note("E", 4, 4)
            + MusicXmlText.Note("F", 4, 4, "<notations><slur type=\"stop\"/></notations>"));
        var issues = new List<string>();
        Score score = Read(xml, issues);
        Assert.That(issues, Is.Empty);
        Realization made = Performer.Realize(score, new PerformancePlan(1, 0, 0, 1000), issues);
        Assert.That(issues, Is.Empty);
        Assert.That(made.Notes[0].Velocity, Is.EqualTo(48), "p under the slur: 80 * 600 / 1000");
        Assert.That(made.Notes[3].Velocity, Is.EqualTo(96), "f under the slur: 80 * 1200 / 1000");
    }

    [Test]
    public void Empty_Elements_Do_Not_Hang()
    {
        string xml = "<?xml version=\"1.0\"?><score-partwise><work/>"
            + "<part-list><score-part id=\"P1\"><part-name>Piano</part-name></score-part></part-list>"
            + MusicXmlText.Part("P1", "<measure number=\"1\"/>"
                + MusicXmlText.Measure(MusicXmlText.Attrs(4) + MusicXmlText.Note("C", 4, 4)))
            + "</score-partwise>";
        var issues = new List<string>();
        Score score = Read(xml, issues);
        Assert.That(score.Notes.Length, Is.EqualTo(1));
        Assert.That(score.Notes[0].Pitch, Is.EqualTo(60));
    }

    [Test]
    public void A_Sforzando_Accents_The_Note_On_Its_Attack()
    {
        string xml = OnePart(MusicXmlText.Attrs(4)
            + MusicXmlText.Note("C", 4, 4)
            + MusicXmlText.Dynamics("sf")
            + MusicXmlText.Note("D", 4, 4));
        var issues = new List<string>();
        Score score = Read(xml, issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.Notes[0].Articulation, Is.EqualTo(Articulation.Sustain));
        Assert.That(score.Notes[1].Articulation, Is.EqualTo(Articulation.Accent));
        Assert.That(score.Phrases, Is.Empty, "a single-note accent is not a phrase span");
    }

    [Test]
    public void Pedal_Start_Stop_Becomes_A_Window()
    {
        string xml = OnePart(MusicXmlText.Attrs(4)
            + MusicXmlText.Pedal("start")
            + MusicXmlText.Note("C", 4, 4) + MusicXmlText.Note("D", 4, 4)
            + MusicXmlText.Pedal("stop"));
        var issues = new List<string>();
        Score score = Read(xml, issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.Pedals.Length, Is.EqualTo(1));
        Assert.That(score.Pedals[0].Start, Is.EqualTo(0));
        Assert.That(score.Pedals[0].End, Is.EqualTo(8));
        Assert.That(score.Pedals[0].Voice, Is.EqualTo(0));
    }

    [Test]
    public void A_Pedal_Still_Down_Rings_Past_The_Last_Release()
    {
        string xml = OnePart(MusicXmlText.Attrs(4)
            + MusicXmlText.Pedal("start") + MusicXmlText.Note("C", 4, 4));
        var issues = new List<string>();
        Score score = Read(xml, issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.LengthTicks, Is.EqualTo(4));
        Assert.That(score.Pedals.Length, Is.EqualTo(1));
        Assert.That(score.Pedals[0].End, Is.GreaterThan(4));
    }

    [Test]
    public void Pedal_On_A_Non_Piano_Voice_Is_Reported()
    {
        string xml = OnePart(MusicXmlText.Attrs(4)
            + MusicXmlText.Pedal("start") + MusicXmlText.Note("C", 4, 4) + MusicXmlText.Pedal("stop"), program: 41, channel: 2);
        var issues = new List<string>();
        Score score = Read(xml, issues);
        Assert.That(score.Pedals, Is.Empty);
        Assert.That(string.Join("\n", issues), Does.Contain("pedal"));
    }

    [Test]
    public void Sound_Tempo_Is_The_Written_Tempo()
    {
        string xml = OnePart(MusicXmlText.Attrs(4) + MusicXmlText.SoundTempo(100) + MusicXmlText.Note("C", 4, 4));
        var issues = new List<string>();
        Score score = Read(xml, issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.TempoBpm, Is.EqualTo(100));
        Assert.That(score.TempoMarks, Is.Empty);
    }

    [Test]
    public void Metronome_Tempo_Reads()
    {
        string xml = OnePart(MusicXmlText.Attrs(4)
            + MusicXmlText.Direction("<direction-type><metronome><beat-unit>quarter</beat-unit><per-minute>90</per-minute></metronome></direction-type>")
            + MusicXmlText.Note("C", 4, 4));
        var issues = new List<string>();
        Score score = Read(xml, issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.TempoBpm, Is.EqualTo(90));
    }

    [Test]
    public void A_Half_Note_Metronome_Doubles_The_Quarters()
    {
        string xml = OnePart(MusicXmlText.Attrs(4)
            + MusicXmlText.Direction("<direction-type><metronome><beat-unit>half</beat-unit><per-minute>60</per-minute></metronome></direction-type>")
            + MusicXmlText.Note("C", 4, 4));
        var issues = new List<string>();
        Score score = Read(xml, issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.TempoBpm, Is.EqualTo(120));
    }

    [Test]
    public void Tempo_Changes_Become_Per_Mille_Spans()
    {
        string xml = OnePart(MusicXmlText.Attrs(4)
            + MusicXmlText.SoundTempo(120)
            + MusicXmlText.Note("C", 4, 4) + MusicXmlText.Note("D", 4, 4)
            + MusicXmlText.SoundTempo(60)
            + MusicXmlText.Note("E", 4, 4) + MusicXmlText.Note("F", 4, 4));
        var issues = new List<string>();
        Score score = Read(xml, issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.TempoBpm, Is.EqualTo(120));
        Assert.That(score.TempoMarks.Length, Is.EqualTo(1));
        Assert.That(score.TempoMarks[0].Start, Is.EqualTo(8));
        Assert.That(score.TempoMarks[0].End, Is.EqualTo(16));
        Assert.That(score.TempoMarks[0].FromPerMille, Is.EqualTo(500));
    }

    [Test]
    public void The_Time_Signature_Numerator_Is_The_Meter()
    {
        string xml = OnePart(MusicXmlText.Attrs(4, 3, 4) + MusicXmlText.Note("C", 4, 4));
        var issues = new List<string>();
        Score score = Read(xml, issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.BeatsPerBar, Is.EqualTo(3));
    }

    [Test]
    public void Grace_Notes_Are_Skipped_With_A_Diagnostic()
    {
        string xml = OnePart(MusicXmlText.Attrs(4)
            + "<note><grace/><pitch><step>C</step><octave>4</octave></pitch><type>eighth</type></note>"
            + MusicXmlText.Note("D", 4, 4));
        var issues = new List<string>();
        Score score = Read(xml, issues);
        Assert.That(score.Notes.Length, Is.EqualTo(1));
        Assert.That(score.Notes[0].Pitch, Is.EqualTo(62));
        Assert.That(string.Join("\n", issues), Does.Contain("grace"));
    }

    [Test]
    public void Unpitched_Notes_Are_Skipped_With_A_Diagnostic()
    {
        string xml = OnePart(MusicXmlText.Attrs(4)
            + "<note><unpitched><display-step>C</display-step><display-octave>4</display-octave></unpitched><duration>4</duration></note>"
            + MusicXmlText.Note("D", 4, 4));
        var issues = new List<string>();
        Score score = Read(xml, issues);
        Assert.That(score.Notes.Length, Is.EqualTo(1));
        Assert.That(string.Join("\n", issues), Does.Contain("unpitched"));
    }

    [Test]
    public void The_Title_Reads_From_The_Work()
    {
        string xml = "<?xml version=\"1.0\"?><score-partwise><work><work-title>My Piece</work-title></work><part-list>"
            + MusicXmlText.ScorePart("P1", "Piano") + "</part-list>"
            + MusicXmlText.Part("P1", MusicXmlText.Measure(MusicXmlText.Attrs(4) + MusicXmlText.Note("C", 4, 4))) + "</score-partwise>";
        var issues = new List<string>();
        Score score = Read(xml, issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.Title, Is.EqualTo("My Piece"));
    }

    [Test]
    public void A_Score_Without_Notes_Is_Reported()
    {
        string xml = OnePart(MusicXmlText.Attrs(4) + MusicXmlText.Rest(4));
        var issues = new List<string>();
        Score score = Read(xml, issues);
        Assert.That(score.Notes, Is.Empty);
        Assert.That(string.Join("\n", issues), Does.Contain("no notes"));
    }

    [Test]
    public void Malformed_Input_Reports_And_Never_Throws()
    {
        string good = OnePart(MusicXmlText.Attrs(4) + MusicXmlText.Note("C", 4, 4));
        var cases = new List<string>
        {
            "",
            "not xml at all",
            "<score-partwise><part-list>",                          // truncated
            good.Substring(0, good.Length - 12),                    // cut mid-tag
            "<?xml version=\"1.0\"?><html><body>no</body></html>",   // wrong root
            "<?xml version=\"1.0\"?><score-timewise></score-timewise>",
            OnePart(MusicXmlText.Attrs(4) + "<note><pitch><step>C</step></pitch><duration>4</duration></note>"), // no octave
        };
        foreach (string xml in cases)
        {
            var issues = new List<string>();
            Score? score = null;
            Assert.That(() => score = Read(xml, issues), Throws.Nothing);
            Assert.That(issues, Is.Not.Empty, "case: " + xml.Substring(0, Math.Min(40, xml.Length)));
            Assert.That(score, Is.Not.Null);
        }
    }

    [Test]
    public void A_Damaged_Part_Keeps_The_Notes_Read_Before_It()
    {
        string xml = MusicXmlText.Score(MusicXmlText.ScorePart("P1", "Piano"),
            MusicXmlText.Part("P1",
                "<measure number=\"1\">" + MusicXmlText.Attrs(4) + MusicXmlText.Note("C", 4, 4) + MusicXmlText.Note("D", 4, 4) + "</measure>"
                + "<measure number=\"2\">" + MusicXmlText.Note("E", 4, 4) + "</measure")); // unclosed measure/part/score
        var issues = new List<string>();
        Score score = Read(xml, issues);
        Assert.That(issues, Is.Not.Empty);
        Assert.That(score.Notes.Length, Is.EqualTo(2), "the complete first measure survives");
        Assert.That(score.Notes[0].Pitch, Is.EqualTo(60));
        Assert.That(score.Notes[1].Pitch, Is.EqualTo(62));
    }

    [Test]
    public void Divisions_That_Overflow_Fall_Back_With_A_Diagnostic()
    {
        string xml = MusicXmlText.Score(
            MusicXmlText.ScorePart("P1", "One") + MusicXmlText.ScorePart("P2", "Two"),
            MusicXmlText.Part("P1", MusicXmlText.Measure(MusicXmlText.Attrs(65536) + MusicXmlText.Note("C", 4, 65536)))
            + MusicXmlText.Part("P2", MusicXmlText.Measure(MusicXmlText.Attrs(65537) + MusicXmlText.Note("G", 4, 65537))));
        var issues = new List<string>();
        Score score = Read(xml, issues);
        Assert.That(score.Divisions, Is.EqualTo(65537), "the LCM overflows int, so it falls back to the largest divisions");
        Assert.That(string.Join("\n", issues), Does.Contain("rounding"));
        Assert.That(score.Notes.Length, Is.EqualTo(2));
        Assert.That(score.Notes[0].Duration, Is.EqualTo(65537));
        Assert.That(score.Notes[1].Duration, Is.EqualTo(65537));
    }

    [Test]
    public void A_Compressed_Mxl_Reads()
    {
        string xml = OnePart(MusicXmlText.Attrs(4) + MusicXmlText.Note("C", 4, 4));
        byte[] mxl = MusicXmlText.Mxl(xml);
        var issues = new List<string>();
        Score score = new MusicXmlScoreReader().Read(new MemoryStream(mxl), issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.Notes.Length, Is.EqualTo(1));
        Assert.That(score.Notes[0].Pitch, Is.EqualTo(60));
    }

    [Test]
    public void An_Mxl_Without_A_Container_Falls_Back_To_An_Xml_Entry()
    {
        string xml = OnePart(MusicXmlText.Attrs(4) + MusicXmlText.Note("C", 4, 4));
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
        {
            ZipArchiveEntry root = zip.CreateEntry("score.musicxml");
            using Stream rs = root.Open();
            byte[] rb = MusicXmlText.Bytes(xml);
            rs.Write(rb, 0, rb.Length);
        }
        var issues = new List<string>();
        Score score = new MusicXmlScoreReader().Read(new MemoryStream(ms.ToArray()), issues);
        Assert.That(score.Notes.Length, Is.EqualTo(1));
        Assert.That(string.Join("\n", issues), Does.Contain("container"));
    }

    [Test]
    public void Ode_To_Joy_Plays_Metronomic_At_Expression_Zero()
    {
        var issues = new List<string>();
        Score score = Read(MusicXmlText.OdeToJoy(), issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.Notes.Length, Is.EqualTo(30));
        Assert.That(score.LengthTicks, Is.EqualTo(8 * 4 * 480));
        Assert.That(score.Phrases.Length, Is.EqualTo(2), "a slur over each four-bar phrase");
        var plan = new PerformancePlan(1, 0, 0, 8000);
        Realization made = Performer.Realize(score, plan, issues);
        Assert.That(issues, Is.Empty);
        Assert.That(made.Notes[0].StartSample, Is.EqualTo(0));
        Assert.That(made.Notes[1].StartSample, Is.EqualTo(4000));
        Assert.That(made.Notes[2].StartSample, Is.EqualTo(8000));
        Assert.That(made.Notes[0].Pitch, Is.EqualTo(64));
        Assert.That(made.LengthSamples, Is.EqualTo(8 * 4 * 4000));
    }
}

public class MusicXmlFacadeTests
{
    private static string TempDir()
    {
        string dir = Path.Combine(Path.GetTempPath(), "mondocanto-musicxml-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    [Test]
    public void The_Facade_Selects_MusicXml_By_Extension()
    {
        string dir = TempDir();
        try
        {
            string xml = MusicXmlText.Score(MusicXmlText.ScorePart("P1", "Piano"),
                MusicXmlText.Part("P1", MusicXmlText.Measure(MusicXmlText.Attrs(4) + MusicXmlText.Note("C", 4, 4))));
            foreach (string ext in new[] { ".musicxml", ".xml" })
            {
                string path = Path.Combine(dir, "song" + ext);
                File.WriteAllBytes(path, MusicXmlText.Bytes(xml));
                var issues = new List<string>();
                Score score = ScoreReader.Read(path, issues);
                Assert.That(issues, Is.Empty);
                Assert.That(score.Id, Is.EqualTo("song"));
                Assert.That(score.Notes.Length, Is.EqualTo(1));
            }
            string mxlPath = Path.Combine(dir, "song.mxl");
            File.WriteAllBytes(mxlPath, MusicXmlText.Mxl(xml));
            var mxlIssues = new List<string>();
            Score mxl = ScoreReader.Read(mxlPath, mxlIssues);
            Assert.That(mxlIssues, Is.Empty);
            Assert.That(mxl.Notes.Length, Is.EqualTo(1));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Test]
    public void The_Facade_Selects_MusicXml_By_Root_Element()
    {
        string xml = MusicXmlText.Score(MusicXmlText.ScorePart("P1", "Piano"),
            MusicXmlText.Part("P1", MusicXmlText.Measure(MusicXmlText.Attrs(4) + MusicXmlText.Note("C", 4, 4))));
        var issues = new List<string>();
        Score score = ScoreReader.Read(new MemoryStream(MusicXmlText.Bytes(xml)), issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.Notes.Length, Is.EqualTo(1));

        // A UTF-8 BOM and leading whitespace still sniff as XML.
        byte[] withBom = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(MusicXmlText.Bytes(xml)).ToArray();
        var bomIssues = new List<string>();
        Score bom = ScoreReader.Read(new MemoryStream(withBom), bomIssues);
        Assert.That(bomIssues, Is.Empty);
        Assert.That(bom.Notes.Length, Is.EqualTo(1));
    }

    [Test]
    public void The_Facade_Reads_Utf16_MusicXml()
    {
        string xml = MusicXmlText.Score(MusicXmlText.ScorePart("P1", "Piano"),
            MusicXmlText.Part("P1", MusicXmlText.Measure(MusicXmlText.Attrs(4) + MusicXmlText.Note("C", 4, 4))));
        string body = xml.Substring(xml.IndexOf("?>", StringComparison.Ordinal) + 2);
        byte[] bytes = Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(body)).ToArray();
        var issues = new List<string>();
        Score score = ScoreReader.Read(new MemoryStream(bytes), issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.Notes.Length, Is.EqualTo(1));
        Assert.That(score.Notes[0].Pitch, Is.EqualTo(60));
    }

    [Test]
    public void The_Facade_Selects_Mxl_By_Zip_Magic()
    {
        string xml = MusicXmlText.Score(MusicXmlText.ScorePart("P1", "Piano"),
            MusicXmlText.Part("P1", MusicXmlText.Measure(MusicXmlText.Attrs(4) + MusicXmlText.Note("C", 4, 4))));
        var issues = new List<string>();
        Score score = ScoreReader.Read(new MemoryStream(MusicXmlText.Mxl(xml)), issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.Notes.Length, Is.EqualTo(1));
    }

    [Test]
    public void The_Facade_Still_Reads_Midi()
    {
        var issues = new List<string>();
        Score score = ScoreReader.Read(new MemoryStream(MidiBytes.OdeToJoy()), issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.Notes.Length, Is.EqualTo(30));
    }

    [Test]
    public void The_Facade_Restores_A_Seekable_Streams_Position()
    {
        string xml = MusicXmlText.Score(MusicXmlText.ScorePart("P1", "Piano"),
            MusicXmlText.Part("P1", MusicXmlText.Measure(MusicXmlText.Attrs(4) + MusicXmlText.Note("C", 4, 4))));
        var stream = new MemoryStream(new byte[] { 0, 0, 0, 0 }.Concat(MusicXmlText.Bytes(xml)).ToArray());
        stream.Position = 4;
        var issues = new List<string>();
        Score score = ScoreReader.Read(stream, issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.Notes.Length, Is.EqualTo(1));
    }

    [Test]
    public void Cli_Renders_A_MusicXml_Score()
    {
        string dir = TempDir();
        try
        {
            string path = Path.Combine(dir, "ode.musicxml");
            File.WriteAllText(path, MusicXmlText.OdeToJoy());
            string wav = Path.Combine(dir, "ode.wav");
            var stdout = new StringWriter();
            var stderr = new StringWriter();
            int code = Mondocanto.Cli.Program.Run(new[] { "render", "--out", wav, "--score", path, "--rate", "8000", "--expression", "0" }, stdout, stderr);
            Assert.That(code, Is.EqualTo(0));
            Assert.That(stderr.ToString(), Is.Empty);
            Assert.That(File.Exists(wav), Is.True);
            Assert.That(new FileInfo(wav).Length, Is.EqualTo(44 + 8 * 4 * 4000 * 2));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Test]
    public void Cli_Reports_Diagnostics_And_Still_Renders_A_Playable_Score()
    {
        string dir = TempDir();
        try
        {
            string xml = MusicXmlText.Score(MusicXmlText.ScorePart("P1", "Piano"),
                MusicXmlText.Part("P1", MusicXmlText.Measure(MusicXmlText.Attrs(4)
                    + "<note><grace/><pitch><step>C</step><octave>4</octave></pitch></note>"
                    + MusicXmlText.Note("D", 4, 4))));
            string path = Path.Combine(dir, "grace.musicxml");
            File.WriteAllText(path, xml);
            string wav = Path.Combine(dir, "grace.wav");
            var stdout = new StringWriter();
            var stderr = new StringWriter();
            int code = Mondocanto.Cli.Program.Run(new[] { "render", "--out", wav, "--score", path, "--rate", "8000" }, stdout, stderr);
            Assert.That(code, Is.EqualTo(0));
            Assert.That(stderr.ToString(), Does.Contain("musicxml:"));
            Assert.That(File.Exists(wav), Is.True);
        }
        finally { Directory.Delete(dir, true); }
    }
}

/// <summary>Regressions for the findings of the v0.10.0 Codex review, each reproduced before its fix.</summary>
public class MusicXmlReviewTests
{
    private static Score Read(string xml, List<string> issues) =>
        new MusicXmlScoreReader().Read(new MemoryStream(MusicXmlText.Bytes(xml)), issues);

    private static string OnePart(string measureContent) =>
        MusicXmlText.Score(MusicXmlText.ScorePart("P1", "Piano"),
            MusicXmlText.Part("P1", MusicXmlText.Measure(measureContent)));

    [Test]
    public void Movement_Title_After_Work_Title_Does_Not_Hang()
    {
        string xml = "<?xml version=\"1.0\"?><score-partwise><work><work-title>Suite</work-title></work>"
            + "<movement-title>Prelude</movement-title><part-list>"
            + MusicXmlText.ScorePart("P1", "Piano") + "</part-list>"
            + MusicXmlText.Part("P1", MusicXmlText.Measure(MusicXmlText.Attrs(4) + MusicXmlText.Note("C", 4, 4)))
            + "</score-partwise>";
        var issues = new List<string>();
        Score score = Read(xml, issues);
        Assert.That(score.Notes.Length, Is.EqualTo(1));
        Assert.That(score.Title, Is.EqualTo("Suite"));
    }

    [Test]
    public void A_Short_Last_Voice_Does_Not_Pull_The_Next_Bar_Early()
    {
        string xml = MusicXmlText.Score(MusicXmlText.ScorePart("P1", "Piano"),
            MusicXmlText.Part("P1",
                "<measure number=\"1\">" + MusicXmlText.Attrs(1, 4, 4)
                    + MusicXmlText.Note("C", 4, 4, "<voice>1</voice>")
                    + "<backup><duration>4</duration></backup>"
                    + MusicXmlText.Note("E", 4, 1, "<voice>2</voice>") + "</measure>"
                + "<measure number=\"2\">" + MusicXmlText.Note("D", 4, 1) + "</measure>"));
        var issues = new List<string>();
        Score score = Read(xml, issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.Notes.First(n => n.Pitch == 62).Start, Is.EqualTo(4), "the next downbeat, not the leftover cursor");
    }

    [Test]
    public void Integer_Valued_Decimal_Durations_And_Divisions_Read()
    {
        string xml = OnePart("<attributes><divisions>4.0</divisions></attributes>"
            + "<note><pitch><step>C</step><octave>4</octave></pitch><duration>4.0</duration></note>");
        var issues = new List<string>();
        Score score = Read(xml, issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.Divisions, Is.EqualTo(4));
        Assert.That(score.Notes.Length, Is.EqualTo(1));
        Assert.That(score.Notes[0].Duration, Is.EqualTo(4));
    }

    [Test]
    public void Notation_Ties_Merge_When_No_Sound_Tie()
    {
        string xml = OnePart(MusicXmlText.Attrs(4)
            + MusicXmlText.Note("C", 4, 4, "<notations><tied type=\"start\"/></notations>")
            + MusicXmlText.Note("C", 4, 4, "<notations><tied type=\"stop\"/></notations>"));
        var issues = new List<string>();
        Score score = Read(xml, issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.Notes.Length, Is.EqualTo(1));
        Assert.That(score.Notes[0].Duration, Is.EqualTo(8));
    }

    [Test]
    public void A_Tie_Does_Not_Bridge_A_Rest()
    {
        string xml = OnePart(MusicXmlText.Attrs(4)
            + MusicXmlText.Note("C", 4, 4, "<tie type=\"start\"/>")
            + MusicXmlText.Rest(4)
            + MusicXmlText.Note("C", 4, 4, "<tie type=\"stop\"/>"));
        var issues = new List<string>();
        Score score = Read(xml, issues);
        Assert.That(score.Notes.Length, Is.EqualTo(2), "the rest breaks the tie; two attacks");
    }

    [Test]
    public void Pedal_Events_Are_Ordered_By_Time_Not_Document()
    {
        string xml = OnePart(MusicXmlText.Attrs(1)
            + MusicXmlText.Pedal("start")
            + MusicXmlText.Note("C", 4, 2)
            + MusicXmlText.Pedal("stop")
            + "<backup><duration>2</duration></backup>"
            + MusicXmlText.Pedal("start")
            + MusicXmlText.Note("C", 4, 2));
        var issues = new List<string>();
        Score score = Read(xml, issues);
        Assert.That(score.Pedals.Length, Is.EqualTo(1));
        Assert.That(score.Pedals[0].Start, Is.EqualTo(0));
        Assert.That(score.Pedals[0].End, Is.EqualTo(2));
    }

    [Test]
    public void Sound_Tempo_Directly_In_A_Measure_Reads()
    {
        string xml = OnePart(MusicXmlText.Attrs(4) + "<sound tempo=\"72\"/>" + MusicXmlText.Note("C", 4, 4));
        var issues = new List<string>();
        Score score = Read(xml, issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.TempoBpm, Is.EqualTo(72));
    }

    [Test]
    public void Sound_Tempo_Wins_Over_A_Metronome_In_The_Same_Direction()
    {
        string xml = OnePart(MusicXmlText.Attrs(4)
            + MusicXmlText.Direction("<direction-type><metronome><beat-unit>quarter</beat-unit><per-minute>100</per-minute></metronome></direction-type><sound tempo=\"72\"/>")
            + MusicXmlText.Note("C", 4, 4));
        var issues = new List<string>();
        Score score = Read(xml, issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.TempoBpm, Is.EqualTo(72));
    }

    [Test]
    public void A_Wedge_Ramps_To_The_Dynamic_After_Its_Stop()
    {
        string xml = OnePart(MusicXmlText.Attrs(1)
            + MusicXmlText.Dynamics("p") + MusicXmlText.Wedge("crescendo")
            + MusicXmlText.Note("C", 4, 1) + MusicXmlText.Note("D", 4, 1)
            + MusicXmlText.Wedge("stop")
            + MusicXmlText.Note("E", 4, 1)
            + MusicXmlText.Dynamics("f")
            + MusicXmlText.Note("F", 4, 1));
        var issues = new List<string>();
        Score score = Read(xml, issues);
        Assert.That(issues, Is.Empty);
        PhraseMark ramp = score.Phrases.First(p => p.Start == 0 && p.End == 2);
        Assert.That(ramp.DynamicFromPerMille, Is.EqualTo(600));
        Assert.That(ramp.DynamicToPerMille, Is.EqualTo(1200), "the hairpin reaches the f written after its stop");
    }

    [Test]
    public void Voice_Ids_Are_Unique_Across_Parts()
    {
        string xml = MusicXmlText.Score(
            MusicXmlText.ScorePart("P1", "One") + MusicXmlText.ScorePart("P1-v2", "Two"),
            MusicXmlText.Part("P1", MusicXmlText.Measure(MusicXmlText.Attrs(4)
                + MusicXmlText.Note("C", 4, 4, "<voice>1</voice>")
                + MusicXmlText.Note("E", 4, 4, "<voice>2</voice>")))
            + MusicXmlText.Part("P1-v2", MusicXmlText.Measure(MusicXmlText.Attrs(4) + MusicXmlText.Note("G", 4, 4))));
        var issues = new List<string>();
        Score score = Read(xml, issues);
        Assert.That(score.Voices.Select(v => v.Id).Distinct().Count(), Is.EqualTo(score.Voices.Length));
        Performer.Realize(score, new PerformancePlan(1, 0, 0, 1000), issues);
        Assert.That(issues, Is.Empty, "no duplicate-id refusal");
    }

    [Test]
    public void An_Mxl_With_A_Stale_Rootfile_Falls_Back_To_An_Xml_Entry()
    {
        string xml = OnePart(MusicXmlText.Attrs(4) + MusicXmlText.Note("C", 4, 4));
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
        {
            ZipArchiveEntry container = zip.CreateEntry("META-INF/container.xml");
            using (Stream cs = container.Open())
            {
                byte[] cb = MusicXmlText.Bytes("<?xml version=\"1.0\"?><container><rootfiles>"
                    + "<rootfile full-path=\"old.musicxml\"/></rootfiles></container>");
                cs.Write(cb, 0, cb.Length);
            }
            ZipArchiveEntry root = zip.CreateEntry("new.musicxml");
            using Stream rs = root.Open();
            byte[] rb = MusicXmlText.Bytes(xml);
            rs.Write(rb, 0, rb.Length);
        }
        var issues = new List<string>();
        Score score = new MusicXmlScoreReader().Read(new MemoryStream(ms.ToArray()), issues);
        Assert.That(score.Notes.Length, Is.EqualTo(1), "the playable entry is still read");
    }

    [Test]
    public void The_Facade_Reads_Bomless_Utf16BE()
    {
        string xml = MusicXmlText.Score(MusicXmlText.ScorePart("P1", "Piano"),
            MusicXmlText.Part("P1", MusicXmlText.Measure(MusicXmlText.Attrs(4) + MusicXmlText.Note("C", 4, 4))));
        string body = xml.Substring(xml.IndexOf("?>", StringComparison.Ordinal) + 2);
        byte[] bytes = Encoding.BigEndianUnicode.GetBytes(body);
        var issues = new List<string>();
        Score score = ScoreReader.Read(new MemoryStream(bytes), issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.Notes.Length, Is.EqualTo(1));
    }
}