// Copyright 2026 🪿 MAXIMUM GOOSE LABORATORY
// SPDX-License-Identifier: Apache-2.0

using Mondocanto;

namespace Mondocanto.Tests;

/// <summary>
/// The shipped public-domain repertoire fixtures in listening/. Each is a real score file read
/// through the same seam as any external score; these tests pin that every fixture loads, plays,
/// and maps onto the intended house timbres. Sources and licences: listening/REPERTOIRE.md.
/// </summary>
[TestFixture]
public class RepertoireTests
{
    private static string ListeningDir()
    {
        // Walk up from the assembly location, then from the working directory, so the fixtures
        // are found whether the test output sits inside the checkout or in an external artifacts dir.
        foreach (string start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
        {
            string? dir = start;
            while (dir != null && !File.Exists(Path.Combine(dir, "Mondocanto.sln")))
                dir = Path.GetDirectoryName(dir);
            if (dir != null)
            {
                string listening = Path.Combine(dir, "listening");
                if (Directory.Exists(listening)) return listening;
            }
        }
        Assert.Fail("could not locate listening/ from the test assembly or the working directory");
        return "";
    }

    private static Score Load(string name)
    {
        var issues = new List<string>();
        Score score = ScoreReader.Read(Path.Combine(ListeningDir(), name), issues);
        Assert.That(score.Notes.Length, Is.GreaterThan(0), name + " loaded no notes");
        // The reader can return notes for a page the performer refuses (e.g. zero divisions);
        // pin that the fixture actually plays, as the CLI requires.
        var realizeIssues = new List<string>();
        Realization played = Performer.Realize(score, new PerformancePlan(1, 3, 0, HouseStyle.DefaultSampleRate), realizeIssues);
        Assert.That(realizeIssues, Is.Empty, name + " is refused by the performer: " + string.Join("; ", realizeIssues));
        Assert.That(played.Notes.Length, Is.GreaterThan(0), name + " realizes no notes");
        return score;
    }

    private static Timbre[] Timbres(Score score) =>
        score.Voices.Select(v => v.Timbre).Distinct().OrderBy(t => t).ToArray();

    public static IEnumerable<string> AllFixtures()
    {
        foreach (string ext in new[] { "*.mid", "*.musicxml", "*.mxl" })
            foreach (string path in Directory.GetFiles(ListeningDir(), ext).OrderBy(p => p))
                yield return Path.GetFileName(path);
    }

    [Test]
    public void EveryFixture_LoadsAndPlays([ValueSource(nameof(AllFixtures))] string name)
    {
        Score score = Load(name);
        Assert.That(score.Voices.Length, Is.GreaterThan(0), name + " has no voices");
    }

    [Test]
    public void PianoSolos_ArePiano()
    {
        foreach (string name in new[]
        {
            "bach-wtc1-prelude-bwv846.mid",
            "beethoven-moonlight-op27no2-mvt1.mid",
            "beethoven-moonlight-op27no2-mvt2.mid",
            "beethoven-moonlight-op27no2-mvt3.mid",
            "debussy-clair-de-lune.mid",
            "satie-gymnopedie-no1.mid",
            "joplin-the-entertainer.mid",
            "grieg-in-the-hall-of-the-mountain-king.mid",
        })
            Assert.That(Timbres(Load(name)), Is.EqualTo(new[] { Timbre.Piano }), name);
    }

    [Test]
    public void StringPieces_AreStrings()
    {
        foreach (string name in new[]
        {
            "mozart-eine-kleine-nachtmusik-kv525-mvt1.mid",
            "mozart-eine-kleine-nachtmusik-kv525-mvt2.mid",
            "mozart-eine-kleine-nachtmusik-kv525-mvt3.mid",
            "mozart-eine-kleine-nachtmusik-kv525-mvt4.mid",
            "bach-air-bwv1068.mid",
            "vivaldi-spring-rv269-mvt1.mid",
            "vivaldi-spring-rv269-mvt2.mid",
            "vivaldi-spring-rv269-mvt3.mid",
            "pachelbel-canon-in-d.mid",
            "grieg-aases-death-op46no2.mid",
        })
            Assert.That(Timbres(Load(name)), Is.EqualTo(new[] { Timbre.Strings }), name);
    }

    [Test]
    public void AnitrasDance_HasStringsPizzicatoAndTriangle()
    {
        Assert.That(Timbres(Load("grieg-anitras-dance-op46no3.mid")),
            Is.EqualTo(new[] { Timbre.Piano, Timbre.Strings, Timbre.Bell }));
    }

    [Test]
    public void NapolitanDance_HasFluteTambourinPiano()
    {
        Assert.That(Timbres(Load("tchaikovsky-napolitan-dance.mid")),
            Is.EqualTo(new[] { Timbre.Piano, Timbre.Horn, Timbre.Bell }));
    }

    [Test]
    public void HolstPlanets_AreFullOrchestrations()
    {
        foreach (string name in new[]
        {
            "holst-the-planets-jupiter.mxl",
            "holst-the-planets-venus.mid",
            "holst-the-planets-mercury.mid",
            "holst-the-planets-mars.mxl",
            "holst-the-planets-saturn.mxl",
            "holst-the-planets-uranus.mxl",
            "holst-the-planets-neptune.mxl",
        })
        {
            Score score = Load(name);
            Assert.That(score.Voices.Length, Is.GreaterThanOrEqualTo(30), name + " is a full orchestral score");
            Timbre[] t = Timbres(score);
            Assert.That(t, Does.Contain(Timbre.Strings), name);
            Assert.That(t, Does.Contain(Timbre.Horn), name);
            Assert.That(t, Does.Contain(Timbre.Bell), name);
        }
    }

    [Test]
    public void Neptune_KeepsItsChoirsAndWrittenOutFade()
    {
        Score score = Load("holst-the-planets-neptune.mxl");
        Assert.That(score.Voices.Length, Is.GreaterThanOrEqualTo(45),
            "Neptune keeps the full orchestration including the six wordless choir parts");
        Assert.That(score.Notes.Any(n => n.Start >= 100L * 5 * 48), Is.True,
            "Neptune writes out the fading repeat past bar 101");
    }

    [Test]
    public void OrchestralSymphonies_HaveStringsWindsAndPercussion()
    {
        foreach (string name in new[]
        {
            "dvorak-symphony-no9-op95-mvt1.mid",
            "dvorak-symphony-no9-op95-mvt2.mid",
            "dvorak-symphony-no9-op95-mvt3.mid",
            "dvorak-symphony-no9-op95-mvt4.mid",
            "tchaikovsky-violin-concerto-op35-mvt1.mid",
            "tchaikovsky-violin-concerto-op35-mvt2.mid",
            "tchaikovsky-violin-concerto-op35-mvt3.mid",
        })
        {
            Timbre[] t = Timbres(Load(name));
            Assert.That(t, Does.Contain(Timbre.Strings), name);
            Assert.That(t, Does.Contain(Timbre.Horn), name);
        }
    }
}
