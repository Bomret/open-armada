using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Assets;
using OpenArmada.Sandbox;

namespace OpenArmada.Tests;

// The game's fade of fire and explosion sounds by their distance from the camera, and its reading from an audio.odf
// built in code (INV-0001).
[TestClass]
public class SoundFadeTests
{
    readonly TempInstall temp = new();

    [TestCleanup]
    public void CleanUp() => temp.CleanUp();

    static readonly SoundFade Stock = new()
    {
        Rolloff = 0.15,
        MinimumDistance = 50,
        MaximumDistance = 2000,
    };

    [TestMethod]
    public void AtTheCamerasOpeningDistanceAFireSoundPlaysAtAboutMinus7Point6DbAndAnExplosionAtAboutMinus4Point2Db()
    {
        Stock.DbAt(509, SoundFade.FireMinimumScale)!.Value.Should().BeApproximately(-7.6, 0.1);
        Stock.DbAt(509, SoundFade.ExplosionMinimumScale)!.Value.Should().BeApproximately(-4.2, 0.1);
    }

    [TestMethod]
    public void ASoundWithinItsMinimumDistancePlaysAtFullLevel()
    {
        Stock.DbAt(0, SoundFade.FireMinimumScale).Should().Be(0);
        Stock.DbAt(50, SoundFade.FireMinimumScale).Should().Be(0);
    }

    [TestMethod]
    public void ASoundBeyondItsMaximumDistanceIsSilent()
    {
        Stock.DbAt(2000, SoundFade.FireMinimumScale).Should().NotBeNull();
        Stock.DbAt(2001, SoundFade.FireMinimumScale).Should().BeNull();
    }

    [TestMethod]
    public void AnExplosionUsesTwiceTheMinimumDistanceAndTheSameMaximum()
    {
        Stock.DbAt(100, SoundFade.ExplosionMinimumScale).Should().Be(0);
        (Stock.DbAt(100, SoundFade.FireMinimumScale) < 0).Should().BeTrue();
        Stock.DbAt(2000, SoundFade.ExplosionMinimumScale).Should().NotBeNull();
        Stock.DbAt(2001, SoundFade.ExplosionMinimumScale).Should().BeNull();
    }

    [TestMethod]
    public void AnExplosionBeyondTheMaximumIsSilentEvenWithinTwiceTheMinimum()
    {
        var fade = Stock with { MinimumDistance = 1500 };

        fade.DbAt(2500, SoundFade.ExplosionMinimumScale).Should().BeNull();
    }

    [TestMethod]
    public void ARolloffOf0GivesNoFade()
    {
        (Stock with { Rolloff = 0 }).DbAt(1999, SoundFade.FireMinimumScale).Should().Be(0);
    }

    static readonly Vector3 Sound = new(0, 0, 0);

    [TestMethod]
    public void ZoomingOrPanningTheCameraChangesAPlayingSoundsLevelByTheFade()
    {
        var near = Stock.VolumeDbAt(Sound, new Vector3(0, 0, 509), SoundFade.FireMinimumScale);
        var far = Stock.VolumeDbAt(Sound, new Vector3(600, 800, 0), SoundFade.FireMinimumScale);
        near.Should().BeApproximately(Stock.DbAt(509, SoundFade.FireMinimumScale)!.Value, 1e-9);
        far.Should().BeApproximately(Stock.DbAt(1000, SoundFade.FireMinimumScale)!.Value, 1e-9);
        Stock.VolumeDbAt(Sound, new Vector3(30, 0, 0), SoundFade.FireMinimumScale).Should().Be(0);
    }

    [TestMethod]
    public void ASoundStartsOnlyWithinItsMaximumDistance()
    {
        Stock.StartsAt(2000).Should().BeTrue();
        Stock.StartsAt(2001).Should().BeFalse();
    }

    [TestMethod]
    public void APlayingSoundBeyondItsMaximumIsSilentAndIsHeardAgainWithinIt()
    {
        Stock.VolumeDbAt(Sound, new Vector3(2500, 0, 0), SoundFade.FireMinimumScale).Should().Be(SoundFade.SilentDb);
        (Stock.VolumeDbAt(Sound, new Vector3(1500, 0, 0), SoundFade.FireMinimumScale) > SoundFade.SilentDb)
            .Should()
            .BeTrue();
    }

    [TestMethod]
    public void ASilentSoundNeverHasANaNOrInfiniteVolume()
    {
        foreach (var eye in new[] { new Vector3(float.NaN, 0, 0), new Vector3(float.PositiveInfinity, 0, 0) })
        {
            Stock.VolumeDbAt(Sound, eye, SoundFade.FireMinimumScale).Should().Be(SoundFade.SilentDb);
        }
    }

    // The fade read from an install that holds `audio` as audio.odf (null: none).
    (SoundFade Fade, IReadOnlyList<ReportEntry> Reports) Read(string? audio)
    {
        var files = audio == null ? Array.Empty<(string, string)>() : [("addon/audio.odf", audio)];

        return SoundFade.Read(new GameFileSystem(temp.MakeInstall(files)));
    }

    const string StockOdf = "rolloffFactor = 0.15\r\nminimumDistance3D = 50\r\nmaximumDistance3D = 2000\r\n";

    [TestMethod]
    public void TheFadeComesFromTheInstallsAudioOdf()
    {
        var (fade, reports) = Read(StockOdf);
        fade.Rolloff.Should().BeApproximately(Stock.Rolloff, 1e-6); // the game reads the keys as floats
        fade.MinimumDistance.Should().Be(Stock.MinimumDistance);
        fade.MaximumDistance.Should().Be(Stock.MaximumDistance);
        reports.Count.Should().Be(0);
    }

    [TestMethod]
    public void AMissingAudioOdfTakesTheGamesDefaultsAndIsReportedOnce()
    {
        var (fade, reports) = Read(null);
        fade.Should().Be(SoundFade.Game);
        reports.Single().Text.Should().Contain("audio.odf missing");
    }

    [TestMethod]
    public void AnAudioOdfThatCannotBeReadTakesTheGamesDefaultsAndIsReportedOnce()
    {
        // a compressed archive entry: the install lists audio.odf, but reading it throws UnsupportedFormatException
        var archive = System.Text.Encoding.Latin1.GetString(
            ZfsBuilder.Build(0, ZfsBuilder.M("audio.odf", "rolloffFactor = 0.15", 2))
        );
        using var log = new CapturedLog();
        var (fade, reports) = SoundFade.Read(new GameFileSystem(temp.MakeInstall(("addon/x.zfs", archive))));
        fade.Should().Be(SoundFade.Game);
        reports.Single().Text.Should().Contain("audio.odf cannot be read");
    }

    [TestMethod]
    [DataRow("rolloffFactor", "1")]
    [DataRow("minimumDistance3D", "1")]
    [DataRow("maximumDistance3D", "1000000000")]
    public void AMissingKeyTakesTheGamesDefaultAndIsReportedOnce(string key, string fallback)
    {
        var odf = string.Join("\r\n", StockOdf.Split("\r\n").Where(l => !l.StartsWith(key)));
        var (fade, reports) = Read(odf);
        Value(fade, key).Should().Be(double.Parse(fallback));
        reports.Single().Text.Should().Contain($"audio.odf lacks {key}");
    }

    [TestMethod]
    [DataRow("rolloffFactor", "loud", "1")]
    [DataRow("rolloffFactor", "-0.5", "1")]
    [DataRow("minimumDistance3D", "near", "1")]
    [DataRow("minimumDistance3D", "0", "1")]
    [DataRow("maximumDistance3D", "far", "1000000000")]
    [DataRow("maximumDistance3D", "50", "1000000000")]
    public void AValueThatIsNoNumberOrUnusableTakesTheGamesDefaultAndIsReportedOnce(
        string key,
        string value,
        string fallback
    )
    {
        var odf = string.Join("\r\n", StockOdf.Split("\r\n").Select(l => l.StartsWith(key) ? $"{key} = {value}" : l));
        var (fade, reports) = Read(odf);
        Value(fade, key).Should().Be(double.Parse(fallback));
        reports.Single().Text.Should().Contain($"audio.odf's {key}");
    }

    [TestMethod]
    public void ARolloffOf0IsUsable()
    {
        var (fade, reports) = Read(StockOdf.Replace("0.15", "0"));
        fade.Rolloff.Should().Be(0);
        reports.Count.Should().Be(0);
    }

    static double Value(SoundFade fade, string key) =>
        key switch
        {
            "rolloffFactor" => fade.Rolloff,
            "minimumDistance3D" => fade.MinimumDistance,
            _ => fade.MaximumDistance,
        };
}
