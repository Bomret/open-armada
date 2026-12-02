using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Formats;

namespace OpenArmada.Tests;

[TestClass]
public class BznTests
{
    static BznBuilder Sample()
    {
        var b = new BznBuilder();
        b.Objects.Add(
            new()
            {
                Class = "fbattle",
                Team = 2,
                Position = new Vector3(100, 38.5f, 200),
                Label = "ship1",
                Pointer = 5,
            }
        );

        return b;
    }

    [TestMethod]
    public void ReadsHeaderBoundsAndEnvironment()
    {
        var map = Bzn.Read(Sample().Build());
        ((map.Version, map.Description, map.TechTree, map.Race, map.BackgroundArt))
            .Should()
            .Be((2051, "Test Map", "tech1.tt", "federation", "mbgstars.sod"));
        map.Bounds.Should()
            .Be(
                new MapBounds
                {
                    MinX = 0,
                    MaxX = 6400,
                    MinY = -28.5f,
                    MaxY = 105.5f,
                    MinZ = 0,
                    MaxZ = 6400,
                }
            );
    }

    [TestMethod]
    public void ReadsObjectWithClassPositionOrientationAndTeam()
    {
        var b = Sample();
        b.Objects[0] = b.Objects[0] with { Yaw = 0.5f };
        var o = Bzn.Read(b.Build()).Objects.Single();
        ((o.Class, o.Team, o.Label, o.Position)).Should().Be(("fbattle", 2, "ship1", new Vector3(100, 38.5f, 200)));
        o.Right.X.Should().BeApproximately(MathF.Cos(0.5f), 1e-6f);
        o.Front.X.Should().BeApproximately(MathF.Sin(0.5f), 1e-6f);
    }

    [TestMethod]
    public void ObjectWithClassPrefixKeepsPrefixTokensRaw()
    {
        var b = Sample();
        b.Objects[0] = b.Objects[0] with { Prefix = new[] { BznBuilder.Ptr(9), BznBuilder.Bool(false) } };
        var o = Bzn.Read(b.Build()).Objects.Single();
        o.Prefix.Select(t => t.Type).ToArray().Should().Equal(new byte[] { 8, 1 });
        o.Tail.Count.Should().Be(20);
        ((o.DisplayName, o.Race)).Should().Be(("Display fbattle", "federation"));
    }

    [TestMethod]
    public void ReadsTeamsMissionAndPaths()
    {
        var b = Sample();
        b.Paths.Add(("Camera_1", new[] { new Vector3(1, 38.5f, 2), new Vector3(3, 38.5f, 4) }));
        var map = Bzn.Read(b.Build());
        ((map.Teams.Count, map.Teams[8].Color, map.Teams[8].Unknown2)).Should().Be((9, 8, 3500f));
        map.MissionClass.Should().Be("EmptyMission");
        ((map.Paths[0].Name, map.Paths[0].Points.Count)).Should().Be(("Camera_1", 2));
        map.Paths[0].Points[1].Should().Be(new Vector3(3, 38.5f, 4));
    }

    [TestMethod]
    public void ReadsAPathsTypeFromItsFieldToken()
    {
        var b = Sample();
        b.Paths.Add(("belt", new[] { new Vector3(1, 38.5f, 2) }));
        b.Paths.Add(("plain", new[] { new Vector3(3, 38.5f, 4) }));
        b.PathTypes["belt"] = 3;
        var map = Bzn.Read(b.Build());
        map.Paths[0].Type.Should().Be(3);
        map.Paths[1].Type.Should().Be(0);
    }

    [TestMethod]
    public void TeamOutsideTheGameRangeFails()
    {
        var b = Sample();
        b.Objects[0] = b.Objects[0] with { Team = 9 };
        var e = FluentActions.Invoking(() => Bzn.Read(b.Build())).Should().ThrowExactly<InvalidDataException>().Which;
        e.Message.Should().Contain("team 9");
    }

    [TestMethod]
    public void NonFinitePositionFails()
    {
        var b = Sample();
        b.Objects[0] = b.Objects[0] with { Position = new Vector3(float.NaN, 0, 0) };
        var e = FluentActions.Invoking(() => Bzn.Read(b.Build())).Should().ThrowExactly<InvalidDataException>().Which;
        e.Message.Should().Contain("ship1");
    }

    [TestMethod]
    public void UnrecognizedTokenTypeIsReportedWithItsOffset()
    {
        var b = Sample();
        var good = b.Build();
        b.Extra = new() { BznBuilder.Token(99, new byte[4]) };
        var e = FluentActions.Invoking(() => Bzn.Read(b.Build())).Should().ThrowExactly<InvalidDataException>().Which;
        e.Message.Should().Contain($"type 99 at offset {good.Length}");
    }

    [TestMethod]
    public void TokensAfterTheLastSectionAreReportedWithTheirOffset()
    {
        var b = Sample();
        var good = b.Build();
        b.Extra = new() { BznBuilder.Int(1) };
        var e = FluentActions.Invoking(() => Bzn.Read(b.Build())).Should().ThrowExactly<InvalidDataException>().Which;
        e.Message.Should().Contain($"offset {good.Length}");
    }

    [TestMethod]
    public void TruncatedMapFailsWithTheOffsetItEndsAt()
    {
        var bytes = Sample().Build();
        foreach (var cut in new[] { bytes.Length - 3, bytes.Length - 200, 20, 400 })
        {
            var e = FluentActions
                .Invoking(() => Bzn.Read(bytes[..cut]))
                .Should()
                .ThrowExactly<InvalidDataException>($"cut at {cut}")
                .Which;
            var m = Regex.Match(e.Message, @"offset (\d+)");
            m.Success.Should().BeTrue($"cut at {cut}: {e.Message}");
            var offset = int.Parse(m.Groups[1].Value);
            (offset <= cut && offset >= cut - 140).Should().BeTrue($"cut at {cut} reported offset {offset}"); // 140: the largest token is 136 bytes
        }
    }

    static int ObjectOffset(byte[] map, string cls) => map.AsSpan().IndexOf(BznBuilder.Name8(cls));

    [TestMethod]
    public void ObjectWithoutATailWithinThePrefixLimitIsReportedAtItsOffset()
    {
        var b = Sample();
        b.Objects[0] = b.Objects[0] with
        {
            Prefix = Enumerable.Repeat(BznBuilder.Bool(false), 70).ToArray(),
            NoTail = true,
        };
        var bytes = b.Build();
        var e = FluentActions.Invoking(() => Bzn.Read(bytes)).Should().ThrowExactly<InvalidDataException>().Which;
        e.Message.Should().Contain($"at offset {ObjectOffset(bytes, "fbattle")}");
        e.Message.Should().Contain("unrecognized class record");
    }

    [TestMethod]
    public void ObjectWithAPrefixPastTheLimitAndAValidTailIsReportedAtItsOffset()
    {
        var b = Sample();
        b.Objects[0] = b.Objects[0] with { Prefix = Enumerable.Repeat(BznBuilder.Bool(false), 70).ToArray() };
        var bytes = b.Build();
        var e = FluentActions.Invoking(() => Bzn.Read(bytes)).Should().ThrowExactly<InvalidDataException>().Which;
        e.Message.Should().Contain($"at offset {ObjectOffset(bytes, "fbattle")}");
        e.Message.Should().Contain("unrecognized class record");
    }

    [TestMethod]
    public void ObjectWithoutATailDoesNotSwallowTheNextObjectsHeader()
    {
        var b = Sample();
        b.Objects[0] = b.Objects[0] with { NoTail = true };
        b.Objects.Add(
            new()
            {
                Class = "fcruiser",
                Team = 3,
                Position = new Vector3(5, 38.5f, 6),
                Label = "ship2",
            }
        );
        var bytes = b.Build();
        var e = FluentActions.Invoking(() => Bzn.Read(bytes)).Should().ThrowExactly<InvalidDataException>().Which;
        e.Message.Should().Contain($"at offset {ObjectOffset(bytes, "fbattle")}");
        e.Message.Should().Contain("unrecognized class record");
    }

    [TestMethod]
    public void BoundsRemapIsUnsupported()
    {
        var b = Sample();
        b.Rescale = true;
        FluentActions.Invoking(() => Bzn.Read(b.Build())).Should().ThrowExactly<UnsupportedFormatException>();
    }

    [TestMethod]
    public void SaveGameIsUnsupported()
    {
        var b = Sample();
        b.MissionSave = false;
        FluentActions.Invoking(() => Bzn.Read(b.Build())).Should().ThrowExactly<UnsupportedFormatException>();
    }

    [TestMethod]
    public void ObjectCountLargerThanTheFileFailsWithoutAllocating()
    {
        var b = Sample();
        b.CountOverride = int.MaxValue;
        FluentActions.Invoking(() => Bzn.Read(b.Build())).Should().ThrowExactly<InvalidDataException>();
    }

    [TestMethod]
    public void VersionsOutsideTheReadRangeAreUnsupported()
    {
        var b = Sample();
        b.Version = 2040;
        FluentActions.Invoking(() => Bzn.Read(b.Build())).Should().ThrowExactly<UnsupportedFormatException>();
    }

    [TestMethod]
    public void NonFinitePathPointFailsNamingThePath()
    {
        foreach (var bad in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
        {
            var b = Sample();
            b.Paths.Add(("belt", new[] { new Vector3(1, 2, 3), new Vector3(4, bad, 6) }));
            var e = FluentActions
                .Invoking(() => Bzn.Read(b.Build()))
                .Should()
                .ThrowExactly<InvalidDataException>($"{bad}")
                .Which;
            e.Message.Should().Contain("belt");
            e.Message.Should().Contain("offset");
        }
    }

    static InvalidDataException Malformed(BznBuilder b) =>
        FluentActions.Invoking(() => Bzn.Read(b.Build())).Should().ThrowExactly<InvalidDataException>().Which;

    [TestMethod]
    public void SaveGameDescThatIsNotHexFails()
    {
        var b = Sample();
        b.Preamble = t => Regex.Replace(t, "saveGameDesc = [0-9a-f]+", "saveGameDesc = xyz");
        Malformed(b).Message.Should().Contain("saveGameDesc");
    }

    [TestMethod]
    public void MissingPreambleLinesFail()
    {
        var b = Sample();
        b.Preamble = t => t.Replace("saveGameDesc", "saveDesc");
        Malformed(b).Message.Should().Contain("saveGameDesc");
        b.Preamble = t => t.Replace("binarySave [1] =", "binary [1] =");
        Malformed(b).Message.Should().Contain("binarySave");
        b.Preamble = t => t.Replace("version [1] =", "ver [1] =");
        Malformed(b).Message.Should().Contain("version");
    }

    [TestMethod]
    public void NonIntegerVersionFails()
    {
        var b = Sample();
        b.Preamble = t => t.Replace("2051", "20x1");
        Malformed(b).Message.Should().Contain("version");
    }

    [TestMethod]
    public void VersionsJustOutsideTheRangeAreUnsupported()
    {
        foreach (var v in new[] { 2049, 2053 })
        {
            var b = Sample();
            b.Version = v;
            var e = FluentActions
                .Invoking(() => Bzn.Read(b.Build()))
                .Should()
                .ThrowExactly<UnsupportedFormatException>()
                .Which;
            e.Message.Should().Contain(v.ToString());
        }
    }

    [TestMethod]
    public void VersionsAtEitherEndOfTheRangeRead()
    {
        foreach (var v in new[] { 2050, 2052 })
        {
            var b = Sample();
            b.Version = v;
            Bzn.Read(b.Build()).Version.Should().Be(v);
        }
    }

    [TestMethod]
    public void TextFormMapIsUnsupported()
    {
        var b = Sample();
        b.Preamble = t => t.Replace("true", "false");
        var e = FluentActions
            .Invoking(() => Bzn.Read(b.Build()))
            .Should()
            .ThrowExactly<UnsupportedFormatException>()
            .Which;
        e.Message.Should().Contain("binarySave false");
    }

    [TestMethod]
    public void UnusableBoundsFail()
    {
        var cases = new[]
        {
            new[] { float.NaN, 6400, -28.5f, 105.5f, 0, 6400 },
            new[] { 0, float.PositiveInfinity, -28.5f, 105.5f, 0, 6400 },
            new[] { 0, 0, -28.5f, 105.5f, 0, 6400 },
            new[] { 0, 6400, -28.5f, 105.5f, 5, 5 },
            new[] { 0, -10, -28.5f, 105.5f, 0, 6400 },
            new[] { 0, 6400, -28.5f, 105.5f, 0, -10 },
        };
        foreach (var bounds in cases)
        {
            var b = Sample();
            b.Bounds = bounds;
            Malformed(b).Message.Should().Contain("map bounds", string.Join(",", bounds));
        }
    }

    [TestMethod]
    public void NegativeOrOversizedPathNameLengthFails()
    {
        foreach (var len in new[] { -1, int.MaxValue })
        {
            var b = Sample();
            b.Paths.Add(("belt", new[] { new Vector3(1, 2, 3) }));
            b.PathNameLengths["belt"] = len;
            var e = Malformed(b);
            e.Message.Should().Contain("path 0 name length");
            e.Message.Should().Contain("offset");
        }
    }

    [TestMethod]
    public void NegativeOrOversizedPathPointCountFails()
    {
        foreach (var n in new[] { -1, int.MaxValue })
        {
            var b = Sample();
            b.Paths.Add(("belt", new[] { new Vector3(1, 2, 3) }));
            b.PathPointCounts["belt"] = n;
            var e = Malformed(b);
            e.Message.Should().Contain("path 'belt' point count");
            e.Message.Should().Contain("offset");
        }
    }

    [TestMethod]
    public void NegativePathCountFails()
    {
        var b = Sample();
        b.PathCountOverride = -1;
        Malformed(b).Message.Should().Contain("path count -1");
    }

    [TestMethod]
    public void NegativeObjectCountFails()
    {
        var b = Sample();
        b.CountOverride = -1;
        Malformed(b).Message.Should().Contain("object count -1");
    }

    [TestMethod]
    public void NonFiniteOrientationAxisFails()
    {
        var b = Sample();
        b.Objects[0] = b.Objects[0] with { Axes = new[] { 1, 0, 0, float.NaN, 1, 0, 0, 0, 1 } };
        var e = Malformed(b);
        e.Message.Should().Contain("ship1");
        e.Message.Should().Contain("non-finite");
    }

    [TestMethod]
    public void AreaOfInterestEntriesRead()
    {
        var b = Sample();
        b.Aois.Add(BznBuilder.Aoi());
        b.Aois.Add(BznBuilder.Aoi());
        Bzn.Read(b.Build()).Aois.Count.Should().Be(2);
    }

    [TestMethod]
    public void AreaOfInterestCountThatDoesNotFitFails()
    {
        var b = Sample();
        b.AoiCountOverride = int.MaxValue;
        Malformed(b).Message.Should().Contain("AOI count");
    }

    [TestMethod]
    public void EmptyPathNameReads()
    {
        var b = Sample();
        b.Paths.Add(("", new[] { new Vector3(1, 2, 3) }));
        var map = Bzn.Read(b.Build());
        ((map.Paths[0].Name, map.Paths[0].Points.Count)).Should().Be(("", 1));
    }

    [TestMethod]
    public void NotAMapFails()
    {
        FluentActions.Invoking(() => Bzn.Read(new byte[] { 1, 2, 3 })).Should().ThrowExactly<InvalidDataException>();
    }
}
