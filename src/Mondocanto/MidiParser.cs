// Copyright 2026 🪿 MAXIMUM GOOSE LABORATORY
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;

namespace Mondocanto
{
    /// <summary>One parsed Standard MIDI File: the header fields and every track's events.</summary>
    internal sealed class MidiFileData
    {
        public int Format;
        /// <summary>The raw 16-bit division field: ticks per quarter, or SMPTE when bit 15 is set.</summary>
        public int Division;
        public List<MidiTrackData> Tracks = new List<MidiTrackData>();
    }

    internal sealed class MidiTrackData
    {
        public List<MidiEvent> Events = new List<MidiEvent>();
        /// <summary>The tick the track reached, including its end-of-track delta.</summary>
        public long EndTick;
    }

    /// <summary>
    /// One event at an absolute tick. Channel messages carry Status 0x80–0xEF with Data1/Data2;
    /// meta events carry Status 0xFF with the meta type in Data1 and the payload in Payload;
    /// sysex payloads are consumed and not kept.
    /// </summary>
    internal struct MidiEvent
    {
        public long Tick;
        public byte Status;
        public byte Data1;
        public byte Data2;
        public byte[]? Payload;
    }

    /// <summary>
    /// The Standard MIDI File byte layer: header and track chunks, variable-length delta times,
    /// running status, meta events and sysex. It knows nothing of voices, timbres or tempo marks;
    /// <see cref="MidiScoreReader"/> maps the events it produces onto a score. Malformed input is
    /// reported in the issues list and never thrown: a damaged track keeps the events read before
    /// the damage, and the other tracks are still read.
    /// </summary>
    internal static class MidiParser
    {
        public static MidiFileData Parse(byte[] bytes, IList<string> issues)
        {
            var file = new MidiFileData();
            int pos = 0;
            if (bytes.Length < 4 || bytes[0] != (byte)'M' || bytes[1] != (byte)'T' || bytes[2] != (byte)'h' || bytes[3] != (byte)'d')
            {
                issues.Add("midi: the file does not begin with a MThd header");
                return file;
            }
            pos = 4;
            if (bytes.Length - pos < 4)
            {
                issues.Add("midi: the header length is cut short");
                return file;
            }
            long headerLength = Be32(bytes, ref pos);
            if (headerLength < 6)
            {
                issues.Add("midi: the header chunk is shorter than its six bytes of fields");
                return file;
            }
            if (headerLength > bytes.Length - pos)
            {
                issues.Add("midi: the header chunk runs past the end of the file");
                return file;
            }
            file.Format = Be16(bytes, ref pos);
            int declaredTracks = Be16(bytes, ref pos);
            file.Division = Be16(bytes, ref pos);
            pos += (int)headerLength - 6;
            if (file.Format > 2)
                issues.Add("midi: unknown format " + file.Format + "; reading each track as its own pattern");

            int trackNumber = 0;
            while (pos < bytes.Length)
            {
                if (bytes.Length - pos < 8)
                {
                    issues.Add("midi: a chunk header is cut short at the end of the file");
                    break;
                }
                string type = "" + (char)bytes[pos] + (char)bytes[pos + 1] + (char)bytes[pos + 2] + (char)bytes[pos + 3];
                pos += 4;
                long chunkLength = Be32(bytes, ref pos);
                long available = bytes.Length - pos;
                bool truncated = chunkLength > available;
                int end = pos + (int)Math.Min(chunkLength, available);
                if (type == "MTrk")
                {
                    trackNumber++;
                    var track = new MidiTrackData();
                    ParseTrack(bytes, ref pos, end, trackNumber, track, issues);
                    file.Tracks.Add(track);
                    if (truncated) issues.Add("midi: track " + trackNumber + " runs past the end of the file");
                }
                else if (truncated)
                {
                    issues.Add("midi: an unknown chunk runs past the end of the file");
                }
                pos = end;
            }
            if (trackNumber < declaredTracks)
                issues.Add("midi: the header declares " + declaredTracks + " tracks but only " + trackNumber + " were found");
            return file;
        }

        private static void ParseTrack(byte[] bytes, ref int pos, int end, int number, MidiTrackData track, IList<string> issues)
        {
            long tick = 0;
            byte running = 0;
            bool ended = false;
            while (pos < end)
            {
                long delta = Vlq(bytes, ref pos, end, number, issues);
                if (delta < 0) break;
                if (tick > long.MaxValue - delta)
                {
                    issues.Add("midi: track " + number + " tick count overflows");
                    break;
                }
                tick += delta;
                if (pos >= end)
                {
                    issues.Add("midi: track " + number + " ends after a delta time, before its event");
                    break;
                }
                byte status = bytes[pos];
                if (status >= 0x80)
                {
                    pos++;
                    // Meta and sysex messages cancel running status; only channel messages set it.
                    running = status < 0xF0 ? status : (byte)0;
                }
                else if (running != 0)
                {
                    status = running;
                }
                else
                {
                    issues.Add("midi: track " + number + " has a data byte with no running status");
                    break;
                }

                if (status == 0xFF)
                {
                    if (pos >= end)
                    {
                        issues.Add("midi: track " + number + " ends inside a meta event");
                        break;
                    }
                    byte type = bytes[pos++];
                    long length = Vlq(bytes, ref pos, end, number, issues);
                    if (length < 0) break;
                    if (length > end - pos)
                    {
                        issues.Add("midi: track " + number + " meta event 0x" + type.ToString("X2") + " runs past the end of the track");
                        break;
                    }
                    var payload = new byte[length];
                    Array.Copy(bytes, pos, payload, 0, (int)length);
                    pos += (int)length;
                    track.Events.Add(new MidiEvent { Tick = tick, Status = 0xFF, Data1 = type, Payload = payload });
                    if (type == 0x2F)
                    {
                        ended = true;
                        break;
                    }
                }
                else if (status == 0xF0 || status == 0xF7)
                {
                    long length = Vlq(bytes, ref pos, end, number, issues);
                    if (length < 0) break;
                    if (length > end - pos)
                    {
                        issues.Add("midi: track " + number + " sysex event runs past the end of the track");
                        break;
                    }
                    pos += (int)length;
                }
                else if (status < 0xF0)
                {
                    int count = (status & 0xF0) == 0xC0 || (status & 0xF0) == 0xD0 ? 1 : 2;
                    if (end - pos < count)
                    {
                        issues.Add("midi: track " + number + " ends inside a channel event");
                        break;
                    }
                    byte data1 = bytes[pos++];
                    byte data2 = count == 2 ? bytes[pos++] : (byte)0;
                    if (data1 >= 0x80 || (count == 2 && data2 >= 0x80))
                    {
                        issues.Add("midi: track " + number + " channel event has a data byte with bit 7 set");
                        break;
                    }
                    track.Events.Add(new MidiEvent { Tick = tick, Status = status, Data1 = data1, Data2 = data2 });
                }
                else
                {
                    issues.Add("midi: track " + number + " has an unexpected system message 0x" + status.ToString("X2"));
                    break;
                }
            }
            if (!ended) issues.Add("midi: track " + number + " has no end-of-track meta event");
            track.EndTick = tick;
        }

        /// <summary>A variable-length quantity: up to four bytes, seven bits each. -1 reports a malformed value.</summary>
        private static long Vlq(byte[] bytes, ref int pos, int end, int number, IList<string> issues)
        {
            long value = 0;
            for (int i = 0; i < 4; i++)
            {
                if (pos >= end)
                {
                    issues.Add("midi: track " + number + " ends inside a variable-length value");
                    return -1;
                }
                byte b = bytes[pos++];
                value = (value << 7) | (uint)(b & 0x7F);
                if ((b & 0x80) == 0) return value;
            }
            issues.Add("midi: track " + number + " has a variable-length value longer than four bytes");
            return -1;
        }

        private static long Be32(byte[] bytes, ref int pos)
        {
            long value = ((long)bytes[pos] << 24) | ((long)bytes[pos + 1] << 16) | ((long)bytes[pos + 2] << 8) | bytes[pos + 3];
            pos += 4;
            return value;
        }

        private static int Be16(byte[] bytes, ref int pos)
        {
            int value = (bytes[pos] << 8) | bytes[pos + 1];
            pos += 2;
            return value;
        }
    }
}
