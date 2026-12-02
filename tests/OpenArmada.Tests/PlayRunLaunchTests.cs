using System;
using System.IO;
using System.Linq;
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
    public void ALaunchWithEverythingNeededHasNoProblem() =>
        Assert.IsNull(PlayRun.LaunchProblem(true, true, false, false));

    [TestMethod]
    public void AMissingMovieMakerIsTheProblem() =>
        Assert.AreEqual(NoMovieMaker, PlayRun.LaunchProblem(false, true, false, false));

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    public void AMissingMapAndLayoutIsTheProblemWhereAMapOrALayoutIsMissing(bool hasMap, bool hasLayout)
    {
        var problem = PlayRun.LaunchProblem(true, hasMap, hasLayout, false);

        Assert.AreEqual(hasMap || hasLayout ? null : NoMapOrLayout, problem);
    }

    [TestMethod]
    public void AScreenshotIsTheProblem() =>
        Assert.AreEqual(WithScreenshot, PlayRun.LaunchProblem(true, true, false, true));

    [TestMethod]
    public void WithoutMovieMakerTheMovieMakerCauseWinsOverTheOtherTwo() =>
        Assert.AreEqual(NoMovieMaker, PlayRun.LaunchProblem(false, false, false, true));

    [TestMethod]
    public void WithoutAMapOrLayoutThatCauseWinsOverTheScreenshot() =>
        Assert.AreEqual(NoMapOrLayout, PlayRun.LaunchProblem(true, false, false, true));

    [TestMethod]
    public void ArgumentProblemsReplaceTheLaunchProblemAndEachCarriesThePrefix()
    {
        var errors = PlayRun.LaunchErrors(NoMovieMaker, ["--game needs a value", "--map and --layout together"]);

        CollectionAssert.AreEqual(
            new[]
            {
                "play run cannot start: --game needs a value",
                "play run cannot start: --map and --layout together",
            },
            errors.ToArray()
        );
    }

    [TestMethod]
    public void TheLaunchProblemAloneCarriesThePrefix() =>
        CollectionAssert.AreEqual(
            new[] { $"play run cannot start: {NoMapOrLayout}" },
            PlayRun.LaunchErrors(NoMapOrLayout, []).ToArray()
        );

    [TestMethod]
    public void NoProblemGivesAnEmptyList() => Assert.AreEqual(0, PlayRun.LaunchErrors(null, []).Count);

    [TestMethod]
    public void ABareFileNameIsNoMovieProblem() => Assert.IsNull(PlayRun.MovieProblem("out.avi"));

    [TestMethod]
    public void AFileInAnExistingFolderIsNoMovieProblem()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            Assert.IsNull(PlayRun.MovieProblem(Path.Combine(folder.FullName, "out.avi")));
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

        StringAssert.Contains(problem, $"movie output folder '{folder}' does not exist");
    }

    [TestMethod]
    public void TheClosedExitCodeIsNeitherSuccessNorProblem()
    {
        Assert.AreNotEqual(0, PlayRun.ClosedExitCode);
        Assert.AreNotEqual(1, PlayRun.ClosedExitCode);
    }
}
