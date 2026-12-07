// Copyright 2026 🪿 MAXIMUM GOOSE LABORATORY
// SPDX-License-Identifier: Apache-2.0

using Mondocanto;

namespace Mondocanto.Tests;

/// <summary>Hand-built Standard MIDI File bytes for the reader tests. No downloads, no fixtures on disk.</summary>
internal static class MidiBytes
{
    public static byte[] Concat(params byte[][] parts)
    {
        var all = new List<byte>();
        foreach (byte[] part in parts) all.AddRange(part);
        return all.ToArray();
    }

    public static byte[] Header(int format, int tracks, int division) => new byte[]
    {
        (byte)'M', (byte)'T', (byte)'h', (byte)'d', 0, 0, 0, 6,
        (byte)(format >> 8), (byte)format, (byte)(tracks >> 8), (byte)tracks,
        (byte)(division >> 8), (byte)division,
    };

    public static byte[] Chunk(string type, byte[] payload)
    {
        var head = new byte[]
        {
            (byte)type[0], (byte)type[1], (byte)type[2], (byte)type[3],
            (byte)(payload.Length >> 24), (byte)(payload.Length >> 16), (byte)(payload.Length >> 8), (byte)payload.Length,
        };
        return Concat(head, payload);
    }

    public static byte[] File(int format, int division, params byte[][] tracks)
    {
        var parts = new List<byte[]> { Header(format, tracks.Length, division) };
        foreach (byte[] track in tracks) parts.Add(Chunk("MTrk", track));
        return Concat(parts.ToArray());
    }

    public static void Delta(List<byte> dst, long value)
    {
        if (value < 0) throw new ArgumentOutOfRangeException(nameof(value));
        var stack = new Stack<byte>();
        stack.Push((byte)(value & 0x7F));
        value >>= 7;
        while (value > 0)
        {
            stack.Push((byte)(0x80 | (value & 0x7F)));
            value >>= 7;
        }
        while (stack.Count > 0) dst.Add(stack.Pop());
    }

    public static byte[] Ev(long delta, params byte[] body)
    {
        var dst = new List<byte>();
        Delta(dst, delta);
        dst.AddRange(body);
        return dst.ToArray();
    }

    public static byte[] On(long delta, int channel, int pitch, int velocity) => Ev(delta, (byte)(0x90 | channel), (byte)pitch, (byte)velocity);
    public static byte[] Off(long delta, int channel, int pitch) => Ev(delta, (byte)(0x80 | channel), (byte)pitch, 64);
    public static byte[] Cc(long delta, int channel, int controller, int value) => Ev(delta, (byte)(0xB0 | channel), (byte)controller, (byte)value);
    public static byte[] Program(long delta, int channel, int program) => Ev(delta, (byte)(0xC0 | channel), (byte)program);
    public static byte[] Tempo(long delta, int microsecondsPerQuarter) => Ev(delta, 0xFF, 0x51, 0x03,
        (byte)(microsecondsPerQuarter >> 16), (byte)(microsecondsPerQuarter >> 8), (byte)microsecondsPerQuarter);
    public static byte[] TimeSig(long delta, int numerator, int denominatorPower) => Ev(delta, 0xFF, 0x58, 0x04,
        (byte)numerator, (byte)denominatorPower, 24, 8);
    public static byte[] End(long delta = 0) => Ev(delta, 0xFF, 0x2F, 0x00);

    /// <summary>
    /// Ode to Joy (Beethoven, public domain), the melody's first eight bars in C major.
    /// 480 ticks per quarter, 120 bpm, 4/4, one piano voice on channel 0.
    /// </summary>
    public static byte[] OdeToJoy()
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
        var track = new List<byte>();
        track.AddRange(Tempo(0, 500000));
        track.AddRange(TimeSig(0, 4, 2));
        track.AddRange(Program(0, 0, 0));
        long previousEnd = 0;
        long tick = 0;
        foreach ((int pitch, int ticks) in melody)
        {
            track.AddRange(On(tick - previousEnd, 0, pitch, 90));
            track.AddRange(Off(ticks, 0, pitch));
            tick += ticks;
            previousEnd = tick;
        }
        track.AddRange(End());
        return File(0, q, track.ToArray());
    }
}

public class MidiParserTests
{
    private static Score Read(byte[] bytes, List<string> issues) => new MidiScoreReader().Read(new MemoryStream(bytes), issues);

    [Test]
    public void Minimal_Format0_Reads_One_Piano_Note()
    {
        byte[] midi = MidiBytes.File(0, 480, MidiBytes.Concat(
            MidiBytes.Tempo(0, 500000), MidiBytes.TimeSig(0, 4, 2),
            MidiBytes.On(0, 0, 60, 90), MidiBytes.Off(480, 0, 60), MidiBytes.End()));
        var issues = new List<string>();
        Score score = Read(midi, issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.Divisions, Is.EqualTo(480));
        Assert.That(score.TempoBpm, Is.EqualTo(120));
        Assert.That(score.BeatsPerBar, Is.EqualTo(4));
        Assert.That(score.LengthTicks, Is.EqualTo(480));
        Assert.That(score.Voices.Length, Is.EqualTo(1));
        Assert.That(score.Voices[0].Timbre, Is.EqualTo(Timbre.Piano));
        Assert.That(score.Voices[0].EnterAtLevel, Is.EqualTo(0));
        Assert.That(score.Voices[0].Priority, Is.EqualTo(0));
        Assert.That(score.Voices[0].Hand, Is.EqualTo(PianoHand.Auto));
        Assert.That(score.Notes.Length, Is.EqualTo(1));
        ScoreNote note = score.Notes[0];
        Assert.That(note.Voice, Is.EqualTo(0));
        Assert.That(note.Pitch, Is.EqualTo(60));
        Assert.That(note.Start, Is.EqualTo(0));
        Assert.That(note.Duration, Is.EqualTo(480));
        Assert.That(note.Velocity, Is.EqualTo(90));
        Assert.That(note.Articulation, Is.EqualTo(Articulation.Sustain));
        Assert.That(score.Phrases, Is.Empty);
        Assert.That(score.TempoMarks, Is.Empty);
        Assert.That(score.Pedals, Is.Empty);
    }

    [Test]
    public void Defaults_Without_Tempo_Or_Time_Signature()
    {
        byte[] midi = MidiBytes.File(0, 96, MidiBytes.Concat(
            MidiBytes.On(0, 0, 60, 80), MidiBytes.Off(96, 0, 60), MidiBytes.End()));
        var issues = new List<string>();
        Score score = Read(midi, issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.TempoBpm, Is.EqualTo(120));
        Assert.That(score.BeatsPerBar, Is.EqualTo(4));
    }

    [Test]
    public void Running_Status_And_Velocity_Zero_Note_Off()
    {
        // After the first note-on the status byte is omitted; a note-on with velocity 0 releases.
        byte[] track = MidiBytes.Concat(
            MidiBytes.On(0, 0, 60, 90),
            MidiBytes.Ev(480, 60, 0),
            MidiBytes.Ev(0, 62, 80),
            MidiBytes.Ev(480, 62, 0),
            MidiBytes.End());
        var issues = new List<string>();
        Score score = Read(MidiBytes.File(0, 480, track), issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.Notes.Length, Is.EqualTo(2));
        Assert.That(score.Notes[0].Pitch, Is.EqualTo(60));
        Assert.That(score.Notes[0].Duration, Is.EqualTo(480));
        Assert.That(score.Notes[1].Pitch, Is.EqualTo(62));
        Assert.That(score.Notes[1].Start, Is.EqualTo(480));
        Assert.That(score.Notes[1].Velocity, Is.EqualTo(80));
    }

    [Test]
    public void Variable_Length_Deltas_Span_Three_Bytes()
    {
        byte[] track = MidiBytes.Concat(
            MidiBytes.On(16384, 0, 60, 90), MidiBytes.Off(1, 0, 60), MidiBytes.End());
        var issues = new List<string>();
        Score score = Read(MidiBytes.File(0, 480, track), issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.Notes[0].Start, Is.EqualTo(16384));
        Assert.That(score.Notes[0].Duration, Is.EqualTo(1));
    }

    [Test]
    public void Format1_Gives_One_Voice_Per_Note_Track()
    {
        byte[] conductor = MidiBytes.Concat(MidiBytes.Tempo(0, 500000), MidiBytes.TimeSig(0, 3, 2), MidiBytes.End());
        byte[] piano = MidiBytes.Concat(MidiBytes.Program(0, 0, 0),
            MidiBytes.On(0, 0, 60, 90), MidiBytes.Off(480, 0, 60), MidiBytes.End());
        byte[] strings = MidiBytes.Concat(MidiBytes.Program(0, 1, 48),
            MidiBytes.On(0, 1, 67, 70), MidiBytes.Off(480, 1, 67), MidiBytes.End());
        var issues = new List<string>();
        Score score = Read(MidiBytes.File(1, 480, conductor, piano, strings), issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.Voices.Length, Is.EqualTo(2), "the tempo track carries no notes and gets no voice");
        Assert.That(score.Voices[0].Timbre, Is.EqualTo(Timbre.Piano));
        Assert.That(score.Voices[1].Timbre, Is.EqualTo(Timbre.Strings));
        Assert.That(score.BeatsPerBar, Is.EqualTo(3));
        Assert.That(score.Notes.Length, Is.EqualTo(2));
        Assert.That(score.Notes[0].Voice, Is.EqualTo(0));
        Assert.That(score.Notes[1].Voice, Is.EqualTo(1));
        Assert.That(score.LengthTicks, Is.EqualTo(480));
    }

    [Test]
    public void Format0_Gives_One_Voice_Per_Channel()
    {
        byte[] track = MidiBytes.Concat(
            MidiBytes.Program(0, 0, 0), MidiBytes.Program(0, 1, 40),
            MidiBytes.On(0, 0, 60, 90), MidiBytes.On(0, 1, 67, 70),
            MidiBytes.Off(480, 0, 60), MidiBytes.Off(480, 1, 67), MidiBytes.End());
        var issues = new List<string>();
        Score score = Read(MidiBytes.File(0, 480, track), issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.Voices.Length, Is.EqualTo(2));
        Assert.That(score.Voices[0].Timbre, Is.EqualTo(Timbre.Piano));
        Assert.That(score.Voices[1].Timbre, Is.EqualTo(Timbre.Strings));
        Assert.That(score.Notes[0].Voice, Is.EqualTo(0));
        Assert.That(score.Notes[1].Voice, Is.EqualTo(1));
    }

    [Test]
    public void Same_Pitch_Overlaps_Pair_Oldest_On_With_Oldest_Off()
    {
        byte[] track = MidiBytes.Concat(
            MidiBytes.On(0, 0, 60, 90), MidiBytes.On(2, 0, 60, 80),
            MidiBytes.Off(2, 0, 60), MidiBytes.Off(2, 0, 60), MidiBytes.End());
        var issues = new List<string>();
        Score score = Read(MidiBytes.File(0, 4, track), issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.Notes.Length, Is.EqualTo(2));
        Assert.That(score.Notes[0].Start, Is.EqualTo(0));
        Assert.That(score.Notes[0].Duration, Is.EqualTo(4));
        Assert.That(score.Notes[0].Velocity, Is.EqualTo(90));
        Assert.That(score.Notes[1].Start, Is.EqualTo(2));
        Assert.That(score.Notes[1].Duration, Is.EqualTo(4));
        Assert.That(score.Notes[1].Velocity, Is.EqualTo(80));
    }

    [Test]
    public void A_Note_Off_Without_A_Note_On_Is_Ignored()
    {
        byte[] track = MidiBytes.Concat(
            MidiBytes.Off(0, 0, 60), MidiBytes.On(0, 0, 60, 90), MidiBytes.Off(4, 0, 60), MidiBytes.End());
        var issues = new List<string>();
        Score score = Read(MidiBytes.File(0, 4, track), issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.Notes.Length, Is.EqualTo(1));
    }

    [Test]
    public void An_Unreleased_Note_Is_Held_To_The_Track_End_With_A_Diagnostic()
    {
        byte[] track = MidiBytes.Concat(MidiBytes.On(0, 0, 60, 90), MidiBytes.End(4));
        var issues = new List<string>();
        Score score = Read(MidiBytes.File(0, 4, track), issues);
        Assert.That(issues.Count, Is.EqualTo(1));
        Assert.That(issues[0], Does.Contain("never released"));
        Assert.That(score.Notes.Length, Is.EqualTo(1));
        Assert.That(score.Notes[0].Duration, Is.EqualTo(4));
        Assert.That(score.LengthTicks, Is.EqualTo(4));
    }

    [Test]
    public void Tempo_Changes_Become_Per_Mille_Spans()
    {
        byte[] track = MidiBytes.Concat(
            MidiBytes.Tempo(0, 500000),
            MidiBytes.On(0, 0, 60, 90), MidiBytes.Off(4, 0, 60),
            MidiBytes.Tempo(0, 1000000),
            MidiBytes.On(0, 0, 62, 90), MidiBytes.Off(4, 0, 62), MidiBytes.End());
        var issues = new List<string>();
        Score score = Read(MidiBytes.File(0, 4, track), issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.TempoBpm, Is.EqualTo(120));
        Assert.That(score.TempoMarks.Length, Is.EqualTo(1));
        Assert.That(score.TempoMarks[0].Start, Is.EqualTo(4));
        Assert.That(score.TempoMarks[0].End, Is.EqualTo(8));
        Assert.That(score.TempoMarks[0].FromPerMille, Is.EqualTo(500));
        Assert.That(score.TempoMarks[0].ToPerMille, Is.EqualTo(500));

        // The page plays it: at 120 bpm and 4 divisions a tick is 125 samples at rate 1000,
        // so the second attack lands at 500 and the half-speed bar takes another 1000.
        var plan = new PerformancePlan(1, 0, 0, 1000);
        Realization made = Performer.Realize(score, plan, issues);
        Assert.That(issues, Is.Empty);
        Assert.That(made.Notes.Length, Is.EqualTo(2));
        Assert.That(made.Notes[1].StartSample, Is.EqualTo(500));
        Assert.That(made.LengthSamples, Is.EqualTo(1500));
    }

    [Test]
    public void Repeated_Tempo_Events_Do_Not_Make_Marks()
    {
        byte[] track = MidiBytes.Concat(
            MidiBytes.Tempo(0, 500000), MidiBytes.Tempo(4, 500000),
            MidiBytes.On(0, 0, 60, 90), MidiBytes.Off(8, 0, 60), MidiBytes.End());
        var issues = new List<string>();
        Score score = Read(MidiBytes.File(0, 4, track), issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.TempoMarks, Is.Empty);
    }

    [Test]
    public void Tempo_Marks_Come_From_Every_Track_In_Time_Order()
    {
        byte[] conductor = MidiBytes.Concat(MidiBytes.Tempo(0, 500000), MidiBytes.Tempo(8, 250000), MidiBytes.End());
        byte[] piano = MidiBytes.Concat(
            MidiBytes.On(0, 0, 60, 90), MidiBytes.Off(4, 0, 60),
            MidiBytes.On(0, 0, 62, 90), MidiBytes.Off(8, 0, 62), MidiBytes.End());
        var issues = new List<string>();
        Score score = Read(MidiBytes.File(1, 4, conductor, piano), issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.TempoBpm, Is.EqualTo(120));
        Assert.That(score.TempoMarks.Length, Is.EqualTo(1));
        Assert.That(score.TempoMarks[0].Start, Is.EqualTo(8));
        Assert.That(score.TempoMarks[0].End, Is.EqualTo(12));
        Assert.That(score.TempoMarks[0].FromPerMille, Is.EqualTo(2000));
    }

    [Test]
    public void Cc64_Becomes_Pedal_Windows()
    {
        byte[] track = MidiBytes.Concat(
            MidiBytes.Cc(0, 0, 64, 127),
            MidiBytes.On(0, 0, 60, 90), MidiBytes.Off(4, 0, 60),
            MidiBytes.Cc(4, 0, 64, 0),
            MidiBytes.Cc(0, 0, 64, 64),
            MidiBytes.On(0, 0, 62, 90), MidiBytes.Off(4, 0, 62),
            MidiBytes.Cc(4, 0, 64, 63),
            MidiBytes.End());
        var issues = new List<string>();
        Score score = Read(MidiBytes.File(0, 4, track), issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.Pedals.Length, Is.EqualTo(2));
        Assert.That(score.Pedals[0].Start, Is.EqualTo(0));
        Assert.That(score.Pedals[0].End, Is.EqualTo(8));
        Assert.That(score.Pedals[0].Voice, Is.EqualTo(0));
        Assert.That(score.Pedals[1].Start, Is.EqualTo(8));
        Assert.That(score.Pedals[1].End, Is.EqualTo(16));
    }

    [Test]
    public void A_Pedal_Still_Down_At_The_End_Rings_Past_The_Last_Release()
    {
        byte[] track = MidiBytes.Concat(
            MidiBytes.Cc(0, 0, 64, 127),
            MidiBytes.On(0, 0, 60, 90), MidiBytes.Off(4, 0, 60), MidiBytes.End());
        var issues = new List<string>();
        Score score = Read(MidiBytes.File(0, 4, track), issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.LengthTicks, Is.EqualTo(4));
        Assert.That(score.Pedals.Length, Is.EqualTo(1));
        Assert.That(score.Pedals[0].Start, Is.EqualTo(0));
        Assert.That(score.Pedals[0].End, Is.GreaterThan(4), "the last release falls inside the window");

        var plan = new PerformancePlan(1, 0, 0, 1000);
        Realization made = Performer.Realize(score, plan, issues);
        Assert.That(issues, Is.Empty);
        // 120 bpm, 4 divisions, rate 1000: a tick is 125 samples. The key release is tick 4
        // (500 samples); the open pedal rings to tick 5, so the note ends at 625, not 500.
        Assert.That(made.Notes[0].EndSample, Is.EqualTo(625));
        Assert.That(made.LengthSamples, Is.EqualTo(625));
    }

    [Test]
    public void Sustain_On_A_Non_Piano_Voice_Is_Reported_Not_Mapped()
    {
        byte[] track = MidiBytes.Concat(
            MidiBytes.Program(0, 0, 40),
            MidiBytes.Cc(0, 0, 64, 127),
            MidiBytes.On(0, 0, 60, 90), MidiBytes.Off(4, 0, 60),
            MidiBytes.Cc(4, 0, 64, 0), MidiBytes.End());
        var issues = new List<string>();
        Score score = Read(MidiBytes.File(0, 4, track), issues);
        Assert.That(score.Pedals, Is.Empty);
        Assert.That(issues.Count, Is.EqualTo(1));
        Assert.That(issues[0], Does.Contain("pedal"));
    }

    [TestCase(0, Timbre.Piano)]
    [TestCase(7, Timbre.Piano)]
    [TestCase(8, Timbre.Bell)]
    [TestCase(15, Timbre.Bell)]
    [TestCase(16, Timbre.Strings)]
    [TestCase(24, Timbre.Piano)]
    [TestCase(32, Timbre.Piano)]
    [TestCase(40, Timbre.Strings)]
    [TestCase(45, Timbre.Piano)]
    [TestCase(46, Timbre.Piano)]
    [TestCase(48, Timbre.Strings)]
    [TestCase(56, Timbre.Horn)]
    [TestCase(60, Timbre.Horn)]
    [TestCase(64, Timbre.Horn)]
    [TestCase(73, Timbre.Horn)]
    [TestCase(80, Timbre.Horn)]
    [TestCase(88, Timbre.Strings)]
    [TestCase(96, Timbre.Bell)]
    [TestCase(104, Timbre.Piano)]
    [TestCase(109, Timbre.Horn)]
    [TestCase(110, Timbre.Strings)]
    [TestCase(112, Timbre.Bell)]
    [TestCase(127, Timbre.Bell)]
    public void GeneralMidi_Programs_Map_To_The_Four_Timbres(int program, Timbre expected)
    {
        Assert.That(ScoreMapping.TimbreForProgram(program), Is.EqualTo(expected));
        byte[] track = MidiBytes.Concat(
            MidiBytes.Program(0, 0, program),
            MidiBytes.On(0, 0, 60, 90), MidiBytes.Off(4, 0, 60), MidiBytes.End());
        var issues = new List<string>();
        Score score = Read(MidiBytes.File(0, 4, track), issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.Voices[0].Timbre, Is.EqualTo(expected));
    }

    [Test]
    public void The_Percussion_Channel_Reads_As_Bells()
    {
        byte[] track = MidiBytes.Concat(
            MidiBytes.Program(0, 9, 0),
            MidiBytes.On(0, 9, 36, 90), MidiBytes.Off(4, 9, 36), MidiBytes.End());
        var issues = new List<string>();
        Score score = Read(MidiBytes.File(0, 4, track), issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.Voices[0].Timbre, Is.EqualTo(Timbre.Bell));
    }

    [Test]
    public void Smpte_Division_Is_Reported_Not_Guessed()
    {
        byte[] midi = MidiBytes.File(0, unchecked((int)0xE728), MidiBytes.Concat(
            MidiBytes.On(0, 0, 60, 90), MidiBytes.Off(40, 0, 60), MidiBytes.End()));
        var issues = new List<string>();
        Score score = Read(midi, issues);
        Assert.That(issues.Count, Is.GreaterThan(0));
        Assert.That(string.Join("\n", issues), Does.Contain("SMPTE"));
        Assert.That(score.Divisions, Is.EqualTo(0));
        var plan = new PerformancePlan(1, 0, 0, 1000);
        Performer.Realize(score, plan, issues);
        Assert.That(string.Join("\n", issues), Does.Contain("divisions"));
    }

    [Test]
    public void Malformed_Input_Reports_And_Never_Throws()
    {
        byte[] goodTrack = MidiBytes.Concat(MidiBytes.On(0, 0, 60, 90), MidiBytes.Off(4, 0, 60), MidiBytes.End());
        byte[] good = MidiBytes.File(0, 4, goodTrack);
        var cases = new List<byte[]>
        {
            Array.Empty<byte>(),
            new byte[] { (byte)'R', (byte)'I', (byte)'F', (byte)'F', 0, 0, 0, 0 },
            good.Take(11).ToArray(),                                    // header cut mid-field
            good.Take(good.Length - 3).ToArray(),                       // track cut mid-event
            MidiBytes.Concat(MidiBytes.Header(0, 1, 4), new byte[] { (byte)'M', (byte)'T', (byte)'r', (byte)'k', 0, 0, 0, 99 }, goodTrack),
            MidiBytes.File(0, 4, MidiBytes.Concat(MidiBytes.Ev(0, 0x90, 60, 0x80), MidiBytes.End())), // data byte with bit 7
            MidiBytes.File(0, 4, MidiBytes.Ev(0, 0xFF, 0x51, 0x03, 0x07, 0xA1)), // truncated tempo meta at the track end
            MidiBytes.File(0, 4, MidiBytes.Concat(new byte[] { 0xFF, 0xFF, 0xFF, 0xFF, 0x7F }, MidiBytes.On(0, 0, 60, 90), MidiBytes.End())), // five-byte VLQ
            MidiBytes.File(0, 4, MidiBytes.Concat(new byte[] { 0x00, 60, 90 }, MidiBytes.End())), // data without running status
            MidiBytes.File(0, 0, goodTrack),                            // zero divisions
        };
        foreach (byte[] bytes in cases)
        {
            var issues = new List<string>();
            Score? score = null;
            Assert.That(() => score = Read(bytes, issues), Throws.Nothing);
            Assert.That(issues, Is.Not.Empty, "case of " + bytes.Length + " bytes");
            Assert.That(score, Is.Not.Null);
        }
    }

    [Test]
    public void A_Truncated_Track_Keeps_The_Notes_It_Read()
    {
        byte[] track = MidiBytes.Concat(
            MidiBytes.On(0, 0, 60, 90), MidiBytes.Off(4, 0, 60),
            MidiBytes.On(0, 0, 62, 90), MidiBytes.Off(4, 0, 62));
        byte[] midi = MidiBytes.Concat(MidiBytes.Header(0, 1, 4),
            MidiBytes.Chunk("MTrk", track.Take(track.Length - 6).ToArray()));
        var issues = new List<string>();
        Score score = Read(midi, issues);
        Assert.That(issues, Is.Not.Empty);
        Assert.That(score.Notes.Length, Is.EqualTo(1), "the complete first note survives");
        Assert.That(score.Notes[0].Pitch, Is.EqualTo(60));
    }

    [Test]
    public void A_File_Without_Notes_Is_Reported()
    {
        byte[] midi = MidiBytes.File(0, 4, MidiBytes.Concat(MidiBytes.Tempo(0, 500000), MidiBytes.End()));
        var issues = new List<string>();
        Score score = Read(midi, issues);
        Assert.That(issues.Count, Is.EqualTo(1));
        Assert.That(issues[0], Does.Contain("no notes"));
        Assert.That(score.Notes, Is.Empty);
        Assert.That(score.LengthTicks, Is.EqualTo(0));
    }

    [Test]
    public void Missing_End_Of_Track_Is_Reported()
    {
        byte[] track = MidiBytes.Concat(MidiBytes.On(0, 0, 60, 90), MidiBytes.Off(4, 0, 60));
        var issues = new List<string>();
        Score score = Read(MidiBytes.File(0, 4, track), issues);
        Assert.That(issues.Count, Is.EqualTo(1));
        Assert.That(issues[0], Does.Contain("end-of-track"));
        Assert.That(score.Notes.Length, Is.EqualTo(1));
    }

    [Test]
    public void Unknown_Chunks_Are_Skipped()
    {
        byte[] midi = MidiBytes.Concat(
            MidiBytes.Header(0, 1, 4),
            MidiBytes.Chunk("XYZW", new byte[] { 1, 2, 3 }),
            MidiBytes.Chunk("MTrk", MidiBytes.Concat(MidiBytes.On(0, 0, 60, 90), MidiBytes.Off(4, 0, 60), MidiBytes.End())));
        var issues = new List<string>();
        Score score = Read(midi, issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.Notes.Length, Is.EqualTo(1));
    }
}

public class ScoreReaderFacadeTests
{
    [Test]
    public void Reads_A_Midi_File_And_Names_It_After_The_Path()
    {
        string dir = Path.Combine(Path.GetTempPath(), "mondocanto-score-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string path = Path.Combine(dir, "ode-to-joy.mid");
            File.WriteAllBytes(path, MidiBytes.OdeToJoy());
            var issues = new List<string>();
            Score score = ScoreReader.Read(path, issues);
            Assert.That(issues, Is.Empty);
            Assert.That(score.Id, Is.EqualTo("ode-to-joy"));
            Assert.That(score.Notes.Length, Is.EqualTo(30));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Test]
    public void An_Unknown_Format_Is_Reported_Not_Thrown()
    {
        string dir = Path.Combine(Path.GetTempPath(), "mondocanto-score-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string path = Path.Combine(dir, "song.xyz");
            File.WriteAllBytes(path, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
            var issues = new List<string>();
            Score? score = null;
            Assert.That(() => score = ScoreReader.Read(path, issues), Throws.Nothing);
            Assert.That(issues, Is.Not.Empty);
            Assert.That(score!.Notes, Is.Empty);

            var streamIssues = new List<string>();
            Score fromStream = ScoreReader.Read(new MemoryStream(new byte[] { 9, 9, 9, 9 }), streamIssues);
            Assert.That(streamIssues, Is.Not.Empty);
            Assert.That(fromStream.Notes, Is.Empty);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}

public class ScoreInputCliTests
{
    private static Realization Play(Score score, int expression, int rate)
    {
        var issues = new List<string>();
        Realization made = Performer.Realize(score, new PerformancePlan(1, 0, expression, rate), issues);
        Assert.That(issues, Is.Empty);
        return made;
    }

    [Test]
    public void Ode_To_Joy_Plays_Metronomic_At_Expression_Zero()
    {
        var issues = new List<string>();
        Score score = new MidiScoreReader().Read(new MemoryStream(MidiBytes.OdeToJoy()), issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.Notes.Length, Is.EqualTo(30));
        Assert.That(score.LengthTicks, Is.EqualTo(8 * 4 * 480));
        Realization made = Play(score, 0, 8000);
        // 120 bpm, 480 divisions: one quarter is half a second, 4000 samples at rate 8000.
        Assert.That(made.Notes[0].StartSample, Is.EqualTo(0));
        Assert.That(made.Notes[1].StartSample, Is.EqualTo(4000));
        Assert.That(made.Notes[2].StartSample, Is.EqualTo(8000));
        Assert.That(made.Notes[3].StartSample, Is.EqualTo(12000));
        Assert.That(made.Notes[0].Pitch, Is.EqualTo(64));
        Assert.That(made.LengthSamples, Is.EqualTo(8 * 4 * 4000));
    }

    [Test]
    public void Cli_Score_Renders_The_External_File()
    {
        string dir = Path.Combine(Path.GetTempPath(), "mondocanto-score-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string midi = Path.Combine(dir, "ode.mid");
            File.WriteAllBytes(midi, MidiBytes.OdeToJoy());
            string wav = Path.Combine(dir, "ode.wav");
            var stdout = new StringWriter();
            var stderr = new StringWriter();
            int code = Mondocanto.Cli.Program.Run(new[] { "render", "--out", wav, "--score", midi, "--rate", "8000", "--expression", "0" }, stdout, stderr);
            Assert.That(code, Is.EqualTo(0));
            Assert.That(stderr.ToString(), Is.Empty);
            Assert.That(File.Exists(wav), Is.True);
            Assert.That(new FileInfo(wav).Length, Is.EqualTo(44 + 8 * 4 * 4000 * 2));

            // --score overrides the repertoire even when --piece names another piece.
            string wav2 = Path.Combine(dir, "ode2.wav");
            code = Mondocanto.Cli.Program.Run(new[] { "render", "--out", wav2, "--score", midi, "--piece", "strings", "--rate", "8000", "--expression", "0" }, stdout, stderr);
            Assert.That(code, Is.EqualTo(0));
            Assert.That(new FileInfo(wav2).Length, Is.EqualTo(new FileInfo(wav).Length));

            // --seconds still works: two seconds at 8000 Hz.
            string wav3 = Path.Combine(dir, "ode3.wav");
            code = Mondocanto.Cli.Program.Run(new[] { "render", "--out", wav3, "--score", midi, "--rate", "8000", "--seconds", "2" }, stdout, stderr);
            Assert.That(code, Is.EqualTo(0));
            Assert.That(new FileInfo(wav3).Length, Is.EqualTo(44 + 16000 * 2));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Test]
    public void Cli_Score_Reports_Diagnostics_And_Refuses_An_Unplayable_Score()
    {
        string dir = Path.Combine(Path.GetTempPath(), "mondocanto-score-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            // A truncated but playable file: the diagnostic prints and the file is still written.
            byte[] good = MidiBytes.OdeToJoy();
            string cut = Path.Combine(dir, "cut.mid");
            File.WriteAllBytes(cut, good.Take(good.Length - 3).ToArray());
            string wav = Path.Combine(dir, "cut.wav");
            var stdout = new StringWriter();
            var stderr = new StringWriter();
            int code = Mondocanto.Cli.Program.Run(new[] { "render", "--out", wav, "--score", cut, "--rate", "8000" }, stdout, stderr);
            Assert.That(code, Is.EqualTo(0));
            Assert.That(stderr.ToString(), Does.Contain("midi:"));
            Assert.That(File.Exists(wav), Is.True);

            // SMPTE time cannot be mapped to ticks: the score is refused.
            string smpte = Path.Combine(dir, "smpte.mid");
            File.WriteAllBytes(smpte, MidiBytes.File(0, unchecked((int)0xE728), MidiBytes.Concat(
                MidiBytes.On(0, 0, 60, 90), MidiBytes.Off(40, 0, 60), MidiBytes.End())));
            string wav2 = Path.Combine(dir, "smpte.wav");
            code = Mondocanto.Cli.Program.Run(new[] { "render", "--out", wav2, "--score", smpte, "--rate", "8000" }, stdout, stderr);
            Assert.That(code, Is.EqualTo(1));
            Assert.That(stderr.ToString(), Does.Contain("SMPTE"));
            Assert.That(File.Exists(wav2), Is.False);

            Assert.Throws<ArgumentException>(() => Mondocanto.Cli.Program.Run(new[] { "render", "--out", Path.Combine(dir, "x.wav"), "--score" }, stdout, stderr));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Test]
    public void Cli_Score_Loops_With_Seconds_And_Takes_Changes()
    {
        string dir = Path.Combine(Path.GetTempPath(), "mondocanto-score-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string midi = Path.Combine(dir, "ode.mid");
            File.WriteAllBytes(midi, MidiBytes.OdeToJoy());
            var stdout = new StringWriter();
            var stderr = new StringWriter();
            // The piece is 16 seconds at 8000 Hz; 20 seconds loops back into it.
            string wav = Path.Combine(dir, "loop.wav");
            int code = Mondocanto.Cli.Program.Run(new[] { "render", "--out", wav, "--score", midi, "--rate", "8000", "--seconds", "20" }, stdout, stderr);
            Assert.That(code, Is.EqualTo(0));
            Assert.That(new FileInfo(wav).Length, Is.EqualTo(44 + 20 * 8000 * 2));

            // A bar-line change on the external score renders one pass to the piece's end.
            string wav2 = Path.Combine(dir, "change.wav");
            code = Mondocanto.Cli.Program.Run(new[] { "render", "--out", wav2, "--score", midi, "--rate", "8000", "--expression", "0", "--change", "2:0" }, stdout, stderr);
            Assert.That(code, Is.EqualTo(0));
            Assert.That(File.Exists(wav2), Is.True);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}

/// <summary>Regressions for the findings of the v0.9.0 Codex review, each reproduced before its fix.</summary>
public class MidiReaderReviewTests
{
    private static Score Read(byte[] bytes, List<string> issues) => new MidiScoreReader().Read(new MemoryStream(bytes), issues);

    [Test]
    public void Missing_Declared_Tracks_Are_Reported()
    {
        byte[] track = MidiBytes.Concat(MidiBytes.On(0, 0, 60, 90), MidiBytes.Off(4, 0, 60), MidiBytes.End());
        byte[] midi = MidiBytes.Concat(MidiBytes.Header(1, 2, 4), MidiBytes.Chunk("MTrk", track));
        var issues = new List<string>();
        Score score = Read(midi, issues);
        Assert.That(score.Notes.Length, Is.EqualTo(1));
        Assert.That(issues.Count, Is.EqualTo(1));
        Assert.That(issues[0], Does.Contain("declares 2 tracks"));
    }

    [Test]
    public void A_Short_Tempo_Payload_Is_Reported_Not_Skipped_Silently()
    {
        byte[] track = MidiBytes.Concat(
            MidiBytes.Ev(0, 0xFF, 0x51, 0x02, 0x07, 0xA1),
            MidiBytes.On(0, 0, 60, 90), MidiBytes.Off(4, 0, 60), MidiBytes.End());
        var issues = new List<string>();
        Score score = Read(MidiBytes.File(0, 4, track), issues);
        Assert.That(score.TempoBpm, Is.EqualTo(120));
        Assert.That(issues.Count, Is.EqualTo(1));
        Assert.That(issues[0], Does.Contain("tempo"));
    }

    [Test]
    public void A_Short_Time_Signature_Is_Reported_And_A_Complete_One_Still_Wins()
    {
        byte[] track = MidiBytes.Concat(
            MidiBytes.Ev(0, 0xFF, 0x58, 0x01, 3),
            MidiBytes.TimeSig(0, 5, 2),
            MidiBytes.On(0, 0, 60, 90), MidiBytes.Off(4, 0, 60), MidiBytes.End());
        var issues = new List<string>();
        Score score = Read(MidiBytes.File(0, 4, track), issues);
        Assert.That(score.BeatsPerBar, Is.EqualTo(5));
        Assert.That(issues.Count, Is.EqualTo(1));
        Assert.That(issues[0], Does.Contain("time signature"));
    }

    [Test]
    public void A_Multichannel_Track_Pairs_Notes_Per_Channel()
    {
        byte[] track = MidiBytes.Concat(
            MidiBytes.On(0, 0, 60, 80), MidiBytes.On(1, 1, 60, 81),
            MidiBytes.Off(1, 1, 60), MidiBytes.Off(2, 0, 60), MidiBytes.End());
        var issues = new List<string>();
        Score score = Read(MidiBytes.File(1, 4, track), issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.Voices.Length, Is.EqualTo(1), "one voice per track stays the layout");
        Assert.That(score.Notes.Length, Is.EqualTo(2));
        Assert.That(score.Notes[0].Start, Is.EqualTo(0));
        Assert.That(score.Notes[0].Duration, Is.EqualTo(4));
        Assert.That(score.Notes[0].Velocity, Is.EqualTo(80));
        Assert.That(score.Notes[1].Start, Is.EqualTo(1));
        Assert.That(score.Notes[1].Duration, Is.EqualTo(1));
        Assert.That(score.Notes[1].Velocity, Is.EqualTo(81));
    }

    [Test]
    public void A_Percussion_Track_With_A_Leading_Controller_Reads_As_Bells()
    {
        byte[] track = MidiBytes.Concat(
            MidiBytes.Cc(0, 0, 7, 100),
            MidiBytes.On(0, 9, 36, 90), MidiBytes.Off(4, 9, 36), MidiBytes.End());
        var issues = new List<string>();
        Score score = Read(MidiBytes.File(1, 4, track), issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.Voices[0].Timbre, Is.EqualTo(Timbre.Bell));
    }

    [Test]
    public void Pedal_Is_Channel_State_Across_Tracks()
    {
        // Two piano staves on one channel in separate tracks; CC64 lives in the first track only.
        byte[] left = MidiBytes.Concat(
            MidiBytes.Cc(0, 0, 64, 127),
            MidiBytes.On(0, 0, 48, 90), MidiBytes.Off(4, 0, 48),
            MidiBytes.Cc(4, 0, 64, 0), MidiBytes.End());
        byte[] right = MidiBytes.Concat(
            MidiBytes.On(0, 0, 72, 90), MidiBytes.Off(4, 0, 72), MidiBytes.End());
        var issues = new List<string>();
        Score score = Read(MidiBytes.File(1, 4, left, right), issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.Voices.Length, Is.EqualTo(2));
        Assert.That(score.Pedals.Length, Is.EqualTo(2), "both staves of the channel sustain");
        Assert.That(score.Pedals[0].Start, Is.EqualTo(0));
        Assert.That(score.Pedals[0].End, Is.EqualTo(8));
        Assert.That(score.Pedals[1].Start, Is.EqualTo(0));
        Assert.That(score.Pedals[1].End, Is.EqualTo(8));
        Assert.That(score.Pedals.Select(p => p.Voice).OrderBy(v => v), Is.EqualTo(new[] { 0, 1 }));
    }

    [Test]
    public void A_Controller_Only_Track_Pedal_Still_Applies()
    {
        byte[] controllers = MidiBytes.Concat(
            MidiBytes.Cc(0, 0, 64, 127), MidiBytes.Cc(8, 0, 64, 0), MidiBytes.End());
        byte[] piano = MidiBytes.Concat(
            MidiBytes.On(0, 0, 60, 90), MidiBytes.Off(4, 0, 60), MidiBytes.End());
        var issues = new List<string>();
        Score score = Read(MidiBytes.File(1, 4, controllers, piano), issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.Voices.Length, Is.EqualTo(1));
        Assert.That(score.Pedals.Length, Is.EqualTo(1));
        Assert.That(score.Pedals[0].Start, Is.EqualTo(0));
        Assert.That(score.Pedals[0].End, Is.EqualTo(8));
        Assert.That(score.Pedals[0].Voice, Is.EqualTo(0));
    }

    [Test]
    public void The_Pedal_Tail_Keeps_The_Last_Tempo()
    {
        byte[] track = MidiBytes.Concat(
            MidiBytes.Tempo(0, 500000),
            MidiBytes.Cc(0, 0, 64, 127),
            MidiBytes.On(0, 0, 60, 90),
            MidiBytes.Tempo(4, 1000000),
            MidiBytes.Off(4, 0, 60),
            MidiBytes.Cc(4, 0, 64, 0), MidiBytes.End());
        var issues = new List<string>();
        Score score = Read(MidiBytes.File(0, 4, track), issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.LengthTicks, Is.EqualTo(8));
        Assert.That(score.TempoMarks.Length, Is.EqualTo(1));
        Assert.That(score.TempoMarks[0].End, Is.EqualTo(12), "the span covers the pedal ring");
        Realization made = Performer.Realize(score, new PerformancePlan(1, 0, 0, 1000), issues);
        Assert.That(issues, Is.Empty);
        // Ticks 0-3 at 125 samples, ticks 4-11 at 250: the ring ends at 2500, not 2000.
        Assert.That(made.Notes[0].EndSample, Is.EqualTo(2500));
        Assert.That(made.LengthSamples, Is.EqualTo(2500));
    }

    [Test]
    public void Format2_Is_Reported_As_A_Shared_Timeline()
    {
        byte[] one = MidiBytes.Concat(MidiBytes.On(0, 0, 60, 90), MidiBytes.Off(4, 0, 60), MidiBytes.End());
        byte[] two = MidiBytes.Concat(MidiBytes.On(0, 0, 67, 90), MidiBytes.Off(4, 0, 67), MidiBytes.End());
        var issues = new List<string>();
        Score score = Read(MidiBytes.File(2, 4, one, two), issues);
        Assert.That(score.Notes.Length, Is.EqualTo(2));
        Assert.That(issues.Count, Is.EqualTo(1));
        Assert.That(issues[0], Does.Contain("format 2"));
    }

    [Test]
    public void The_Facade_Reads_A_Seekable_Stream_From_Its_Position()
    {
        byte[] midi = MidiBytes.File(0, 4, MidiBytes.Concat(
            MidiBytes.On(0, 0, 60, 90), MidiBytes.Off(4, 0, 60), MidiBytes.End()));
        var stream = new MemoryStream(MidiBytes.Concat(new byte[] { 0, 0, 0, 0 }, midi));
        stream.Position = 4;
        var issues = new List<string>();
        Score score = ScoreReader.Read(stream, issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.Notes.Length, Is.EqualTo(1));
    }

    [Test]
    public void Cli_Refuses_A_Score_With_No_Notes()
    {
        string dir = Path.Combine(Path.GetTempPath(), "mondocanto-score-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string empty = Path.Combine(dir, "empty.mid");
            File.WriteAllBytes(empty, MidiBytes.File(0, 4, MidiBytes.Concat(MidiBytes.Tempo(0, 500000), MidiBytes.End())));
            string wav = Path.Combine(dir, "empty.wav");
            var stdout = new StringWriter();
            var stderr = new StringWriter();
            int code = Mondocanto.Cli.Program.Run(new[] { "render", "--out", wav, "--score", empty, "--rate", "8000" }, stdout, stderr);
            Assert.That(code, Is.EqualTo(1));
            Assert.That(stderr.ToString(), Does.Contain("no notes"));
            Assert.That(File.Exists(wav), Is.False);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Test]
    public void Sysex_Is_Skipped_And_Cancels_Running_Status()
    {
        byte[] track = MidiBytes.Concat(
            MidiBytes.On(0, 0, 60, 90),
            MidiBytes.Ev(0, 0xF0, 0x03, 0x7E, 0x00, 0x00),
            MidiBytes.Off(4, 0, 60), MidiBytes.End());
        var issues = new List<string>();
        Score score = Read(MidiBytes.File(0, 4, track), issues);
        Assert.That(issues, Is.Empty);
        Assert.That(score.Notes.Length, Is.EqualTo(1));
        Assert.That(score.Notes[0].Duration, Is.EqualTo(4));

        // After the sysex the running status is gone: bare data bytes are a diagnostic.
        byte[] broken = MidiBytes.Concat(
            MidiBytes.On(0, 0, 60, 90),
            MidiBytes.Ev(0, 0xF0, 0x03, 0x7E, 0x00, 0x00),
            MidiBytes.Ev(4, 60, 0), MidiBytes.End());
        var brokenIssues = new List<string>();
        Read(MidiBytes.File(0, 4, broken), brokenIssues);
        Assert.That(brokenIssues.Count, Is.GreaterThan(0));
        Assert.That(string.Join("\n", brokenIssues), Does.Contain("running status"));
    }
}
