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
    /// path, its extension) and reads the score. MIDI is the first format; a MusicXML reader
    /// plugs in beside <see cref="MidiScoreReader"/> with its own magic or extension branch and
    /// reuses <see cref="ScoreMapping"/>. An unrecognized format is reported, not thrown.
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
            Score score = extension == ".mid" || extension == ".midi"
                ? new MidiScoreReader().Read(file, issues)
                : Read(file, issues);
            string id = Path.GetFileNameWithoutExtension(path);
            if (!string.IsNullOrWhiteSpace(id)) score.Id = id;
            return score;
        }

        /// <summary>Reads a score stream, choosing the reader by its magic bytes.</summary>
        public static Score Read(Stream input, IList<string> issues)
        {
            if (input == null) throw new ArgumentNullException(nameof(input));
            if (issues == null) throw new ArgumentNullException(nameof(issues));
            long origin = input.CanSeek ? input.Position : 0;
            var head = new byte[4];
            int read = 0;
            while (read < head.Length)
            {
                int n = input.Read(head, read, head.Length - read);
                if (n <= 0) break;
                read += n;
            }
            if (read == 4 && head[0] == (byte)'M' && head[1] == (byte)'T' && head[2] == (byte)'h' && head[3] == (byte)'d')
            {
                if (input.CanSeek)
                {
                    // The score starts where the caller was positioned, not at byte zero.
                    input.Seek(origin, SeekOrigin.Begin);
                    return new MidiScoreReader().Read(input, issues);
                }
                var whole = new MemoryStream();
                whole.Write(head, 0, read);
                input.CopyTo(whole);
                whole.Position = 0;
                return new MidiScoreReader().Read(whole, issues);
            }
            // A MusicXML reader branches here on its XML root element or file extension.
            issues.Add("score: unrecognized format; the file does not begin with a MIDI MThd header");
            return new Score { Id = "score" };
        }
    }
}
