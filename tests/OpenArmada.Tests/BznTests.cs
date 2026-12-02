using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;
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
        Assert.AreEqual(
            (2051, "Test Map", "tech1.tt", "federation", "mbgstars.sod"),
            (map.Version, map.Description, map.TechTree, map.Race, map.BackgroundArt)
        );
        Assert.AreEqual(
            new MapBounds
            {
                MinX = 0,
                MaxX = 6400,
                MinY = -28.5f,
                MaxY = 105.5f,
                MinZ = 0,
                MaxZ = 6400,
            },
            map.Bounds
        );
    }

    [TestMethod]
    public void ReadsObjectWithClassPositionOrientationAndTeam()
    {
        var b = Sample();
        b.Objects[0] = b.Objects[0] with { Yaw = 0.5f };
        var o = Bzn.Read(b.Build()).Objects.Single();
        Assert.AreEqual(("fbattle", 2, "ship1", new Vector3(100, 38.5f, 200)), (o.Class, o.Team, o.Label, o.Position));
        Assert.AreEqual(MathF.Cos(0.5f), o.Right.X, 1e-6f);
        Assert.AreEqual(MathF.Sin(0.5f), o.Front.X, 1e-6f);
    }

    [TestMethod]
    public void ObjectWithClassPrefixKeepsPrefixTokensRaw()
    {
        var b = Sample();
        b.Objects[0] = b.Objects[0] with { Prefix = new[] { BznBuilder.Ptr(9), BznBuilder.Bool(false) } };
        var o = Bzn.Read(b.Build()).Objects.Single();
        CollectionAssert.AreEqual(new byte[] { 8, 1 }, o.Prefix.Select(t => t.Type).ToArray());
        Assert.AreEqual(20, o.Tail.Count);
        Assert.AreEqual(("Display fbattle", "federation"), (o.DisplayName, o.Race));
    }

    [TestMethod]
    public void ReadsTeamsMissionAndPaths()
    {
        var b = Sample();
        b.Paths.Add(("Camera_1", new[] { new Vector3(1, 38.5f, 2), new Vector3(3, 38.5f, 4) }));
        var map = Bzn.Read(b.Build());
        Assert.AreEqual((9, 8, 3500f), (map.Teams.Count, map.Teams[8].Color, map.Teams[8].Unknown2));
        Assert.AreEqual("EmptyMission", map.MissionClass);
        Assert.AreEqual(("Camera_1", 2), (map.Paths[0].Name, map.Paths[0].Points.Count));
        Assert.AreEqual(new Vector3(3, 38.5f, 4), map.Paths[0].Points[1]);
    }

    [TestMethod]
    public void ReadsAPathsTypeFromItsFieldToken()
    {
        var b = Sample();
        b.Paths.Add(("belt", new[] { new Vector3(1, 38.5f, 2) }));
        b.Paths.Add(("plain", new[] { new Vector3(3, 38.5f, 4) }));
        b.PathTypes["belt"] = 3;
        var map = Bzn.Read(b.Build());
        Assert.AreEqual(3, map.Paths[0].Type);
        Assert.AreEqual(0, map.Paths[1].Type);
    }

    [TestMethod]
    public void TeamOutsideTheGameRangeFails()
    {
        var b = Sample();
        b.Objects[0] = b.Objects[0] with { Team = 9 };
        var e = Assert.ThrowsExactly<InvalidDataException>(() => Bzn.Read(b.Build()));
        StringAssert.Contains(e.Message, "team 9");
    }

    [TestMethod]
    public void NonFinitePositionFails()
    {
        var b = Sample();
        b.Objects[0] = b.Objects[0] with { Position = new Vector3(float.NaN, 0, 0) };
        var e = Assert.ThrowsExactly<InvalidDataException>(() => Bzn.Read(b.Build()));
        StringAssert.Contains(e.Message, "ship1");
    }

    [TestMethod]
    public void UnrecognizedTokenTypeIsReportedWithItsOffset()
    {
        var b = Sample();
        var good = b.Build();
        b.Extra = new() { BznBuilder.Token(99, new byte[4]) };
        var e = Assert.ThrowsExactly<InvalidDataException>(() => Bzn.Read(b.Build()));
        StringAssert.Contains(e.Message, $"type 99 at offset {good.Length}");
    }

    [TestMethod]
    public void TokensAfterTheLastSectionAreReportedWithTheirOffset()
    {
        var b = Sample();
        var good = b.Build();
        b.Extra = new() { BznBuilder.Int(1) };
        var e = Assert.ThrowsExactly<InvalidDataException>(() => Bzn.Read(b.Build()));
        StringAssert.Contains(e.Message, $"offset {good.Length}");
    }

    [TestMethod]
    public void TruncatedMapFailsWithTheOffsetItEndsAt()
    {
        var bytes = Sample().Build();
        foreach (var cut in new[] { bytes.Length - 3, bytes.Length - 200, 20, 400 })
        {
            var e = Assert.ThrowsExactly<InvalidDataException>(() => Bzn.Read(bytes[..cut]), $"cut at {cut}");
            var m = Regex.Match(e.Message, @"offset (\d+)");
            Assert.IsTrue(m.Success, $"cut at {cut}: {e.Message}");
            var offset = int.Parse(m.Groups[1].Value);
            Assert.IsTrue(offset <= cut && offset >= cut - 140, $"cut at {cut} reported offset {offset}"); // 140: the largest token is 136 bytes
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
        var e = Assert.ThrowsExactly<InvalidDataException>(() => Bzn.Read(bytes));
        StringAssert.Contains(e.Message, $"at offset {ObjectOffset(bytes, "fbattle")}");
        StringAssert.Contains(e.Message, "unrecognized class record");
    }

    [TestMethod]
    public void ObjectWithAPrefixPastTheLimitAndAValidTailIsReportedAtItsOffset()
    {
        var b = Sample();
        b.Objects[0] = b.Objects[0] with { Prefix = Enumerable.Repeat(BznBuilder.Bool(false), 70).ToArray() };
        var bytes = b.Build();
        var e = Assert.ThrowsExactly<InvalidDataException>(() => Bzn.Read(bytes));
        StringAssert.Contains(e.Message, $"at offset {ObjectOffset(bytes, "fbattle")}");
        StringAssert.Contains(e.Message, "unrecognized class record");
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
        var e = Assert.ThrowsExactly<InvalidDataException>(() => Bzn.Read(bytes));
        StringAssert.Contains(e.Message, $"at offset {ObjectOffset(bytes, "fbattle")}");
        StringAssert.Contains(e.Message, "unrecognized class record");
    }

    [TestMethod]
    public void BoundsRemapIsUnsupported()
    {
        var b = Sample();
        b.Rescale = true;
        Assert.ThrowsExactly<UnsupportedFormatException>(() => Bzn.Read(b.Build()));
    }

    [TestMethod]
    public void SaveGameIsUnsupported()
    {
        var b = Sample();
        b.MissionSave = false;
        Assert.ThrowsExactly<UnsupportedFormatException>(() => Bzn.Read(b.Build()));
    }

    [TestMethod]
    public void ObjectCountLargerThanTheFileFailsWithoutAllocating()
    {
        var b = Sample();
        b.CountOverride = int.MaxValue;
        Assert.ThrowsExactly<InvalidDataException>(() => Bzn.Read(b.Build()));
    }

    [TestMethod]
    public void VersionsOutsideTheReadRangeAreUnsupported()
    {
        var b = Sample();
        b.Version = 2040;
        Assert.ThrowsExactly<UnsupportedFormatException>(() => Bzn.Read(b.Build()));
    }

    [TestMethod]
    public void NonFinitePathPointFailsNamingThePath()
    {
        foreach (var bad in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
        {
            var b = Sample();
            b.Paths.Add(("belt", new[] { new Vector3(1, 2, 3), new Vector3(4, bad, 6) }));
            var e = Assert.ThrowsExactly<InvalidDataException>(() => Bzn.Read(b.Build()), $"{bad}");
            StringAssert.Contains(e.Message, "belt");
            StringAssert.Contains(e.Message, "offset");
        }
    }

    static InvalidDataException Malformed(BznBuilder b) =>
        Assert.ThrowsExactly<InvalidDataException>(() => Bzn.Read(b.Build()));

    [TestMethod]
    public void SaveGameDescThatIsNotHexFails()
    {
        var b = Sample();
        b.Preamble = t => Regex.Replace(t, "saveGameDesc = [0-9a-f]+", "saveGameDesc = xyz");
        StringAssert.Contains(Malformed(b).Message, "saveGameDesc");
    }

    [TestMethod]
    public void MissingPreambleLinesFail()
    {
        var b = Sample();
        b.Preamble = t => t.Replace("saveGameDesc", "saveDesc");
        StringAssert.Contains(Malformed(b).Message, "saveGameDesc");
        b.Preamble = t => t.Replace("binarySave [1] =", "binary [1] =");
        StringAssert.Contains(Malformed(b).Message, "binarySave");
        b.Preamble = t => t.Replace("version [1] =", "ver [1] =");
        StringAssert.Contains(Malformed(b).Message, "version");
    }

    [TestMethod]
    public void NonIntegerVersionFails()
    {
        var b = Sample();
        b.Preamble = t => t.Replace("2051", "20x1");
        StringAssert.Contains(Malformed(b).Message, "version");
    }

    [TestMethod]
    public void VersionsJustOutsideTheRangeAreUnsupported()
    {
        foreach (var v in new[] { 2049, 2053 })
        {
            var b = Sample();
            b.Version = v;
            var e = Assert.ThrowsExactly<UnsupportedFormatException>(() => Bzn.Read(b.Build()));
            StringAssert.Contains(e.Message, v.ToString());
        }
    }

    [TestMethod]
    public void VersionsAtEitherEndOfTheRangeRead()
    {
        foreach (var v in new[] { 2050, 2052 })
        {
            var b = Sample();
            b.Version = v;
            Assert.AreEqual(v, Bzn.Read(b.Build()).Version);
        }
    }

    [TestMethod]
    public void TextFormMapIsUnsupported()
    {
        var b = Sample();
        b.Preamble = t => t.Replace("true", "false");
        var e = Assert.ThrowsExactly<UnsupportedFormatException>(() => Bzn.Read(b.Build()));
        StringAssert.Contains(e.Message, "binarySave false");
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
            StringAssert.Contains(Malformed(b).Message, "map bounds", string.Join(",", bounds));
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
            StringAssert.Contains(e.Message, "path 0 name length");
            StringAssert.Contains(e.Message, "offset");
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
            StringAssert.Contains(e.Message, "path 'belt' point count");
            StringAssert.Contains(e.Message, "offset");
        }
    }

    [TestMethod]
    public void NegativePathCountFails()
    {
        var b = Sample();
        b.PathCountOverride = -1;
        StringAssert.Contains(Malformed(b).Message, "path count -1");
    }

    [TestMethod]
    public void NegativeObjectCountFails()
    {
        var b = Sample();
        b.CountOverride = -1;
        StringAssert.Contains(Malformed(b).Message, "object count -1");
    }

    [TestMethod]
    public void NonFiniteOrientationAxisFails()
    {
        var b = Sample();
        b.Objects[0] = b.Objects[0] with { Axes = new[] { 1, 0, 0, float.NaN, 1, 0, 0, 0, 1 } };
        var e = Malformed(b);
        StringAssert.Contains(e.Message, "ship1");
        StringAssert.Contains(e.Message, "non-finite");
    }

    [TestMethod]
    public void AreaOfInterestEntriesRead()
    {
        var b = Sample();
        b.Aois.Add(BznBuilder.Aoi());
        b.Aois.Add(BznBuilder.Aoi());
        Assert.AreEqual(2, Bzn.Read(b.Build()).Aois.Count);
    }

    [TestMethod]
    public void AreaOfInterestCountThatDoesNotFitFails()
    {
        var b = Sample();
        b.AoiCountOverride = int.MaxValue;
        StringAssert.Contains(Malformed(b).Message, "AOI count");
    }

    [TestMethod]
    public void EmptyPathNameReads()
    {
        var b = Sample();
        b.Paths.Add(("", new[] { new Vector3(1, 2, 3) }));
        var map = Bzn.Read(b.Build());
        Assert.AreEqual(("", 1), (map.Paths[0].Name, map.Paths[0].Points.Count));
    }

    [TestMethod]
    public void NotAMapFails()
    {
        Assert.ThrowsExactly<InvalidDataException>(() => Bzn.Read(new byte[] { 1, 2, 3 }));
    }
}
