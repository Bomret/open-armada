using System;
using System.IO;
using System.Linq;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Formats;
using static OpenArmada.Tests.SodBytes;

namespace OpenArmada.Tests;

[TestClass]
public class SodV12AndChannelTests
{
    static SodBytes.MeshSpec Polygon(int corners) =>
        new()
        {
            TextureMaterial = "",
            Texture = "tex",
            Lighting = "lit",
            Vertices = Math.Max(corners, 1),
            TexCoords = Math.Max(corners, 1),
            Corners = Enumerable.Range(0, corners).Select(i => (i, i)).ToArray(),
        };

    static SodBytes V12(params MeshSpec[] meshes) =>
        new SodBytes(1.2f)
            .TextureMaterials(("tex", "tex.tga", 0f, 0, 0, 0))
            .Lighting(("lit", 1f, 3))
            .Nodes(
                meshes
                    .Select(
                        (m, i) =>
                            new NodeSpec
                            {
                                Name = $"n{i}",
                                Parent = "",
                                Mesh = m,
                            }
                    )
                    .ToArray()
            );

    static Sod.Mesh OnlyMesh(Sod sod) => sod.Nodes.Single().Mesh!;

    [TestMethod]
    public void V12QuadGivesSixCorners()
    {
        var group = OnlyMesh(Sod.Read(V12(Polygon(4)).End())).Groups.Single();
        group.Corners.Should().Equal(new (ushort, ushort)[] { (0, 0), (1, 1), (2, 2), (0, 0), (2, 2), (3, 3) });
    }

    [TestMethod]
    public void V12PentagonGivesNineCorners()
    {
        OnlyMesh(Sod.Read(V12(Polygon(5)).End()))
            .Groups.Single()
            .Corners.Should()
            .Equal(new (ushort, ushort)[] { (0, 0), (1, 1), (2, 2), (0, 0), (2, 2), (3, 3), (0, 0), (3, 3), (4, 4) });
    }

    [TestMethod]
    public void V12PolygonOfFewerThanThreeCornersGivesNone()
    {
        var mesh = Polygon(2) with
        {
            Polygons =
            [
                [(0, 0), (1, 1)],
                [(0, 0)],
                [],
            ],
        };
        OnlyMesh(Sod.Read(V12(mesh).End())).Groups.Single().Corners.Length.Should().Be(0);
    }

    [TestMethod]
    public void V12MeshWithSeveralPolygonsHasOneGroupOfTheirTriangles()
    {
        var mesh = Polygon(4) with
        {
            Polygons =
            [
                [(0, 0), (1, 1), (2, 2)],
                [(0, 0), (2, 2), (3, 3), (1, 1)],
            ],
        };
        var m = OnlyMesh(Sod.Read(V12(mesh).End()));
        m.Groups.Count.Should().Be(1);
        m.Groups[0].Corners.Length.Should().Be(3 + 6);
        m.Groups[0].Material.Should().Be("lit");
    }

    [TestMethod]
    public void V12LightingModelReadsBackOneBelowTheStoredByte()
    {
        var sod = Sod.Read(V12(Polygon(3)).End());
        var m = sod.LightingMaterials.Single();
        m.StoredModel.Should().Be((byte)3);
        m.Model.Should().Be((byte)2);
    }

    [TestMethod]
    public void V12FileHasNoChannelsAndNoReferences()
    {
        var sod = Sod.Read(V12(Polygon(3)).End());
        sod.Channels.Count.Should().Be(0);
        sod.References.Count.Should().Be(0);
    }

    [TestMethod]
    public void CutOffV12FileIsInvalidData()
    {
        var bytes = V12(Polygon(4)).End();
        FluentActions.Invoking(() => Sod.Read(bytes[..^3])).Should().ThrowExactly<InvalidDataException>();
    }

    [TestMethod]
    public void V12FileWithTrailingBytesIsInvalidData()
    {
        var bytes = V12(Polygon(4)).End().Append((byte)0).ToArray();
        FluentActions.Invoking(() => Sod.Read(bytes)).Should().ThrowExactly<InvalidDataException>();
    }

    static float[] Key(float seed) => Enumerable.Range(0, 12).Select(i => seed + i).ToArray();

    static float[] Flat(Sod.Matrix34 m) =>
        [
            m.Right.X,
            m.Right.Y,
            m.Right.Z,
            m.Up.X,
            m.Up.Y,
            m.Up.Z,
            m.Front.X,
            m.Front.Y,
            m.Front.Z,
            m.Position.X,
            m.Position.Y,
            m.Position.Z,
        ];

    static readonly ChannelSpec[] Channels =
    [
        new()
        {
            Node = "a",
            Period = 2.5f,
            Keys = [Key(0), Key(100), Key(200)],
        },
        new() { Node = "empty", Period = 7f },
        new()
        {
            Node = "b",
            Period = 0.5f,
            Keys = [Key(50)],
        },
    ];

    [TestMethod]
    [DataRow(1.4f)]
    [DataRow(1.5f)]
    [DataRow(1.6f)]
    [DataRow(1.7f)]
    [DataRow(1.8f)]
    public void ChannelsDecodeWithNodePeriodAndKeyframesInOrder(float version)
    {
        var file = new SodBytes(version);
        if (version < 1.65f)
            file.TextureMaterials();
        var sod = Sod.Read(file.Lighting().Nodes().Channels(Channels).End());

        sod.Channels.Count.Should().Be(3);
        for (var i = 0; i < Channels.Length; i++)
        {
            var got = sod.Channels[i];
            got.Node.Should().Be(Channels[i].Node);
            got.Period.Should().Be(Channels[i].Period);
            got.Keyframes.Length.Should().Be(Channels[i].Keys.Length);
            for (var k = 0; k < got.Keyframes.Length; k++)
            {
                Flat(got.Keyframes[k]).Should().Equal(Channels[i].Keys[k]);
            }
        }
    }

    [TestMethod]
    [DataRow(1.6f, 0f)]
    [DataRow(1.7f, 0f)]
    [DataRow(1.8f, 0.25f)]
    public void ReferencesFollowTheChannelsFromV16(float version, float offset)
    {
        // Versions before 1.7 start with a texture material table.
        var bytes = version < 1.65f ? new SodBytes(version).TextureMaterials() : new SodBytes(version);
        var sod = Sod.Read(bytes.Lighting().Nodes().Channels(Channels).End((2, "a", "walk", 0.25f)));
        var r = sod.References.Single();
        ((r.Node, r.Animation, r.Offset)).Should().Be(("a", "walk", offset));
        sod.Channels.Count.Should().Be(3);
    }
}
