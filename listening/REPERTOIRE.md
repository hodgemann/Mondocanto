# Shipped repertoire — sources and licences

The score files beside this document are real public-domain scores, imported through the
score reader (`render --score <file>`). The **compositions** are public domain worldwide.
Each **file** carries the licence of the edition/engraving it was taken from, listed below.
The Mondocanto code stays Apache-2.0; these data files keep their own licences.

- **Public Domain** — no obligations.
- **CC BY-SA** — credit the typesetter, include a link to the licence, and keep the file share-alike:
  if you modify and redistribute one of these files, the modified file must carry the same licence
  **or a later version of it** (or a compatible licence as the licence terms allow). Versions here:
  [2.5](https://creativecommons.org/licenses/by-sa/2.5/), [3.0](https://creativecommons.org/licenses/by-sa/3.0/).
  This applies to the score files only, not to the engine, your game, or performances of the
  public-domain compositions.
- **[CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/)** — public-domain dedication, no obligations.
- **Apache-2.0** — the bar-by-bar transcriptions made for this repository from a public-domain
  source (the four Holst engravings below); they carry the repo's licence.

The score files hold notation only, no recordings. The default `house` and opt-in `rich` sounds are
synthesised from the notation; only the opt-in `sampled` sound plays recorded samples, which are
fetched separately and never shipped here (see [SAMPLES.md](SAMPLES.md)).

## Piano / solo

| File | Work | Source | Licence | Typesetter |
|---|---|---|---|---|
| `bach-wtc1-prelude-bwv846.mid` | J. S. Bach — WTC I, Prelude No. 1 BWV 846 | [Mutopia 5](https://www.mutopiaproject.org/cgibin/piece-info.cgi?id=5) | Public Domain | Tobias Erbsland |
| `beethoven-moonlight-op27no2-mvt1.mid` … `mvt3.mid` | Beethoven — Piano Sonata No. 14 "Moonlight" Op. 27 No. 2 (all three movements) | [Mutopia 276](https://www.mutopiaproject.org/cgibin/piece-info.cgi?id=276) | CC BY-SA 2.5 | Stewart Holmes |
| `debussy-clair-de-lune.mid` | Debussy — Suite bergamasque, Clair de lune L75 | [Mutopia 1778](https://www.mutopiaproject.org/cgibin/piece-info.cgi?id=1778) | Public Domain | Keith O'Hara |
| `satie-gymnopedie-no1.mid` | Satie — Gymnopédie No. 1 | [Mutopia 37](https://www.mutopiaproject.org/cgibin/piece-info.cgi?id=37) | Public Domain | Evin Robertson |
| `joplin-the-entertainer.mid` | Joplin — The Entertainer (1902) | [Mutopia 263](https://www.mutopiaproject.org/cgibin/piece-info.cgi?id=263) | Public Domain | Chris Sawer |
| `grieg-in-the-hall-of-the-mountain-king.mid` | Grieg — Peer Gynt Suite I Op. 46 No. 4, In the Hall of the Mountain King (piano arrangement, The University Society 1918) | [Mutopia 1888](https://www.mutopiaproject.org/cgibin/piece-info.cgi?id=1888) | Public Domain | Coyau |

## Strings / orchestral

| File | Work | Source | Licence | Typesetter |
|---|---|---|---|---|
| `mozart-eine-kleine-nachtmusik-kv525-mvt1.mid` … `mvt4.mid` | Mozart — Eine kleine Nachtmusik KV 525 (all four movements, string orchestra) | [Mutopia 2230](https://www.mutopiaproject.org/cgibin/piece-info.cgi?id=2230) | Public Domain | Mike Blackstock |
| `vivaldi-spring-rv269-mvt1.mid` … `mvt3.mid` | Vivaldi — The Four Seasons, Spring RV 269 (all three movements) | [Mutopia 301](https://www.mutopiaproject.org/cgibin/piece-info.cgi?id=301) | CC BY-SA 3.0 | Anonymous (maintainer smailliw) |
| `vivaldi-winter-rv297-mvt1.mid` … `mvt3.mid` | Vivaldi — The Four Seasons, Winter RV 297 (all three movements, Performers' Facsimiles edition) | [Mutopia 351](https://www.mutopiaproject.org/cgibin/piece-info.cgi?id=351) | CC BY-SA 3.0 | Anonymous (maintainer smailliw) |
| `bach-cello-suite-no1-bwv1007-prelude.mid`, `-allemande.mid`, `-courante.mid`, `-sarabande.mid`, `-menuet-i.mid`, `-menuet-ii.mid`, `-gigue.mid` | J. S. Bach — Cello Suite No. 1 BWV 1007 (Prélude, Allemande, Courante, Sarabande, Menuet I, Menuet II, Gigue; solo cello, Schirmer 1916 edition) | [Mutopia 517](https://www.mutopiaproject.org/cgibin/piece-info.cgi?id=517) | Public Domain | Andreas Scherer |
| `grieg-aases-death-op46no2.mid` | Grieg — Peer Gynt Suite I Op. 46 No. 2, Åse's Death (strings) | [Mutopia 247](https://www.mutopiaproject.org/cgibin/piece-info.cgi?id=247) | Public Domain | Deborah Lowrey |
| `grieg-anitras-dance-op46no3.mid` | Grieg — Peer Gynt Suite I Op. 46 No. 3, Anitra's Dance (strings + triangle) | [Mutopia 281](https://www.mutopiaproject.org/cgibin/piece-info.cgi?id=281) | Public Domain | Deborah Lowrey |
| `tchaikovsky-violin-concerto-op35-mvt1.mid` … `mvt3.mid` | Tchaikovsky — Violin Concerto in D Op. 35 (all three movements, orchestra) | [Mutopia 466](https://www.mutopiaproject.org/cgibin/piece-info.cgi?id=466) | Public Domain | Will Oram |
| `tchaikovsky-napolitan-dance.mid` | Tchaikovsky — Swan Lake, Neapolitan Dance (arr. Laurence Sardain) | [Mutopia 896](https://www.mutopiaproject.org/cgibin/piece-info.cgi?id=896) | Public Domain | Laurence Sardain |
| `dvorak-symphony-no9-op95-mvt1.mid` … `mvt4.mid` | Dvořák — Symphony No. 9 "From the New World" Op. 95 (all four movements, orchestra; Simrock 1894) | [Mutopia 1793](https://www.mutopiaproject.org/cgibin/piece-info.cgi?id=1793) | CC BY-SA 3.0 | Keith O'Hara |

**Modification note:** `tchaikovsky-napolitan-dance.mid` had General MIDI program changes added
(B-flat trumpet, tambourin, piano) so the reader's GM→timbre map produces the intended colour; the
source MIDI omitted them. The trumpet staff is internally named "flute" in the source but its printed
instrument is "Trompette Si b" (B-flat trumpet), so it is given the trumpet program. Notes, tempo and
dynamics are unchanged. The file is public domain.

## Holst — The Planets

| File | Work | Source | Licence |
|---|---|---|---|
| `holst-the-planets-jupiter.mxl` | Holst — The Planets Op. 32, IV. Jupiter, the Bringer of Jollity (full orchestral score, 64 parts) | OpenScore transcription, [MuseScore 5190607](https://musescore.com/user/16916841/scores/5190607), retrieved from the [PDMX](https://github.com/pnlong/PDMX) public-domain MusicXML dataset | CC0 1.0 |
| `holst-the-planets-venus.mid` | Holst — The Planets Op. 32, II. Venus, the Bringer of Peace (full orchestral score) | OpenScore transcription, retrieved from the [PDMX](https://github.com/pnlong/PDMX) public-domain dataset (MIDI export) | CC0 1.0 |
| `holst-the-planets-mercury.mid` | Holst — The Planets Op. 32, III. Mercury, the Winged Messenger (full orchestral score) | OpenScore transcription, retrieved from the [PDMX](https://github.com/pnlong/PDMX) public-domain dataset (MIDI export) | CC0 1.0 |
| `holst-the-planets-mars.mxl` | Holst — The Planets Op. 32, I. Mars, the Bringer of War (full orchestral score, 185 bars) | Transcribed from the OpenScore CC0 engraving (PDF + Audiveris OMR pitches, verified bar-by-bar against the score); composition PD, transcription Apache-2.0 with the repo | CC0 source / Apache-2.0 transcription |
| `holst-the-planets-saturn.mxl` | Holst — The Planets Op. 32, V. Saturn, the Bringer of Old Age (full orchestral score, 155 bars) | Transcribed from the OpenScore CC0 engraving (PDF glyph layer, verified bar-by-bar against the score); composition PD, transcription Apache-2.0 with the repo | CC0 source / Apache-2.0 transcription |
| `holst-the-planets-uranus.mxl` | Holst — The Planets Op. 32, VI. Uranus, the Magician (full orchestral score, 250 bars) | Transcribed from the OpenScore CC0 engraving (PDF glyph layer, verified bar-by-bar against the score); composition PD, transcription Apache-2.0 with the repo | CC0 source / Apache-2.0 transcription |
| `holst-the-planets-neptune.mxl` | Holst — The Planets Op. 32, VII. Neptune, the Mystic (full orchestral score + wordless female choirs, 101 bars + the fading repeat written out to 109) | Transcribed from the OpenScore CC0 engraving (PDF glyph layer, verified bar-by-bar against the score); composition PD, transcription Apache-2.0 with the repo | CC0 source / Apache-2.0 transcription |

The Planets is public domain (Holst died 1934; first published 1921). The OpenScore engraving is
dedicated CC0. **All seven movements are shipped.** Jupiter is the MusicXML engraving (slurs and
dynamics intact); Venus and Mercury are the MuseScore MIDI exports of the same OpenScore orchestration
(programs, tempo and dynamics intact; MIDI carries no slurs, so phrase rubato/breath have nothing to
shape on those two). Mars (185 bars, the authentic G triplet ostinato, with the score's meter changes:
5/4 → 5/2 at bar 95 → 5/4 at 110 → 5/2 at 167 → 3/4 at 172), Saturn (155 bars, 4/4 then
3/2 at bar 105, the wandering flute-and-harp opening), Uranus (250 bars, 6/4, the G–E♭–A–B motto,
Allegro/Lento/Largo tempo words) and Neptune (101 bars of 5/4, the oscillating mystic chords and the
wordless female choirs fading to niente — the final bar's "repeat until lost in the distance" written
out to 109 measures with a diminuendo) are bar-by-bar transcriptions of the OpenScore engraving,
verified against the score; OMR/glyph rhythm errors were corrected so every bar fills its meter. The
choir parts map to Strings (GM 52). As with any score, the reader skips unpitched percussion notes (a
documented reading limit), so unpitched triangle / tambourine / cymbal / bass-drum hits are not sounded;
pitched percussion (timpani, glockenspiel, xylophone, tubular bells, celesta) plays as bell. Some
harp/celesta bars in Uranus and Neptune carry some transcription uncertainty; the openings, structure,
meter and tempo of every movement match the score.
