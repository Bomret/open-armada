using System;
using System.IO;
using System.Linq;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Sandbox;

namespace OpenArmada.Tests;

[TestClass]
public class PlayRunLaunchTests
{
    const string NoMovieMaker = "--play needs Movie Maker: start with --write-movie and --fixed-fps";
    const string NoMapOrLayout = "--play needs --map or --layout";
    const string WithScreenshot = "--play cannot be combined with --screenshot";

    [TestMethod]
    public void AMissingMovieMakerIsTheProblem() =>
        PlayRun.LaunchProblem(false, true, false, false).Should().Be(NoMovieMaker);

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    public void AMissingMapAndLayoutIsTheProblemWhereAMapOrALayoutIsMissing(bool hasMap, bool hasLayout)
    {
        var problem = PlayRun.LaunchProblem(true, hasMap, hasLayout, false);

        problem.Should().Be(hasMap || hasLayout ? null : NoMapOrLayout);
    }

    [TestMethod]
    public void AScreenshotIsTheProblem() => PlayRun.LaunchProblem(true, true, false, true).Should().Be(WithScreenshot);

    [TestMethod]
    public void WithoutMovieMakerTheMovieMakerCauseWinsOverTheOtherTwo() =>
        PlayRun.LaunchProblem(false, false, false, true).Should().Be(NoMovieMaker);

    [TestMethod]
    public void WithoutAMapOrLayoutThatCauseWinsOverTheScreenshot() =>
        PlayRun.LaunchProblem(true, false, false, true).Should().Be(NoMapOrLayout);

    [TestMethod]
    public void ArgumentProblemsReplaceTheLaunchProblemAndEachCarriesThePrefix()
    {
        var errors = PlayRun.LaunchErrors(NoMovieMaker, ["--game needs a value", "--map and --layout together"]);

        errors
            .ToArray()
            .Should()
            .Equal(
                new[]
                {
                    "play run cannot start: --game needs a value",
                    "play run cannot start: --map and --layout together",
                }
            );
    }

    [TestMethod]
    public void TheLaunchProblemAloneCarriesThePrefix() =>
        PlayRun
            .LaunchErrors(NoMapOrLayout, [])
            .ToArray()
            .Should()
            .Equal(new[] { $"play run cannot start: {NoMapOrLayout}" });

    [TestMethod]
    public void NoProblemGivesAnEmptyList() => PlayRun.LaunchErrors(null, []).Count.Should().Be(0);

    [TestMethod]
    public void ABareFileNameIsNoMovieProblem() => PlayRun.MovieProblem("out.avi").Should().BeNull();

    [TestMethod]
    public void AFileInAnExistingFolderIsNoMovieProblem()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            PlayRun.MovieProblem(Path.Combine(folder.FullName, "out.avi")).Should().BeNull();
        }
        finally
        {
            folder.Delete();
        }
    }

    [TestMethod]
    public void AMissingMovieFolderIsNamed()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}");

        var problem = PlayRun.MovieProblem(Path.Combine(folder, "out.avi"));

        problem.Should().Contain($"movie output folder '{folder}' does not exist");
    }

    [TestMethod]
    public void TheOutputFolderIsTheMovieFilesFolder()
    {
        var folder = Path.Combine(Path.GetTempPath(), "x");

        PlayRun.OutputFolder(Path.Combine(folder, "frame.png")).Should().Be(folder);
    }

    [TestMethod]
    public void ARelativeMoviePathsFolderIsUnderTheWorkingDirectory() =>
        PlayRun
            .OutputFolder(Path.Combine("play-out", "duel", "frame.png"))
            .Should()
            .Be(Path.Combine(Environment.CurrentDirectory, "play-out", "duel"));

    [TestMethod]
    public void ABareMovieFileNamesFolderIsTheWorkingDirectory() =>
        PlayRun.OutputFolder("frame.png").Should().Be(Environment.CurrentDirectory);

    [TestMethod]
    public void TheClosedExitCodeIsNeitherSuccessNorProblem()
    {
        var code = PlayRun.ClosedExitCode;

        new[] { 0, 1 }.Should().NotContain(code);
    }
}
