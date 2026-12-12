# Mondocanto 0.23.1

One performer for a written score.

A score is integer musical time: ticks per quarter, notes with a MIDI pitch, velocity and
articulation, voices, phrase marks, tempo marks and pedal marks. Phrase dynamics are parts
per thousand of the written velocity. 1000 leaves the note as written. 2000 is twice as loud.

Tempo marks (`TempoMark`) ramp the written tempo in parts per thousand: 500 is half speed,
2000 twice as fast. They are the page, so they apply at every expression, including 0.
Pedal marks (`PedalMark`) sustain piano voices: a note whose written release falls inside
the window rings until the pedal lifts, and a restrike of the same pitch damps the previous
note at the new attack. A voice's `Priority` ranks it at a shared onset: with the Lead gesture
the highest rank speaks first and lower ranks wait behind it; at expression 0, or with Lead
isolated out, every rank stays on the written attack.

## Hearing it

Lantern Prelude and Lantern Cadence ship with Mondocanto. Lantern Stride, a four-bar study for
the pianist's hands, and Lantern Strings, a four-bar study for the section's bow, ship beside
them but are not in the rotation: `--piece stride` and `--piece strings` play them.

```bash
dotnet run --project src/Mondocanto.Cli -- render --out lantern.wav
dotnet run --project src/Mondocanto.Cli -- render --out lantern-calm.wav --level 0 --expression 0
dotnet run --project src/Mondocanto.Cli -- render --out lantern-long.wav --seconds 60 --seed 7
dotnet run --project src/Mondocanto.Cli -- render --out lantern-lead.wav --isolate lead --expression 200
dotnet run --project src/Mondocanto.Cli -- render --out stride.wav --piece stride --level 0 --expression 100
dotnet run --project src/Mondocanto.Cli -- render --out strings.wav --piece strings --level 0 --expression 100
```

The default file is one pass of Lantern Prelude at level 3, every voice, and expression 40.
`--seconds` continues into Lantern Cadence and then loops the two pieces.

Every WAV is a **master, not a stream**: the render's peak is scaled to 0 dBFS (full scale), so
the file is loud like a mastered source. A streaming service may turn a master down for delivery;
that is its business, not the file's. The mastering gain is a pure function of the render, so it
stays deterministic, and it applies to every sound (house, rich and sampled) alike.

Level 0 is piano. Level 1 adds strings, level 2 adds horn, and level 3 adds bells.

Expression 0 plays the page: written tempo and pedal marks still apply, but the interpretive
gestures are identity. Expression 100 is the full house reading — each phrase eases forward
and ritards into the cadence, chords roll upward from low to high (40 ms before the phrase's
own share), the melody speaks ahead of the accompaniment, piano chords are voiced top-bright
and inner-soft, tenuto notes lean, and accents and legato hold a little past the written
release. Strings and horn breathe between phrases: they lift before each new phrase and its
first note speaks with a bow bite or a breath bloom. The pianist's hands roll a chord they
cannot reach, arrive late after a leap they cannot make in time, and leave their keys early to
make a leap. The string section's bow arrives late after a bow change it cannot make in time,
and the lateness carries. Where the page writes no phrase marks, the performer reads phrases from the
notes, swells and tapers each one, and gives a voice of flat velocity the weight of the meter. A higher expression scales the same reading further; there is no upper cap.

Intensity chooses which voices play. Each voice names the level at which it enters. Higher
intensity also plays closer to the page. The conductor changes intensity at the next bar line:
a note already sounding keeps its attack, and a note written before the bar that has not sounded
yet follows the new reading. If the new reading wanted it before the bar, it sounds on the bar
line, so a hand never plays its notes out of written order across the change.

A note already sounding at the bar keeps the shape its strike or bow gave it: the decay curve,
the horn swell and the length of its release fade do not change. Its end follows the new reading,
but never before the bar line. A note the new reading cuts releases from the level it has on the
bar, at the instrument's own fade (piano and bell 15 ms, horn 80 ms, strings 100 ms, or half a short
note), so it never clicks off. A piano key whose restrike leaves with the change is no longer
damped: it rises back from where its damper had brought it over the same fade and rings to its
own end. Expression 0 keeps the page's exact damper on the bar.

### Hearing a join

`--change BAR:LEVEL` changes the intensity on a bar, so a bar-line join can be heard. Repeat it
for several changes:

```bash
dotnet run --project src/Mondocanto.Cli -- render --out join.wav --level 0 --expression 100 --change 5:3 --change 8:0
```

Bars count from 1 as played from the start of the render and run on across pieces: Lantern
Prelude is bars 1–8, Lantern Cadence starts at bar 9, and the loop returns to the prelude at
bar 11. A bar line on a piece's written end closes the piece and is not a bar. A change on a
piece's first bar plays that piece at the new level from its start. Any other change lands on
its bar line before a sample of the bar sounds. A change that ends the piece on its bar line
begins no bar on that line: the next piece takes those bar numbers and their changes, at the level
the line was reached at. A piece that sounds nothing begins no bar, whether a host skips or removes
it before a sample of it sounds (`Conductor.Skip`, `Conductor.Remove`) or a change at its very start
cuts it to nothing; the next piece takes its first bar number too. A host change made on a handed-over
first bar after its cues stays with that bar until it sounds, and a newer host change supersedes it.
Several changes on one bar act in the order given, as one change to the last level. LEVEL is any
integer, as for `--level`.
Without `--seconds`, the file ends where the changed prelude ends. A change on a bar the render never begins prints a
notice and the file is still written. A render without `--change` is the same file as before.

The bar grid uses one meter for the whole score (the `Score.BeatsPerBar` the reader settles on), so
for a piece that changes meter — Holst's Saturn (4/4→3/2), Uranus and Mars — `--change` cues and the
technique bar notices after the change can land off the written bar line. The notes themselves play
at their written durations regardless; only the bar-numbered cue grid assumes the constant meter.

The only bound on a score's length is the array that holds its tempo map: one element per tick
plus one, at most 0x7FFFFFC7 (2,147,483,591) elements, the .NET 6+ array limit. A longer score
reports `music.length`. A piece whose sample times would not fit in 64 bits from the sample
where the conductor starts or re-reads it reports `conductor.time` and is not played.

The same seed, score, expression, intensity, sample rate, gesture set and reactive-input
trajectory produce the same samples. A different seed changes how deeply each phrase breathes
and how widely each phrase rolls its chords.

## Reactive inputs

Mondocanto is a plug-in background-music module: a host (a game, say) may change how the music
plays while it renders, and the music follows smoothly in close to real time. The engine offers
generic, game-agnostic knobs; the host decides what they mean — speed up as danger closes in,
darken the register when the scene turns ominous, and so on. Intensity (above) is one such input;
these are the others, each a method on `Conductor` a host may call as often as it likes:

- **`SetTempo(perMille)`** — a global tempo scale in parts per thousand of the written tempo and
  its marks. 1000 is the page, 500 half speed, 2000 twice as fast. It lands on the next bar line
  and eases across that bar (an accelerando or ritardando), so the music speeds up or slows down
  rather than jumping. Frequent calls coalesce to the last one before the bar.
- **`SetExpression(n)`** — the interpretive expression, live: 0 is the metronomic page, higher a
  freer, breathing reading. Lands on the next bar line.
- **`SetRegister(semitones)`** — a global transposition: negative darker and heavier, positive
  brighter and higher. Lands on the next bar line; a note already ringing keeps its pitch until it
  releases. A transposed pitch is held to the MIDI range 0–127 the instruments can sound.
- **`SetArticulation(perMille)`** — a global scale on the sounding note length: below 1000 detaches
  the notes (shorter, more agitated), above 1000 flows them together (longer, more legato). Lands on
  the next bar line.
- **`SetBrightness(perMille)`** — a tone-color tilt: above 1000 leans the spectrum toward the upper
  partials (brighter, edgier), below 1000 toward the fundamental (darker, warmer). It shapes the
  spectrum, not the loudness, and eases smoothly on the mix bus over a fraction of a second rather
  than waiting for a bar line. It works on every sound.

A bar-line change re-reads the piece through the same join as an intensity change: a note already
sounding keeps its attack and the shape its strike or bow gave it, and a chord is never cut in half.
With no reactive input given, every render is byte-identical to the page. The same input trajectory
(the same calls at the same playhead positions) produces the same samples independent of the buffer
size the host mixes in. There is no upper cap on tempo, expression or articulation; only the real
representation bounds (MIDI range, 64-bit sample time, the tick-array limit) constrain.

The command line exposes them as static scales for a whole render and as bar-line cues for a
trajectory:

```bash
dotnet run --project src/Mondocanto.Cli -- render --out fast.wav --tempo 1500
dotnet run --project src/Mondocanto.Cli -- render --out dark.wav --register -12 --brightness 700
dotnet run --project src/Mondocanto.Cli -- render --out rise.wav --seconds 30 --cue 5:tempo=1700
dotnet run --project src/Mondocanto.Cli -- render --out scene.wav --seconds 40 --cue 5:tempo=1300,register=-4,articulation=800 --cue 9:tempo=1600,register=-8
```

`--tempo`, `--register`, `--articulation` and `--brightness` set a scale for the whole render.
`--cue BAR:key=val[,key=val...]` (repeatable) changes the reading on a bar counted from 1 as played
across pieces, like `--change`; the keys are `level`, `expression`, `tempo`, `register` and
`articulation`. Cues play in bar order, and a cue carries the inputs of the bars before it.
Brightness is a bus tilt, not a bar-line reading, so it is set with `--brightness` rather than a cue.
A render with no reactive option is the same file as before.

## Reading a score

`--score file` reads an external score through the score reader and plays it instead of
the house repertoire. MIDI (`.mid`/`.midi`) and MusicXML (`.musicxml`/`.xml`, uncompressed,
and `.mxl`, compressed) are read:

```bash
dotnet run --project src/Mondocanto.Cli -- render --out ode.wav --score listening/ode-to-joy.mid
dotnet run --project src/Mondocanto.Cli -- render --out ode-page.wav --score listening/ode-to-joy.mid --expression 0
dotnet run --project src/Mondocanto.Cli -- render --out ode-xml.wav --score listening/ode-to-joy.musicxml
dotnet run --project src/Mondocanto.Cli -- render --out ode-xml-page.wav --score listening/ode-to-joy.musicxml --expression 0
```

`listening/ode-to-joy.mid` and `listening/ode-to-joy.musicxml` ship with Mondocanto: the same
melody of Beethoven's Ode to Joy (public domain), hand-written once as a one-channel MIDI
file and once as MusicXML. At `--expression 0` the two render byte-identically; the MusicXML
also writes a slur over each four-bar phrase. The MIDI writes none, so at higher expression the
performer reads its phrases from the notes (*Phrasing*, below) and finds the same two four-bar
spans. Every other option works on a loaded score:
`--expression 0` plays the page, `--seconds` loops it, `--change` moves the intensity at its
bar lines, and the technique notices print as for the house pieces. `--score` overrides
`--piece`.

The reader is a seam, not a MIDI corner. `IScoreReader` reads one format onto the same
`Score`; the static `ScoreReader` facade chooses the reader by the file's magic bytes (and,
for a named path, its extension) and names the score after the file. `MidiScoreReader` and
`MusicXmlScoreReader` both plug in here. Each format's parser is separate from its
events-to-score mapping, and the mapping conventions every format shares live in
`ScoreMapping`: the General MIDI program map onto the four house timbres, written tempo as
per-mille spans, and sustain as pedal windows.

What MIDI reads as:

- **Time.** The header's ticks per quarter is `Divisions`. SMPTE division is reported, not
  guessed. The written length is the last note's end.
- **Voices.** Format 0 gives one voice per channel that carries notes; format 1 one voice per
  track that carries notes, so a tempo-map track gets none. Format 2's independent patterns
  are read on one shared timeline and reported. The first program change on the channel the
  notes sound on names the timbre through the General MIDI map: struck and plucked decay
  reads as piano (pianos, guitars, basses, pizzicato, harp), sustained ensemble tone as
  strings (organ, bowed strings, pads), one wind or lead line as horn (brass, reeds, pipes,
  synth leads), and struck colour as bell (mallets, percussion, effects). The percussion
  channel reads as bells. Without a program change the voice is piano. Every voice enters at
  level 0 with priority 0 and an automatic hand.
- **Notes.** Each note-on pairs with the oldest unreleased note-on of the same channel and
  pitch; a note-on with velocity 0 is a release. MIDI carries no notation, so every note is
  Sustain as written — no articulation is invented. An unreleased note is held to the end of
  its track and reported.
- **Tempo and meter.** The first tempo event is the written tempo (120 without one); each
  later change becomes a flat per-mille tempo mark holding to the next change or the sounding
  end — the page, at every expression. The last span covers a pedal ring past the written
  length, so a pedaled tail keeps the tempo it was held at. The first complete time
  signature is the meter in quarters per bar — 6/8 bars at three quarters, not six (4 without
  one); a meter that is not a whole number of quarters rounds and reports it.
- **Pedal.** CC64 is channel state: it sustains every piano voice sounding on that channel,
  wherever the controller is written — a separate controller track still pedals the staves
  of its channel. A pedal still down at the end rings one tick past the written length, so
  the last release is covered. Sustain on a non-piano voice is reported, not mapped.
- **Phrases.** MIDI carries none, so a MIDI-loaded score has no phrase marks. The performer
  reads phrases from its notes instead (*Phrasing*, below). MusicXML writes them (below).

What MusicXML reads as — the notation MIDI cannot carry:

- **Time.** Each part's `<divisions>` are normalized to one ticks-per-quarter for the whole
  score (the least common multiple, so every duration converts exactly; if that overflows it
  rounds to the largest divisions and reports it). `<backup>` and `<forward>` move the
  cursor; rests advance it. The written length is the last note's end.
- **Voices.** One voice per part, or one per part-and-`<voice>` where a part splits. The
  `<voice>` label is read as written, so non-integer labels (`upper`, `lower`) group as distinct
  voices just as integer ones do; a direction's `<voice>` targets the matching label. Integer
  labels order numerically (1, 2, 10), named labels ordinally. The timbre comes from the part's
  `<midi-instrument>` through the General MIDI map (the percussion channel reads as bells);
  without one the voice is piano. Every voice enters at level 0 with priority 0 and an automatic hand.
- **Notes.** `<pitch>` (step/alter/octave) maps to a MIDI number, `<duration>` to ticks, and
  `<velocity>` to a MIDI velocity (80 without one). The note's `dynamics` attribute also sets a
  velocity: it is a percentage of the forte reference (90), so `dynamics="100"` sounds velocity
  90 and `dynamics="50"` sounds 45, clamped to 1–127; a written `<velocity>` wins over it.
  `<tie>` merges tied notes into one; `<chord>` shares an onset; grace and unpitched notes are
  skipped with a diagnostic. A pitch outside 0–127 is reported and skipped.
- **Transpose.** A transposing part's `<attributes><transpose>` is applied, so it sounds at
  concert pitch: the written pitch plus `<chromatic>` semitones and 12 per `<octave-change>`
  (a B-flat clarinet's written C4 sounds B-flat3). `<diatonic>` is staff-step spelling and does
  not shift the sounding pitch. The transposition carries forward through the part like
  divisions and can change mid-part; a transposed pitch outside 0–127 is reported and skipped.
- **Articulation.** Staccato, accent and tenuto read as written; a note under a `<slur>` is
  legato unless it names its own articulation. This is what lets the string section's bow
  slur and the tenuto lean on an external score.
- **Phrases and dynamics.** A `<slur>` span becomes a phrase mark — the span rubato eases and
  strings/horn breathe over. `<dynamics>` (ppp…fff) become flat phrase-dynamic spans and
  `<wedge>` hairpins become ramps between the written levels; a sforzando accents the note on
  its attack. Hairpins carry their `number`, so several simultaneous hairpins in one part each
  pair with their own start/stop rather than crossing. Dynamics are parts per thousand of the
  written velocity, the page at every expression. A slur and the dynamics written under it merge
  into one phrase, so the written level always sounds and the slur still gives rubato and breath
  their span.
- **Tempo and meter.** `<sound tempo>` and `<metronome>` are the written tempo (120 without
  one); later changes become flat per-mille tempo marks through `ScoreMapping`, the last
  span covering a pedal ring. The first `<time>` is the meter in quarters per bar — numerator ×
  4 / beat-type, so 6/8 bars at three quarters and 12/8 at six (4 without one); a meter that is
  not a whole number of quarters (5/8) rounds to the nearest quarter and reports it.
- **Pedal.** `<pedal type="start/stop/change">` maps through the shared sustain windows for
  piano voices only; a pedal still down at the end rings one tick past the written length.
  Pedal on a non-piano voice is reported, not mapped.
- **Chord symbols.** `<harmony>` reads as an accompaniment, on by default, so a lead sheet or an
  ABC-exported score whose chords live only in the symbols is no longer a bare melody. Each symbol
  sounds from its onset to the next symbol (or the written end), voiced from its `<kind>`,
  `<root-alter>`, `<degree>` edits (add/alter/subtract), `<bass>` and `<inversion>`. Every kind the
  MusicXML spec defines that can be voiced is voiced — triads, sevenths, sixths, ninths, elevenths,
  thirteenths, suspensions, the augmented-sixth chords (Italian/French/German/Neapolitan), Tristan
  and power; a kind with no chord (`none`, an undefined `other`, an unknown kind) or a numeral-only
  `<function>` is reported, never dropped silently. The accompaniment is one voice below the
  melody's priority, so the tune still leads, and the performer's roll, voicing, hands and breath
  take it as any voice. Its instrument follows the harmony part's `<midi-instrument>`; piano without
  one. The character adapts to the written tempo and meter, played like a real accompanist rather than
  a mechanical oom-pah. At a quarter-note tempo of 100 bpm or more it comps, in a style the meter
  chooses: a **waltz** in a triple meter (bass in octave 2 on beat 1, the chord in octave 3 on beats 2
  and 3), **stride** in a duple or quadruple meter (bass on the strong beats, the chord on the weak),
  and **pop comping** in a fast quadruple meter (160 bpm or more: bass on the strong beats, the chord
  pushed onto every offbeat eighth). Slower it breathes as an **arpeggiated ballad** (60–99 bpm: bass
  on the downbeat, one chord tone per beat after it, cycling), or holds **sustained** block chords
  below 60. Comping strikes are an eighth long. A symbol shorter than two quarters is one block at any
  tempo. The meter is the reader's quarters-per-bar, so a compound meter reads in its quarters (6/8 as
  three, 12/8 as six). The upper chord is voice-led — each symbol takes the inversion that moves least
  from the previous chord, so the harmony connects instead of jumping in root position. A written
  `<bass>` or `<inversion>` is the page and wins; otherwise the least-motion inversion sets the bass
  too (the Neapolitan sixth still defaults to first inversion). The bass is active: a chromatic
  approach note leads into the next chord's root on the last eighth of a span, and a span of four
  quarters or more walks its strong beats between the root and the fifth. A pedal window per symbol
  (piano only) lets the harmony ring through its span and lift at the change. The velocities carry the
  weight of the meter and the bass/chord roles — bass 80, chord 75, times 1100‰ on a downbeat, 1050‰
  on the half-bar of an even meter of four or more quarters, 950‰ between the beats — and the
  performer's phrasing breathes over the voice at expression > 0. When a part already writes
  chords, the harmony is realized by those written notes and no accompaniment is generated over them
  (reported, not doubled). A notice names how many symbols were read and the character chosen. The
  MIDI reader is unchanged — abc2midi's chord track already carries the harmony.

Reading limits, not engine changes: phrase marks are score-wide (the engine's model), so
dynamics in simultaneous parts follow the one phrase winner at a tick rather than each part
independently, and overlapping hairpins in one voice share that voice's one dynamic contour. A
part's first `<transpose>` applies to the whole part; per-staff transposition (`<transpose
number="…">` on a multi-staff part) is not yet separated by staff. Additive meters are not
summed: a sum (`<beats>3+2</beats>`) is not parsed and falls back to 4, and a composite
(`2/4 + 3/8`) reads only its first signature. A measure's cursor snaps to its bar line, so a
short last voice does not pull the next downbeat early.

Malformed or truncated input is reported as diagnostics (`midi:` or `musicxml:` lines on
standard error), never thrown: a damaged track or part keeps the notes read before the
damage, the other tracks/parts are still read, and a header declaring more tracks than the
file holds is reported. A playable file still renders; a score the performer refuses —
SMPTE time, zero divisions — or a score with no notes to play exits non-zero and writes
nothing. There is no reader-side cap on tracks, parts, notes, tempo or length; the only bound
is the engine's tick-array limit. An existing WAV file is still left untouched.

## Gestures

The interpretive gestures are flags on `PerformancePlan.Gestures` (`HouseGestures`): Rubato,
Roll, Lead, Voicing, Tenuto, Agogic, Breath, Hands, Bowing and Phrasing. The default is All. Written marks — tempo, pedal,
phrase dynamics, articulation — are the page and always apply. BowCarry is an extra opt-in gesture
(one bow's carry, below) that is **not** in All, so the default render and `--isolate all` never
see it; add it explicitly with `--isolate all,bowcarry` or `--isolate bowcarry`.

`--isolate` renders a subset for listening comparisons, comma-separated:

```bash
--isolate lead              # melody lead only, scaled by --expression
--isolate roll              # chord roll only
--isolate voicing,tenuto,agogic
--isolate breath            # strings and horn breath between phrases
--isolate hands             # the pianist's hands: reach rolls, late leaps, early release
--isolate bowing            # the string section's bow: late bow changes
--isolate bowcarry          # one bow's carry: mid-note bow changes on a long slur (opt-in)
--isolate all,bowcarry      # the house reading plus one bow's carry
--isolate rubato,phrasing   # rubato over the phrases read from an unmarked score's notes
--isolate none              # the page with no interpretive gesture
```

At expression 100 and intensity response 1000 (level 0) the melody lead is 20 ms per priority
rank. Higher intensity plays closer to the page and scales the lead down, so for a clean
timing series use level 0: `--isolate lead --level 0 --expression 50/200/600` gives
10/40/120 ms per rank — a series for judging which timing scale is perceptually relevant.

### Phrasing

Most MIDI files, and many generated scores, write no phrase marks. Without a span, rubato,
breath and the per-phrase roll have nothing to shape, so such a score used to play the same at
every expression. With the Phrasing gesture (in All, so on by default) the performer reads
phrases from the notes of every stretch that no written phrase mark covers. Written marks always
win where they are: an inferred phrase never overlaps one, and it never writes a dynamic.

**Where a phrase ends.** The performer follows the top note of each onset across every voice of
the page, at every level, so an intensity change never moves a phrase. A boundary is likelier:

- after silence: the whole score resting (strongest), or the top line resting an eighth or more;
- after a note held at least twice as long as the one before it, or longer than the next;
- after a cadence-like arrival: a note of a beat or more, on the beat, reached by step (more so
  on a downbeat);
- before a leap of a fifth or more (7 semitones).

The phrases group in whole bars where they can, preferring four bars, then two or eight. A
phrase lasts at least the longer of 2 bars and 4 quarters, and at most the longer of 8 bars and
16 quarters, where the notes allow: a note longer than that is never split, and an unmarked
score shorter than that is one phrase. A pickup within a beat of the bar line belongs to the
phrase it leads into. A phrase runs from its first onset to its last note's release. An open
stretch between written marks that is shorter than the shortest phrase is left alone.

**How it is played.** An inferred phrase is shaped like a written slur: rubato eases and
ritards over it, strings and horn breathe into it, and its chords draw their roll width. Its
draws come from their own seeded streams, so inferring never moves a written phrase's draw. At
expression 100 and level 0 it also:

- **swells and tapers**: from 940 ‰ of the written velocity at its start to 1120 ‰ at 60 % of
  the span, then down to 920 ‰ at its end;
- **feels the meter**, for a voice written at one flat velocity only (a voice that writes its
  own velocities already says where the weight falls): 1100 ‰ on a downbeat, 1050 ‰ on the
  half-bar of an even meter of four or more quarters, 950 ‰ between the beats, the beats
  themselves as written.

Both scale with expression and the intensity response, like the other gestures. Expression 0,
or Phrasing isolated out, plays the page. The command line says what the reading found:

```text
notice: ace: music.phrase: the score has no phrase marks: the performer reads 15 phrases from the notes, with a metric accent on 1 voice of flat velocity
```

A score whose marks leave stretches open names how many phrases fill them. With Phrasing
isolated out, a score with no phrase marks prints that rubato and breath have nothing to shape.
At expression 0, and for a score whose marks cover every onset, nothing is printed.

### Breath

Breath is heard as how a phrase starts, not as a later attack. The first onset of a strings
or horn voice inside each phrase mark is a breath onset; piano and bell are struck and never
breathe, and notes outside every phrase mark do not either. At expression 100 and level 0:

- **The lift.** The same voice's earlier notes end before its earliest attack in the new
  phrase: 90 ms for
  strings, 120 ms for horn. The release fade tapers the tail, then there is real silence. A
  legato or accent tail that overlapped the phrase start is cut the same way. A note keeps at
  least one sample, so a very large expression can leave a short note almost nothing.
- **The bow bite (strings).** The bow grips: the tone rises to 40 % in 12 ms, then eases to
  full by 70 ms, the same moment the page's attack reaches full. It speaks sooner, not later.
- **The bloom.** The upper partials start at 45 % (strings) or 40 % (horn) of their weight
  and catch up behind the fundamental, 40–70 ms for strings and 30–60 ms for horn, so the note
  turns from dark to bright.
- **The vibrato onset (strings).** 50 ms of straight tone, then the vibrato grows to full depth
  over 150 ms.

The lift and the bloom scale with expression and with the intensity response; the bite reaches
its full shape at expression 100. Expression 0, or Breath isolated out, renders exactly the page.

### Hands

One pianist with two hands plays every piano voice of a score. `Voice.Hand` names the hand of a
piano voice (`Left` or `Right`); `Auto`, the default, splits each onset by pitch: the left hand
takes the low keys, the right hand the high ones. The split keeps each hand to five fingers and
within its reach, then on time for its next leap, then travelling least, then each key in its
register (left below middle C). Auto keys never cross each other; a fixed voice may cross. A key
struck by two voices is one key; a key written in both hands goes to the hand with fewer keys. The plan reads the whole page, every voice at every level, so
an intensity change never moves a key to the other hand. Only a piano voice may name a hand.

The house pianist's hand is physical and does not scale with expression:

- **Reach**: one hand strikes a chord at most 14 semitones wide (a major ninth), with five fingers.
- **Travel**: a move whose old and new keys fit inside the reach is free — the fingers cover
  it, so the prelude's C4 to A4 costs nothing. Past that the hand travels 60 ms per octave:
  C4 to C7 is 22 semitones past reach and takes 110 ms.

**What the page asks.** `Technique.Check(score, notices)` reports each chord a hand cannot reach,
each onset with more keys than fingers, and each leap the hand cannot travel in the written
time. Leaps are timed at the written tempo and tempo marks, never rubato, so the notices are the
page: the same for every seed, expression, intensity and gesture set. They never stop a
performance. The command line prints them to standard error as `notice:` lines and still writes
the file. The shipped Lantern pieces raise none; Lantern Stride raises three.

**How it is played.** Expression 0, or Hands isolated out, plays an impossible passage exactly as
written. With the Hands gesture, at expression 100 and level 0:

- **Reach roll.** A chord one hand cannot hold rolls over 60 ms in the order its keys already
  sound: upward, unless the melody lead put the melody first. It replaces a narrower house chord
  roll rather than adding to it, and it never moves a key earlier.
- **Late arrival.** A hand strikes after its previous keys and after its travel, so its own
  attacks never change order. A leap it cannot make in time lands late, and the lateness
  carries: the next attack measures from where the hand really is, so an impossible run drifts
  behind until the music gives the hand time.
- **Early release.** Before a leap the hand leaves its keys the travel time before it lands, so a
  stride bass detaches from its chord. A pedaled note keeps ringing: the pedal holds the sound.
  The written release still decides pedal coverage, and a late pedaled note keeps the pedal lift;
  a key the hand reaches only after the pedal lifts is not held and keeps its length.

The roll, the travel and the release scale with expression and the intensity response, like
the other gestures, from nothing at expression 0. A leap whose written time may fit within the
rounding of a tempo mark is not reported.

Skip and remove follow `Conductor.Skip` and `Conductor.Remove`. The conductor copies the
list it is given.

An existing WAV file is left where it is.

### Bowing

A strings voice is a section, and the section bows together. Its notes are played by desks: a
desk sounds one note at a time, so a divisi chord is several desks, each bowing its own line.
The plan reads the whole page, every voice at every level, so an intensity change never moves a
note to another desk. A legato note that begins no later than its desk's previous note stops
sounding is slurred into the same bow — the bow never leaves the string. Any other note starts
a new bow, and the bow must reverse between strokes.

The house bow is physical and does not scale with expression:

- **Bow change**: two separate-bow attacks of one desk must be at least 120 ms apart — the bow
  needs that long to stroke and reverse. Slurred notes share a bow and need no reversal, so a
  fast legato run asks nothing impossible. 120 ms is a house guideline, not a law of the body:
  tempo, dynamic and the player's bowing change it.

**What the page asks.** `Technique.Check(score, notices)` reports each bow change a desk cannot
make in the written time (`music.bow`). Like the hand notices these are timed at the written
tempo and tempo marks, never rubato, so they are the page: the same for every seed, expression,
intensity and gesture set, and never a reason to stop a performance. Where a tempo mark's
rounding leaves it open, the player gets the benefit: a gap that may be long enough fits. The
shipped Lantern pieces raise none; Lantern Strings raises three.

**How it is played.** Expression 0, or Bowing isolated out, plays an impossible passage exactly
as written. With the Bowing gesture, at expression 100 and level 0:

- **Late arrival.** A bow change the page asks too fast lands late: the desk's attack waits for
  the bow to stroke and reverse, and the lateness carries — the next attack measures from where
  the bow really is, so an impossible run drifts behind until the music gives the bow time. A
  desk's attacks never change order, and a passage the bow can manage is left exactly as written.
- **Across a bar-line join.** An intensity change re-reads the piece and clamps a pending note the
  new reading wanted before the bar to the bar line. The bow interval is then re-enforced across
  the join: the clamped note and the bows after it keep the new reading's spacing and never
  overlap, the lateness carries as before, and a note that already sounded keeps its attack as the
  bow's anchor. The anchor is the desk's last sounded attack and survives successive joins, even
  when an earlier join dropped the note that finished before its bar; an older held note never
  replaces a later one. A held note anchors the bow at its bow end — the sounding end before the
  agogic tail — not at the tail the finger holds past it. A join the bow already manages is left
  untouched. A bow clamped to the bar at the end of 64-bit time, whose sounding end no longer fits,
  reports `conductor.time` rather than sounding a truncated stroke.
- **Into the breath.** The breath lift opens silence before a phrase entrance across the whole
  section. A note the bow has carried to that entrance or past it cannot stop before a phrase that
  has already begun, so it is left silent rather than sounding into another desk's entrance. A held
  note still releasing at the bar cannot be cut below its click-free release, so the entrance waits
  out that release plus the lift. The whole onset re-times with the entrance so the melody still
  leads: the breathing voice's entrance and its later notes move to keep the bow's spacing, a
  lower-priority breathing voice sharing the onset waits with its whole pending spacing, and the
  lower-priority struck voices there move with it too, their lead spacing preserved — piano damping
  is settled again at the moved attacks, so a restrike that waited still damps its key at its new
  attack. A higher-priority voice keeps its written attack (it outranks the melody and may speak
  first), and a note that already sounded never moves. A delay that would push a note past the end
  of 64-bit time reports `conductor.time`. An entrance the bow still held pending has not breathed
  yet, so clamping it to the bar still opens the lift. A return to an outer phrase after an inner one
  is no new entrance: the voice already breathed it, even across successive joins. A voice entering
  the phrase partway through at the join — its first written note before the bar, dropped because the
  voice was not playing there — still speaks with the bow bite or breath bloom on the entrance the
  join leaves, written and inferred phrases alike.

The bow change scales with expression and the intensity response, like the other gestures, from
nothing at expression 0. A bow change whose written time may fit within the rounding of a tempo
mark is not reported. Neither the join re-spacing nor the breath lift moves a shipped piece: their
strings are slurred, so the bow is identity on them.

**One bow's carry (opt-in).** A real bow holds only so much sound: the BowCarry gesture models the
change a long slur forces. It is not in the default gesture set, so the shipped renders — the
prelude's strings are one ~27 s legato slur — never see it; turn it on with `--isolate bowcarry` or
`--isolate all,bowcarry`. The house carry is 8 s of real sounding time (`HouseStyle.BowCarryMs`), a
guideline like the bow change, not a law of the body; it is physical time and does not scale with
expression. With the gesture, at expression 100:

- **Mid-note change.** When the bow runs out inside a note, it changes there: the tone dips to 45 %
  over 12 ms as the bow releases pressure, then re-grips and recovers to full over 60 ms
  (`BowChangeDipFallMs`/`RiseMs`/`LevelPerMille`). The attack and end stay as written — a bow change
  on a sustained tone is a dip, not a late note. A note longer than two carries changes again, each
  measured from the last change. The dip sounds on every sound (house, rich and sampled).
- **Boundary change.** When the bow runs out before an attack, the next note starts a fresh bow and
  waits the reversal interval as any separate bow does; the lateness carries. A boundary the bow
  reaches still on the string needs no wait.
- **Across a join.** The bow start — the last bow-start attack or mid-note change — carries in the
  desk's seed across successive joins, even when an earlier join dropped the note that finished
  before its bar, so the next bow measures from where the bow really is. A change pushed past the
  end of 64-bit time reports `conductor.time`.

BowCarry exercises the same bow as Bowing, so the reversal timing applies under it too — a separate
bow the page asks too fast also arrives late, and the lateness carries — and adds the carry on top.
Expression 0, or BowCarry isolated out, is the page. The gesture raises no page notice: the carry
is a playing choice, not a fault of the page, so the shipped pieces stay clean.

### Instruments

`Technique.Check` also reads the page for the other players. Like the hand notices these are
the page: timed at the written tempo and tempo marks, the same for every plan, every voice at
every level, and never a reason to stop a performance. Notices come in five groups, each in
written order: hands, then bow, then one horn player, then horn breath, then range.

- **One horn player** (`music.horn`). A horn voice is one player and sounds one note. An onset
  where a horn voice strikes two notes together, or starts a note while its previous note still
  sounds (by written ticks; a note that ends on the next attack is done), is one notice naming
  every note involved. Two horn voices are two players. A strings voice is a section, so a
  divisi chord like the prelude's open fifths is fine.
- **One breath** (`music.horn`). A horn line runs from an attack to its furthest release, until
  a written rest of at least 150 ms; a line that sounds longer than 12 s is one notice naming
  the note that starts it and the note whose release ends it. A written staccato counts at the half
  length the performer plays it. A phrase mark alone is no rest. Where a tempo mark's rounding
  leaves it open, the player gets the benefit: a rest that may be long enough is a breath, and
  a line is reported only when it is certainly too long. 12 s is a house guideline, not a law
  of the body: register, dynamic and player change it.
- **Sounding ranges** (`music.range`). Written as they sound, never transposed: piano A0–C8
  (MIDI 21–108), strings as a section E1–G7 (28–103, the double bass's E1 to a conservative
  violin top), horn B1–F5 (35–77). The bell has no range. One notice per note outside.

The shipped Lantern pieces raise none of these. The prelude's horn breathes before bar 7: a
sixteenth rest after its A3 splits its eight bars into two lines of 6.5 s and 6.7 s, where the
written legato through bar 7 would have run 13.3 s on one breath.

## Sound

`--sound house|rich|sampled` chooses the tone. `house` (the default) is the shipped additive voice,
so every existing render is unchanged. `rich` is an opt-in richer reading of the same four timbres;
`sampled` plays real recorded instrument samples (see [Sampled](#sampled) below):

```bash
dotnet run --project src/Mondocanto.Cli -- render --out lantern-rich.wav --sound rich
dotnet run --project src/Mondocanto.Cli -- render --out strings-rich.wav --piece strings --level 0 --expression 100 --sound rich
dotnet run --project src/Mondocanto.Cli -- render --out ode-rich.wav --score listening/ode-to-joy.musicxml --expression 100 --sound rich
```

Rich keeps the same note times, gestures and expression as house — it changes only the tone:

- **Piano.** Twelve partials with register-dependent stiffness and decay (the bass rings longer
  and is more inharmonic), three detuned strings per key so they beat, a velocity spectral tilt
  (a harder strike is brighter), and a brief hammer thump at the strike.
- **Strings.** A section of four detuned desks (chorus and beating), eight partials, a body
  formant near 300 Hz, a velocity tilt, and a brief bow hiss at the attack. The bow bite, bloom
  and vibrato onset of the Breath gesture are unchanged.
- **Horn.** Ten partials, a tube formant near 600 Hz, a velocity tilt, and a brief breath noise.
  The breath bloom is unchanged.
- **Bell.** Eight inharmonic partials with a strike tone and a brief strike noise.
- **Hall.** A deterministic hall reverb on the bus (four comb filters into two all-pass sections)
  adds a sense of space and a decaying tail after the notes end. A one-pass rich export mixes two
  extra seconds of silence so the hall decays into it rather than being cut off mid-tail;
  `--seconds` playback carries the same hall across pieces. The rich partials are band-limited to
  the sample rate's Nyquist, so none fold back as a spurious tone.

Rich is deterministic: the same seed, score, expression, intensity, sample rate, gesture set,
sound and reactive-input trajectory always produce the same samples, independent of the buffer
size a host mixes in. The noise
and unison are pure functions of each note's identity and age, and `rich` is part of the
determinism key. The house sound is unchanged by it: house renders stay byte-identical to the previous release, and rich
never changes how the house pieces sound. The four timbres and the score-reading
seam are unchanged — rich is a rendering style over the same instruments, not new ones.

### Sampled

`--sound sampled` plays real recorded instrument samples for the four house timbres instead of
synthesizing them. It is opt-in; `house` and `rich` are unchanged.

```bash
scripts/fetch-samples.sh   # one-time: fetch the samples into samples/ (gitignored)
dotnet run --project src/Mondocanto.Cli -- render --out lantern-sampled.wav --sound sampled
dotnet run --project src/Mondocanto.Cli -- render --out moonlight-sampled.wav --score listening/beethoven-moonlight-op27no2-mvt1.mid --expression 100 --sound sampled
dotnet run --project src/Mondocanto.Cli -- render --out winter-sampled.wav --score listening/vivaldi-winter-rv297-mvt1.mid --expression 100 --sound sampled
```

The samples are not in the repository: `scripts/fetch-samples.sh` fetches them once into `samples/`
(gitignored), and they keep their own licences — see [`listening/SAMPLES.md`](listening/SAMPLES.md).
After the fetch, normal use needs only `--sound sampled`. Without the samples, `--sound sampled`
reports `samples:` and writes nothing; `house` and `rich` never need them.

- **Piano.** Ivy Audio *Piano in 162*, a Steinway B grand: five dynamic levels and two round-robins
  per note, chromatically sampled. Velocity crossfades between the adjacent dynamic layers, so a
  crescendo glides rather than stepping at a layer edge; repeated strikes alternate round-robins so
  a trill never machine-guns. At a note's release — or a pedal lift — the recorded **damper fall**
  from the matching pedal-off take sounds, so a damped note stops with the piano's own recorded
  damper sound. The fall rings briefly past the written release, as the hall tail does. A high note
  whose take decays to silence with no damper thump has no fall to splice — it just stops cleanly.
- **Strings.** VSCO-2-CE cello, viola and violin sections plus a solo violin (CC0). The recordings
  carry one player's deep amplitude vibrato, so the sustain is leveled to a steady section tone — a
  real section's vibrato desynchronizes across desks — while the bow catch and the pitch vibrato stay.
  Sustained notes loop their take, so a long bow never runs out of sample. The loop points are chosen
  by waveform correlation — the head window and the tail that wraps into it are aligned in phase (the
  body length rounded to the take's pitch period) so the seam is level-stable, not left at fixed
  attack/release points whose local correlation swings. The crossfade weights blend equal-power
  (level-exact for uncorrelated material) toward linear (level-exact for the correlated material the
  search chose) by the measured correlation, so the wrap neither dips nor bumps. A section take's
  recorded bow-change dip is located before flattening levels it and excluded from the loop, so it
  does not repeat once per pass; the loop ends before the take's recorded release, so it never dips
  into the fade. A note's release follows the recorded bow lift's own contour (the vibrato smoothed
  out, a lift only falls) rather than a linear ramp.
- **Horn.** VSCO-2-CE french horn (CC0), sustained and staccato takes; a staccato note picks the
  staccato recording. Sustained notes loop and release like the strings.
- **Bell.** VCSL tubular bells (CC0), with dynamic layers and round-robins, velocity-crossfaded.

Sampled keeps the same note times, gestures and expression as house — it changes only the tone.
Velocity, articulation, pedal and every gesture's timing are honoured exactly: the performer still
places the attacks, rolls, leads, breaths and damper falls, and the sample plays under that envelope.
The strings' and horn's recorded release is shaped into the house fade window, so a breath lift still
opens real silence before a phrase entrance. Pitch is resampled from each take's recorded root with
cubic interpolation; the hall reverb rings on the sampled bus as it does on rich, and a one-pass
sampled export mixes the same two-second tail (which also carries the piano's damper fall).

Sampled is deterministic: the same seed, score, expression, intensity, sample rate, gesture set,
sound, reactive-input trajectory **and sample library** always produce the same samples, independent
of the buffer size a host mixes in. Round-robin and layer choice are pure functions of the note's identity, never of playback
history. The house sound is unchanged: house renders stay byte-identical. The engine decodes WAV and
reads the sample maps itself (a minimal SFZ reader and filename scanning) — no audio library is
linked, and the library still targets netstandard2.1 with System.* only.

## Repertoire

Real public-domain scores ship in `listening/` and play through the same reader seam as any
external score (`--score`). They are complete pieces and movements, not excerpts:

- **Piano** — Bach WTC I Prelude No. 1 BWV 846; Beethoven Moonlight Sonata Op. 27 No. 2 (all three
  movements); Debussy Clair de lune; Satie Gymnopédie No. 1; Joplin The Entertainer; Grieg In the
  Hall of the Mountain King (piano arrangement).
- **Strings / orchestra** — Mozart Eine kleine Nachtmusik KV 525 (all four movements); Vivaldi
  Spring and Winter (all three movements each); Bach Cello Suite No. 1 BWV 1007 (all seven
  movements, solo cello); Grieg Åse's Death and Anitra's Dance; Tchaikovsky Violin Concerto Op. 35
  (all three movements) and the Swan Lake Neapolitan Dance; Dvořák Symphony No. 9 "From the New
  World" (all four movements).
- **Holst** — The Planets: all seven movements. Jupiter, Venus and Mercury are the OpenScore
  engraving/MIDI (CC0); Mars, Saturn, Uranus and Neptune are bar-by-bar transcriptions of that CC0
  engraving, verified against the score (Neptune includes the fading wordless choirs). The composition
  is public domain; the four transcriptions are Apache-2.0 with the repo (see listening/REPERTOIRE.md).

```bash
dotnet run --project src/Mondocanto.Cli -- render --out moonlight.wav --score listening/beethoven-moonlight-op27no2-mvt1.mid --expression 100
dotnet run --project src/Mondocanto.Cli -- render --out new-world.wav --score listening/dvorak-symphony-no9-op95-mvt2.mid --expression 100 --sound rich
dotnet run --project src/Mondocanto.Cli -- render --out jupiter.wav --score listening/holst-the-planets-jupiter.mxl --expression 100
```

Every option works on them: `--expression 0` plays the page, `--sound rich` the richer tone,
`--seconds` loops, `--change` moves the intensity at their bar lines. The orchestral scores carry
General MIDI programs, so they map onto the four house timbres (strings, winds/brass as horn,
pitched percussion as bell, harp/piano as piano; unpitched percussion is skipped, as the reader
documents); the technique notices print as for the house pieces.
Sources, editions, typesetters and per-file licences are in [`listening/REPERTOIRE.md`](listening/REPERTOIRE.md).
The compositions are public domain; the score files keep their own licences (a few are CC BY-SA,
credited there). The Lantern pieces and the Ode-to-Joy page sound as before.

## Install

### Prerequisites

- **Git**
- **.NET 10 SDK** (`10.0.100` or later, as pinned in `global.json` with `rollForward: latestFeature`)

While the core library (`src/Mondocanto`) targets `netstandard2.1`, both `src/Mondocanto.Cli` and `tests/Mondocanto.Tests` target `net10.0`.

On Windows, install the .NET 10 SDK with `winget` or from the [official .NET downloads page](https://dotnet.microsoft.com/download/dotnet/10.0):

```powershell
winget install Microsoft.DotNet.SDK.10
```

Verify the SDK is available:

```bash
dotnet --list-sdks
```

### Clone and verify

No separate initialization script is required; NuGet packages are restored automatically on build or test:

```bash
git clone https://github.com/hodgemann/Mondocanto.git
cd Mondocanto
dotnet test
```

## Build

The library targets `netstandard2.1`. The command-line tool and the tests target `net10.0` and use the .NET SDK in `global.json`.

```bash
dotnet build
dotnet test
```

## Layout

| Path | Contents |
| --- | --- |
| `src/Mondocanto` | score, performer, hands, bowing, technique notices, conductor, synthesizer, sample library and sampled voice, WAV writer, repertoire, score readers (MIDI and MusicXML) |
| `src/Mondocanto.Cli` | `mondocanto render` |
| `tests/Mondocanto.Tests` | performer, conductor, synthesizer, hands, bowing, instrument, WAV, sampled sound, MIDI and MusicXML reader tests |
| `scripts/fetch-samples.sh` | one-time fetch of the recorded samples for `--sound sampled` |
| `samples/` | recorded samples (gitignored; fetched, not committed) — see `listening/SAMPLES.md` |

## Licence

Mondocanto is licensed under the [Apache License, Version 2.0](LICENSE).

Copyright 2026 🪿 MAXIMUM GOOSE LABORATORY.
