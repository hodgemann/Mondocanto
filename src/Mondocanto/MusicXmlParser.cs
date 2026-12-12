// Copyright 2026 🪿 MAXIMUM GOOSE LABORATORY
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace Mondocanto
{
    /// <summary>One parsed MusicXML document: the title, the part-list and every part's events.</summary>
    internal sealed class MusicXmlFileData
    {
        public string? Title;
        public List<MusicXmlPartInfo> PartInfos = new List<MusicXmlPartInfo>();
        public List<MusicXmlPartData> Parts = new List<MusicXmlPartData>();
    }

    /// <summary>A score-part from the part-list: its id, name and instruments.</summary>
    internal sealed class MusicXmlPartInfo
    {
        public string Id = "";
        public string? Name;
        public List<MusicXmlInstrumentInfo> Instruments = new List<MusicXmlInstrumentInfo>();
    }

    /// <summary>One midi-instrument: a General MIDI program and channel, both zero-based (-1 absent).</summary>
    internal sealed class MusicXmlInstrumentInfo
    {
        public string Id = "";
        public int Program = -1;
        public int Channel = -1;
    }

    internal sealed class MusicXmlPartData
    {
        public string Id = "";
        public List<MusicXmlEvent> Events = new List<MusicXmlEvent>();
    }

    internal abstract class MusicXmlEvent { }

    /// <summary>A divisions declaration: the part's ticks per quarter from here on.</summary>
    internal sealed class MusicXmlDivisionsEvent : MusicXmlEvent
    {
        public int Value;
    }

    internal sealed class MusicXmlTimeEvent : MusicXmlEvent
    {
        public int Beats;
        public int BeatType;
    }

    /// <summary>
    /// A transposition declaration: the semitones to add to a written pitch to sound it at concert
    /// pitch (chromatic + 12 per octave-change). The diatonic staff-step offset only respells the
    /// note, so it does not enter the sounding pitch.
    /// </summary>
    internal sealed class MusicXmlTransposeEvent : MusicXmlEvent
    {
        public long Semitones;
    }

    internal sealed class MusicXmlBackupEvent : MusicXmlEvent
    {
        public double Duration;
    }

    internal sealed class MusicXmlForwardEvent : MusicXmlEvent
    {
        public double Duration;
    }

    /// <summary> Marks the start of a measure, so the mapping can snap the cursor to the bar line.</summary>
    internal sealed class MusicXmlMeasureEvent : MusicXmlEvent
    {
    }

    /// <summary>
    /// One note as written. Durations are raw, in the divisions active where the note sits; the
    /// mapping normalizes them. Pitch is a MIDI number (-1 when absent or malformed). Ties carry
    /// the sound ties (or the notation ties when no sound tie is written).
    /// </summary>
    internal sealed class MusicXmlNoteEvent : MusicXmlEvent
    {
        public bool Chord;
        public bool Grace;
        public bool Rest;
        public bool Unpitched;
        public int Pitch = -1;
        public double Duration;
        public bool HasDuration;
        public int Velocity = -1;
        /// <summary>The note's dynamics attribute as a MIDI velocity (a percentage of the forte
        /// reference 90), -1 when absent. A written &lt;velocity&gt; element wins over it.</summary>
        public int Dynamics = -1;
        public string Voice = "1";
        public string? InstrumentId;
        public string? Type;
        public int Dots;
        public List<string> Ties = new List<string>();
        public List<MusicXmlSlur> Slurs = new List<MusicXmlSlur>();
        public List<string> Articulations = new List<string>();
    }

    internal sealed class MusicXmlSlur
    {
        public string Number = "1";
        public string Type = "";
    }

    /// <summary>A direction at the measure cursor (plus its offset): tempo, dynamics, wedge, pedal.</summary>
    internal sealed class MusicXmlDirectionEvent : MusicXmlEvent
    {
        public long Offset;
        public bool HasOffset;
        public string? Voice;
        public double SoundTempo = -1;
        public bool HasSoundTempo;
        public List<MusicXmlDirectionType> Types = new List<MusicXmlDirectionType>();
    }

    internal sealed class MusicXmlDirectionType
    {
        public string Kind = "";
        public string Name = "";
        /// <summary>A wedge's number, so several simultaneous hairpins pair start/stop independently.</summary>
        public string Number = "1";
        public double PerMinute;
        public bool HasPerMinute;
        public string BeatUnit = "quarter";
        public int BeatUnitDots;
        public bool MetricModulation;
    }

    /// <summary>
    /// A harmony (chord symbol) at the measure cursor: its root, kind, optional bass, inversion and
    /// degree edits. The mapping voices it into an accompaniment; the parser only reads the notation.
    /// </summary>
    internal sealed class MusicXmlHarmonyEvent : MusicXmlEvent
    {
        public long Offset;
        public bool HasOffset;
        public string RootStep = "";
        public int RootAlter;
        /// <summary>A functional harmony (Roman numeral) written instead of a root; not pitch-voiced.</summary>
        public string? Function;
        public string Kind = "";
        public bool HasBass;
        public string BassStep = "";
        public int BassAlter;
        public int Inversion;
        public bool HasInversion;
        public List<MusicXmlDegree> Degrees = new List<MusicXmlDegree>();
    }

    /// <summary>One &lt;degree&gt; edit: a 1-based degree value, its chromatic alter, and add/alter/subtract.</summary>
    internal sealed class MusicXmlDegree
    {
        public int Value;
        public int Alter;
        public string Type = "";
    }

    /// <summary>
    /// The MusicXML parsing layer: uncompressed XML and compressed .mxl (zip) onto parts and their
    /// events in document order. It knows nothing of voices, timbres or the score's marks;
    /// <see cref="MusicXmlScoreReader"/> maps the events onto a score. The walk is incremental, so
    /// malformed or truncated XML is reported and never thrown: the parts, measures and notes read
    /// before the damage are kept. No DTD is fetched and no external entity is resolved.
    /// </summary>
    internal static class MusicXmlParser
    {
        public static MusicXmlFileData Parse(byte[] bytes, IList<string> issues)
        {
            var file = new MusicXmlFileData();
            byte[] xml = bytes;
            if (bytes.Length >= 4 && bytes[0] == (byte)'P' && bytes[1] == (byte)'K' && bytes[2] == 3 && bytes[3] == 4)
            {
                byte[]? extracted = ExtractMxl(bytes, issues);
                if (extracted == null) return file;
                xml = extracted;
            }
            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Ignore,
                XmlResolver = null,
                IgnoreComments = true,
                IgnoreProcessingInstructions = true,
                IgnoreWhitespace = true,
            };
            try
            {
                using var stream = new MemoryStream(xml);
                using XmlReader reader = XmlReader.Create(stream, settings);
                Walk(reader, file, issues);
            }
            catch (XmlException ex)
            {
                issues.Add("musicxml: the XML is malformed (" + ex.Message + "); keeping what was read before it");
            }
            catch (InvalidOperationException ex)
            {
                issues.Add("musicxml: the XML could not be read (" + ex.Message + "); keeping what was read before it");
            }
            return file;
        }

        /// <summary>Reads the rootfile of a compressed .mxl through META-INF/container.xml.</summary>
        private static byte[]? ExtractMxl(byte[] bytes, IList<string> issues)
        {
            try
            {
                using var stream = new MemoryStream(bytes);
                using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
                string? rootPath = null;
                ZipArchiveEntry? container = zip.GetEntry("META-INF/container.xml");
                if (container != null)
                {
                    try
                    {
                        using Stream cs = container.Open();
                        XDocument doc = XDocument.Load(cs);
                        XElement? rootfile = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "rootfile");
                        rootPath = rootfile?.Attribute("full-path")?.Value;
                    }
                    catch (XmlException)
                    {
                        issues.Add("musicxml: the .mxl container.xml is malformed; looking for an XML entry");
                    }
                }
                ZipArchiveEntry? root = rootPath != null ? zip.GetEntry(rootPath) : null;
                if (root == null)
                {
                    // No manifest path, or a stale one: fall back to the first XML entry.
                    ZipArchiveEntry? entry = zip.Entries.FirstOrDefault(e =>
                        !e.FullName.StartsWith("META-INF", StringComparison.OrdinalIgnoreCase)
                        && (e.FullName.EndsWith(".musicxml", StringComparison.OrdinalIgnoreCase)
                            || e.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)));
                    if (entry == null)
                    {
                        issues.Add("musicxml: the .mxl archive holds no MusicXML rootfile");
                        return null;
                    }
                    if (rootPath != null) issues.Add("musicxml: the .mxl rootfile '" + rootPath + "' is not in the archive; reading another XML entry");
                    else if (container == null) issues.Add("musicxml: the .mxl has no container.xml; reading its first XML entry");
                    root = entry;
                }
                using Stream rs = root.Open();
                using var buffer = new MemoryStream();
                rs.CopyTo(buffer);
                return buffer.ToArray();
            }
            catch (InvalidDataException)
            {
                issues.Add("musicxml: the .mxl archive is not a readable zip");
                return null;
            }
            catch (IOException)
            {
                issues.Add("musicxml: the .mxl archive could not be read");
                return null;
            }
        }

        private static void Walk(XmlReader reader, MusicXmlFileData file, IList<string> issues)
        {
            while (reader.Read())
            {
                if (reader.NodeType != XmlNodeType.Element) continue;
                if (reader.Name == "score-partwise") { ParsePartwise(reader, file, issues); return; }
                if (reader.Name == "score-timewise")
                {
                    issues.Add("musicxml: timewise MusicXML is not supported; the score is read partwise");
                    return;
                }
                issues.Add("musicxml: the root element is <" + reader.Name + ">, not a MusicXML score");
                return;
            }
            issues.Add("musicxml: no XML root element found");
        }

        // Each Parse* is called with the reader on its own start element and consumes through the
        // matching end element, leaving the reader on the next node. Element children are taken with
        // XNode.ReadFrom (which advances past them); other nodes are stepped with Read.
        private static void ParsePartwise(XmlReader reader, MusicXmlFileData file, IList<string> issues)
        {
            int depth = reader.Depth;
            if (reader.IsEmptyElement) { reader.Skip(); return; }
            reader.Read();
            while (!reader.EOF)
            {
                if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth) return;
                if (reader.NodeType == XmlNodeType.Element)
                {
                    switch (reader.Name)
                    {
                        case "work": ParseWork(reader, file); break;
                        case "movement-title": string movementTitle = Text(reader); file.Title ??= movementTitle; break;
                        case "part-list": ParsePartList(reader, file, issues); break;
                        case "part": ParsePart(reader, file, issues); break;
                        default: reader.Skip(); break;
                    }
                    continue;
                }
                reader.Read();
            }
        }

        private static void ParseWork(XmlReader reader, MusicXmlFileData file)
        {
            int depth = reader.Depth;
            if (reader.IsEmptyElement) { reader.Skip(); return; }
            reader.Read();
            while (!reader.EOF)
            {
                if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth) return;
                if (reader.NodeType == XmlNodeType.Element)
                {
                    if (reader.Name == "work-title") file.Title = Text(reader);
                    else reader.Skip();
                    continue;
                }
                reader.Read();
            }
        }

        private static void ParsePartList(XmlReader reader, MusicXmlFileData file, IList<string> issues)
        {
            int depth = reader.Depth;
            if (reader.IsEmptyElement) { reader.Skip(); return; }
            reader.Read();
            while (!reader.EOF)
            {
                if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth) return;
                if (reader.NodeType == XmlNodeType.Element)
                {
                    if (reader.Name == "score-part") ParseScorePart((XElement)XNode.ReadFrom(reader), file, issues);
                    else reader.Skip();
                    continue;
                }
                reader.Read();
            }
        }

        private static void ParseScorePart(XElement el, MusicXmlFileData file, IList<string> issues)
        {
            var info = new MusicXmlPartInfo { Id = Attr(el, "id") ?? "" };
            info.Name = Child(el, "part-name")?.Value;
            var instruments = new Dictionary<string, MusicXmlInstrumentInfo>(StringComparer.Ordinal);
            foreach (XElement si in Children(el, "score-instrument"))
            {
                string id = Attr(si, "id") ?? "";
                if (!instruments.ContainsKey(id)) instruments[id] = new MusicXmlInstrumentInfo { Id = id };
            }
            foreach (XElement mi in Children(el, "midi-instrument"))
            {
                string id = Attr(mi, "id") ?? "";
                if (!instruments.TryGetValue(id, out MusicXmlInstrumentInfo? inst))
                {
                    inst = new MusicXmlInstrumentInfo { Id = id };
                    instruments[id] = inst;
                }
                XElement? program = Child(mi, "midi-program");
                if (program != null && int.TryParse(program.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int p))
                    inst.Program = p - 1; // MusicXML programs are 1-based; the GM map is 0-based.
                XElement? channel = Child(mi, "midi-channel");
                if (channel != null && int.TryParse(channel.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int c))
                    inst.Channel = c - 1;
            }
            info.Instruments.AddRange(instruments.Values);
            file.PartInfos.Add(info);
        }

        private static void ParsePart(XmlReader reader, MusicXmlFileData file, IList<string> issues)
        {
            var part = new MusicXmlPartData { Id = reader.GetAttribute("id") ?? "" };
            file.Parts.Add(part);
            int depth = reader.Depth;
            if (reader.IsEmptyElement) { reader.Skip(); return; }
            reader.Read();
            while (!reader.EOF)
            {
                if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth) return;
                if (reader.NodeType == XmlNodeType.Element)
                {
                    if (reader.Name == "measure") ParseMeasure(reader, part, issues);
                    else reader.Skip();
                    continue;
                }
                reader.Read();
            }
        }

        private static void ParseMeasure(XmlReader reader, MusicXmlPartData part, IList<string> issues)
        {
            part.Events.Add(new MusicXmlMeasureEvent());
            int depth = reader.Depth;
            if (reader.IsEmptyElement) { reader.Skip(); return; }
            reader.Read();
            while (!reader.EOF)
            {
                if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth) return;
                if (reader.NodeType == XmlNodeType.Element)
                {
                    switch (reader.Name)
                    {
                        case "attributes": ParseAttributes((XElement)XNode.ReadFrom(reader), part, issues); break;
                        case "note": ParseNote((XElement)XNode.ReadFrom(reader), part, issues); break;
                        case "harmony": ParseHarmony((XElement)XNode.ReadFrom(reader), part, issues); break;
                        case "direction": ParseDirection((XElement)XNode.ReadFrom(reader), part); break;
                        case "sound": part.Events.Add(ParseSound((XElement)XNode.ReadFrom(reader))); break;
                        case "backup": part.Events.Add(new MusicXmlBackupEvent { Duration = Duration((XElement)XNode.ReadFrom(reader)) }); break;
                        case "forward": part.Events.Add(new MusicXmlForwardEvent { Duration = Duration((XElement)XNode.ReadFrom(reader)) }); break;
                        default: reader.Skip(); break;
                    }
                    continue;
                }
                reader.Read();
            }
        }

        /// <summary>A playback &lt;sound&gt; written directly in a measure (not inside a direction).</summary>
        private static MusicXmlDirectionEvent ParseSound(XElement el)
        {
            var dir = new MusicXmlDirectionEvent();
            string? tempo = Attr(el, "tempo");
            if (tempo != null && double.TryParse(tempo, NumberStyles.Float, CultureInfo.InvariantCulture, out double t))
            {
                dir.SoundTempo = t;
                dir.HasSoundTempo = true;
            }
            return dir;
        }

        private static void ParseAttributes(XElement el, MusicXmlPartData part, IList<string> issues)
        {
            XElement? div = Child(el, "divisions");
            if (div != null)
            {
                // MusicXML divisions are a decimal type; "4.0" is as valid as "4".
                if (double.TryParse(div.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double d))
                    part.Events.Add(new MusicXmlDivisionsEvent { Value = (int)Math.Round(d, MidpointRounding.AwayFromZero) });
                else
                    issues.Add("musicxml: part '" + part.Id + "' declares divisions '" + div.Value + "', not a number");
            }
            XElement? time = Child(el, "time");
            if (time != null)
            {
                XElement? beats = Child(time, "beats");
                XElement? beatType = Child(time, "beat-type");
                if (beats != null && beatType != null
                    && int.TryParse(beats.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int b)
                    && int.TryParse(beatType.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int t))
                    part.Events.Add(new MusicXmlTimeEvent { Beats = b, BeatType = t });
            }
            XElement? transpose = Child(el, "transpose");
            if (transpose != null)
            {
                // Concert pitch adds the chromatic semitones and whole octaves; the diatonic
                // staff-step offset only respells the note, so it is validated but not sounded.
                XElement? diatonic = Child(transpose, "diatonic");
                if (diatonic != null && !int.TryParse(diatonic.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int _))
                    issues.Add("musicxml: part '" + part.Id + "' declares a transpose diatonic '" + diatonic.Value + "', not a number");
                long chromatic = 0, octaveChange = 0;
                XElement? chrom = Child(transpose, "chromatic");
                if (chrom != null)
                {
                    // <chromatic> is the semitones type (a decimal); "-2.0" is as valid as "-2".
                    if (double.TryParse(chrom.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double c)
                        && !double.IsNaN(c) && !double.IsInfinity(c))
                        chromatic = (long)Math.Round(c, MidpointRounding.AwayFromZero);
                    else issues.Add("musicxml: part '" + part.Id + "' declares a transpose chromatic '" + chrom.Value + "', not a number");
                }
                XElement? oct = Child(transpose, "octave-change");
                if (oct != null)
                {
                    if (int.TryParse(oct.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int o)) octaveChange = o;
                    else issues.Add("musicxml: part '" + part.Id + "' declares a transpose octave-change '" + oct.Value + "', not a number");
                }
                part.Events.Add(new MusicXmlTransposeEvent { Semitones = chromatic + 12 * octaveChange });
            }
        }

        private static void ParseNote(XElement el, MusicXmlPartData part, IList<string> issues)
        {
            var note = new MusicXmlNoteEvent
            {
                Chord = Child(el, "chord") != null,
                Grace = Child(el, "grace") != null,
                Rest = Child(el, "rest") != null,
                Unpitched = Child(el, "unpitched") != null,
            };
            XElement? pitch = Child(el, "pitch");
            if (pitch != null) note.Pitch = MidiPitch(pitch, part.Id, issues);
            XElement? duration = Child(el, "duration");
            if (duration != null && double.TryParse(duration.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double d))
            {
                note.Duration = d;
                note.HasDuration = true;
            }
            XElement? velocity = Child(el, "velocity");
            if (velocity != null && int.TryParse(velocity.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v))
                note.Velocity = v;
            // The dynamics attribute is a percentage of the forte reference (90), not a raw velocity.
            string? dynamics = Attr(el, "dynamics");
            if (dynamics != null)
            {
                // The attribute is a non-negative decimal percentage; NaN, infinity and negatives are malformed.
                if (double.TryParse(dynamics, NumberStyles.Float, CultureInfo.InvariantCulture, out double pct)
                    && !double.IsNaN(pct) && !double.IsInfinity(pct) && pct >= 0)
                    note.Dynamics = (int)Math.Round(pct * 90 / 100, MidpointRounding.AwayFromZero);
                else
                    issues.Add("musicxml: part '" + part.Id + "' has a note dynamics '" + dynamics + "', not a non-negative number");
            }
            XElement? voice = Child(el, "voice");
            if (voice != null)
            {
                string label = voice.Value.Trim();
                note.Voice = label.Length > 0 ? label : "1";
            }
            note.Type = Child(el, "type")?.Value.Trim();
            note.Dots = Children(el, "dot").Count();
            XElement? instrument = Child(el, "instrument");
            if (instrument != null) note.InstrumentId = Attr(instrument, "id");
            foreach (XElement tie in Children(el, "tie")) note.Ties.Add(Attr(tie, "type") ?? "");
            XElement? notations = Child(el, "notations");
            if (note.Ties.Count == 0 && notations != null)
                foreach (XElement tied in Children(notations, "tied")) note.Ties.Add(Attr(tied, "type") ?? "");
            if (notations != null)
            {
                foreach (XElement slur in Children(notations, "slur"))
                    note.Slurs.Add(new MusicXmlSlur { Number = Attr(slur, "number") ?? "1", Type = Attr(slur, "type") ?? "" });
                foreach (XElement phrase in Children(notations, "phrase"))
                    note.Slurs.Add(new MusicXmlSlur { Number = Attr(phrase, "number") ?? "1", Type = Attr(phrase, "type") ?? "" });
                XElement? articulations = Child(notations, "articulations");
                if (articulations != null)
                    foreach (XElement a in articulations.Elements()) note.Articulations.Add(a.Name.LocalName);
            }
            part.Events.Add(note);
        }

        private static int MidiPitch(XElement pitch, string partId, IList<string> issues)
        {
            string? step = Child(pitch, "step")?.Value.Trim();
            XElement? octaveEl = Child(pitch, "octave");
            if (step == null || octaveEl == null
                || !int.TryParse(octaveEl.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int octave))
            {
                issues.Add("musicxml: part '" + partId + "' has a pitch without a step and octave");
                return -1;
            }
            int semitone;
            switch (step)
            {
                case "C": semitone = 0; break;
                case "D": semitone = 2; break;
                case "E": semitone = 4; break;
                case "F": semitone = 5; break;
                case "G": semitone = 7; break;
                case "A": semitone = 9; break;
                case "B": semitone = 11; break;
                default:
                    issues.Add("musicxml: part '" + partId + "' has an unknown pitch step '" + step + "'");
                    return -1;
            }
            double alter = 0;
            XElement? alterEl = Child(pitch, "alter");
            if (alterEl != null && double.TryParse(alterEl.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double a))
                alter = a;
            int midi = (octave + 1) * 12 + semitone + (int)Math.Round(alter, MidpointRounding.AwayFromZero);
            return midi;
        }

        private static void ParseHarmony(XElement el, MusicXmlPartData part, IList<string> issues)
        {
            var h = new MusicXmlHarmonyEvent();
            XElement? offset = Child(el, "offset");
            if (offset != null && double.TryParse(offset.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double o)
                && !double.IsNaN(o) && !double.IsInfinity(o))
            { h.Offset = (long)Math.Round(o, MidpointRounding.AwayFromZero); h.HasOffset = true; }
            XElement? root = Child(el, "root");
            if (root != null)
            {
                h.RootStep = Child(root, "root-step")?.Value.Trim() ?? "";
                h.RootAlter = Alter(Child(root, "root-alter"), part.Id, "root-alter", issues);
            }
            h.Function = Child(el, "function")?.Value.Trim();
            h.Kind = Child(el, "kind")?.Value.Trim() ?? "";
            XElement? bass = Child(el, "bass");
            if (bass != null)
            {
                h.HasBass = true;
                h.BassStep = Child(bass, "bass-step")?.Value.Trim() ?? "";
                h.BassAlter = Alter(Child(bass, "bass-alter"), part.Id, "bass-alter", issues);
            }
            XElement? inv = Child(el, "inversion");
            if (inv != null && int.TryParse(inv.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int iv))
            { h.Inversion = iv; h.HasInversion = true; }
            foreach (XElement deg in Children(el, "degree"))
            {
                string type = Child(deg, "degree-type")?.Value.Trim() ?? "";
                XElement? dv = Child(deg, "degree-value");
                if (dv == null || !int.TryParse(dv.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) || v < 1)
                {
                    issues.Add("musicxml: part '" + part.Id + "' has a chord degree without a valid value; it is skipped");
                    continue;
                }
                if (type != "add" && type != "alter" && type != "subtract")
                {
                    issues.Add("musicxml: part '" + part.Id + "' has a chord degree type '" + type + "'; it is skipped");
                    continue;
                }
                h.Degrees.Add(new MusicXmlDegree { Value = v, Type = type, Alter = Alter(Child(deg, "degree-alter"), part.Id, "degree-alter", issues) });
            }
            part.Events.Add(h);
        }

        /// <summary>A chromatic alter element as whole semitones (a decimal in MusicXML), 0 when absent.
        /// A quarter-tone or malformed alter is reported, not rounded away silently.</summary>
        private static int Alter(XElement? el, string partId, string name, IList<string> issues)
        {
            if (el == null) return 0;
            if (double.TryParse(el.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double a)
                && !double.IsNaN(a) && !double.IsInfinity(a))
            {
                int rounded = (int)Math.Round(a, MidpointRounding.AwayFromZero);
                if (a != rounded)
                    issues.Add("musicxml: part '" + partId + "' has a quarter-tone " + name + " '" + el.Value + "'; rounded to " + rounded + " semitones");
                return rounded;
            }
            issues.Add("musicxml: part '" + partId + "' has a " + name + " '" + el.Value + "', not a number; read as 0");
            return 0;
        }

        private static void ParseDirection(XElement el, MusicXmlPartData part)
        {
            var dir = new MusicXmlDirectionEvent();
            XElement? offset = Child(el, "offset");
            if (offset != null && long.TryParse(offset.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long o))
            {
                dir.Offset = o;
                dir.HasOffset = true;
            }
            XElement? voice = Child(el, "voice");
            if (voice != null)
            {
                string label = voice.Value.Trim();
                dir.Voice = label.Length > 0 ? label : null;
            }
            XElement? sound = Child(el, "sound");
            if (sound != null)
            {
                string? tempo = Attr(sound, "tempo");
                if (tempo != null && double.TryParse(tempo, NumberStyles.Float, CultureInfo.InvariantCulture, out double t))
                {
                    dir.SoundTempo = t;
                    dir.HasSoundTempo = true;
                }
            }
            foreach (XElement dt in Children(el, "direction-type"))
            {
                XElement? metronome = Child(dt, "metronome");
                if (metronome != null)
                {
                    var type = new MusicXmlDirectionType { Kind = "metronome" };
                    List<XElement> units = Children(metronome, "beat-unit").ToList();
                    if (units.Count > 0) type.BeatUnit = units[0].Value.Trim();
                    type.BeatUnitDots = Children(metronome, "beat-unit-dot").Count();
                    if (units.Count > 1) type.MetricModulation = true;
                    XElement? perMinute = Child(metronome, "per-minute");
                    if (perMinute != null && double.TryParse(perMinute.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double pm))
                    {
                        type.PerMinute = pm;
                        type.HasPerMinute = true;
                    }
                    dir.Types.Add(type);
                }
                XElement? dynamics = Child(dt, "dynamics");
                if (dynamics != null)
                    foreach (XElement d in dynamics.Elements())
                        dir.Types.Add(new MusicXmlDirectionType { Kind = "dynamics", Name = d.Name.LocalName });
                XElement? wedge = Child(dt, "wedge");
                if (wedge != null)
                    dir.Types.Add(new MusicXmlDirectionType { Kind = "wedge", Name = Attr(wedge, "type") ?? "", Number = Attr(wedge, "number") ?? "1" });
                XElement? pedal = Child(dt, "pedal");
                if (pedal != null)
                    dir.Types.Add(new MusicXmlDirectionType { Kind = "pedal", Name = Attr(pedal, "type") ?? "" });
            }
            part.Events.Add(dir);
        }

        private static double Duration(XElement el)
        {
            XElement? d = Child(el, "duration");
            return d != null && double.TryParse(d.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : 0;
        }

        private static string Text(XmlReader reader) => ((XElement)XNode.ReadFrom(reader)).Value;

        private static XElement? Child(XElement el, string name) =>
            el.Elements().FirstOrDefault(e => e.Name.LocalName == name);

        private static IEnumerable<XElement> Children(XElement el, string name) =>
            el.Elements().Where(e => e.Name.LocalName == name);

        private static string? Attr(XElement el, string name) =>
            el.Attributes().FirstOrDefault(a => a.Name.LocalName == name)?.Value;
    }
}