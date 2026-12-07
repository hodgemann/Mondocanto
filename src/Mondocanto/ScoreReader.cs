// Copyright 2026 🪿 MAXIMUM GOOSE LABORATORY
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using System.IO;

namespace Mondocanto
{
    /// <summary>
    /// One score format's reader. It parses the format and maps it onto a <see cref="Score"/>
    /// through the shared conventions in <see cref="ScoreMapping"/>. Content problems go to the
    /// issues list and are never thrown; a reader returns the best score it could read, and the
    /// performer refuses it if it is not playable.
    /// </summary>
    public interface IScoreReader
    {
        Score Read(Stream input, IList<string> issues);
    }

    /// <summary>
    /// The format-agnostic seam: it chooses a reader by the file's magic bytes (and, for a named
    /// path, its extension) and reads the score. MIDI (<see cref="MidiScoreReader"/>) and MusicXML
    /// (<see cref="MusicXmlScoreReader"/>, uncompressed or compressed .mxl) both plug in here and
    /// reuse <see cref="ScoreMapping"/>. An unrecognized format is reported, not thrown.
    /// </summary>
    public static class ScoreReader
    {
        /// <summary>
        /// Reads a score file and names the score after the file. An unreadable path throws
        /// <see cref="IOException"/> for the caller to report; the file's content never throws.
        /// </summary>
        public static Score Read(string path, IList<string> issues)
        {
            if (path == null) throw new ArgumentNullException(nameof(path));
            if (issues == null) throw new ArgumentNullException(nameof(issues));
            using FileStream file = File.OpenRead(path);
            string extension = Path.GetExtension(path).ToLowerInvariant();
            Score score;
            if (extension == ".mid" || extension == ".midi") score = new MidiScoreReader().Read(file, issues);
            else if (extension == ".musicxml" || extension == ".xml" || extension == ".mxl") score = new MusicXmlScoreReader().Read(file, issues);
            else score = Read(file, issues);
            string id = Path.GetFileNameWithoutExtension(path);
            if (!string.IsNullOrWhiteSpace(id)) score.Id = id;
            return score;
        }

        /// <summary>Reads a score stream, choosing the reader by its magic bytes or XML root.</summary>
        public static Score Read(Stream input, IList<string> issues)
        {
            if (input == null) throw new ArgumentNullException(nameof(input));
            if (issues == null) throw new ArgumentNullException(nameof(issues));
            if (input.CanSeek)
            {
                // The score starts where the caller was positioned, not at byte zero.
                long origin = input.Position;
                IScoreReader? reader = Choose(input);
                input.Position = origin;
                if (reader != null) return reader.Read(input, issues);
            }
            else
            {
                var whole = new MemoryStream();
                input.CopyTo(whole);
                whole.Position = 0;
                IScoreReader? reader = Choose(whole);
                whole.Position = 0;
                if (reader != null) return reader.Read(whole, issues);
            }
            issues.Add("score: unrecognized format; the file is neither a MIDI MThd header nor MusicXML");
            return new Score { Id = "score" };
        }

        /// <summary>
        /// Picks a reader from the stream's leading bytes without consuming them: a MIDI MThd
        /// header, a zip (.mxl) local-file header, or XML (a byte-order mark, or '&lt;' after any
        /// leading whitespace). The stream is left where it was found.
        /// </summary>
        private static IScoreReader? Choose(Stream input)
        {
            long start = input.Position;
            var head = new byte[4];
            int read = 0;
            while (read < head.Length)
            {
                int n = input.Read(head, read, head.Length - read);
                if (n <= 0) break;
                read += n;
            }
            input.Position = start;
            if (read == 4 && head[0] == (byte)'M' && head[1] == (byte)'T' && head[2] == (byte)'h' && head[3] == (byte)'d')
                return new MidiScoreReader();
            if (read >= 4 && head[0] == (byte)'P' && head[1] == (byte)'K' && head[2] == 3 && head[3] == 4)
                return new MusicXmlScoreReader();

            int b0 = input.ReadByte();
            if (b0 == 0xEF)
            {
                int b1 = input.ReadByte(), b2 = input.ReadByte();
                input.Position = start;
                if (b1 == 0xBB && b2 == 0xBF) return new MusicXmlScoreReader(); // UTF-8 BOM
            }
            else if (b0 == 0xFF || b0 == 0xFE)
            {
                int b1 = input.ReadByte();
                input.Position = start;
                if ((b0 == 0xFF && b1 == 0xFE) || (b0 == 0xFE && b1 == 0xFF)) return new MusicXmlScoreReader(); // UTF-16 BOM
            }
            else
            {
                input.Position = start;
            }

            int c;
            while ((c = input.ReadByte()) >= 0)
            {
                if (c == ' ' || c == '\t' || c == '\r' || c == '\n') continue;
                if (c == 0x00)
                {
                    // BOM-less UTF-16BE: '<' is 0x00 0x3C.
                    int n = input.ReadByte();
                    input.Position = start;
                    return n == '<' ? new MusicXmlScoreReader() : null;
                }
                input.Position = start;
                return c == '<' ? new MusicXmlScoreReader() : null;
            }
            input.Position = start;
            return null;
        }
    }
}