using System;
using System.Numerics;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Sandbox;

namespace OpenArmada.Tests;

// Where a drawn beam sits and how a missed shot is aimed, as plain vectors.
[TestClass]
public class ShotGeometryTests
{
    static void AssertSpans(Vector3 start, Vector3 end)
    {
        var pose = ShotGeometry.Beam(start, end)!.Value;
        pose.X.Length().Should().BeApproximately(Vector3.Distance(start, end), 1e-3f);
        pose.Y.Length().Should().BeApproximately(1f, 1e-5f);
        pose.Z.Length().Should().BeApproximately(1f, 1e-5f);
        Vector3.Dot(pose.X, pose.Y).Should().BeApproximately(0f, 1e-4f);
        Vector3.Dot(pose.X, pose.Z).Should().BeApproximately(0f, 1e-4f);
        Vector3.Dot(pose.Y, pose.Z).Should().BeApproximately(0f, 1e-5f);
        pose.Center.Should().Be((start + end) / 2);
    }

    [TestMethod]
    public void BeamAlongZIsAsLongAsItsDistance() => AssertSpans(new(0, 0, 0), new(0, 0, 50));

    [TestMethod]
    public void BeamAlongYIsAsLongAsItsDistance() => AssertSpans(new(0, 0, 0), new(0, -30, 0));

    [TestMethod]
    public void DiagonalBeamIsAsLongAsItsDistanceAndNotSheared() => AssertSpans(new(1, 2, 3), new(41, -18, 33));

    [TestMethod]
    public void BeamBetweenOnePointHasNoPose() => ShotGeometry.Beam(new(1, 1, 1), new(1, 1, 1)).Should().BeNull();

    [TestMethod]
    public void ASpecialBeamModelIsScaledByItsRadiusAcrossAndItsDistanceOverItsLengthScaleAlong() =>
        ShotGeometry.BeamModelScale(100, 2.5f, 5).Should().Be(new Vector3(2.5f, 2.5f, 20f));

    [TestMethod]
    public void ABeamModelWithNoLengthScaleKeepsItsDistanceAsItsLength() =>
        ShotGeometry.BeamModelScale(100, 1, 0).Should().Be(new Vector3(1, 1, 100));

    [TestMethod]
    public void MissAimLiesBesideTheTargetByItsRadii()
    {
        var from = new Vector3(0, 0, 0);
        var center = new Vector3(0, 0, 100);
        var aim = ShotGeometry.MissAim(from, center, 5);
        Vector3.Distance(aim, center).Should().BeApproximately(10f, 1e-3f);
        Vector3.Dot(aim - center, center - from).Should().BeApproximately(0f, 1e-3f);
    }

    [TestMethod]
    public void MissAimAtAPointBesideAVerticalLineStillMoves()
    {
        var aim = ShotGeometry.MissAim(new(0, 0, 0), new(0, 100, 0), 5);
        Vector3.Distance(aim, new(0, 100, 0)).Should().BeApproximately(10f, 1e-3f);
    }
}
