using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Formats;
using static OpenArmada.Tests.SodBytes;

namespace OpenArmada.Tests;

[TestClass]
public class SodHeaderAndTruncationTests
{
    static SodBytes Start(float version, string magic = "Storm3D_SW")
    {
        var sod = new SodBytes(version, magic);
        return version < 1.65f ? sod.TextureMaterials(("tex", "tex.tga", 0f, 0, 0, 0)) : sod;
    }

    static ChannelSpec Channel() => new() { Node = "n", Keys = [new float[12]] };

    [TestMethod]
    public void EmitterNodeReadsBackWithItsEmitterName()
    {
        var sod = Sod.Read(
            Start(1.8f)
                .Lighting()
                .Nodes(
                    new NodeSpec
                    {
                        Name = "fx",
                        Parent = "root",
                        Type = 12,
                        Emitter = "sparks",
                    }
                )
                .End()
        );
        var node = sod.Nodes.Single();
        Assert.AreEqual(
            (Sod.NodeType.Emitter, "fx", "root", "sparks"),
            (node.Type, node.Name, node.Parent, node.Emitter)
        );
    }

    [TestMethod]
    public void StarTrekDbHeaderReadsLikeStorm3d()
    {
        byte[] Build(string magic) =>
            Start(1.8f, magic).Lighting(("lit", 1f, 1)).Nodes(new NodeSpec { Name = "n", Parent = "" }).End();
        var alt = Sod.Read(Build("StarTrekDB"));
        var std = Sod.Read(Build("Storm3D_SW"));
        Assert.AreEqual(
            (std.Version, std.LightingMaterials.Single().Name, std.Nodes.Single().Name),
            (alt.Version, alt.LightingMaterials.Single().Name, alt.Nodes.Single().Name)
        );
    }

    [TestMethod]
    public void UnknownNodeTypeIsMalformedAndNamed()
    {
        var data = Start(1.8f)
            .Lighting()
            .Nodes(
                new NodeSpec
                {
                    Name = "n",
                    Parent = "",
                    Type = 99,
                }
            )
            .End();
        var e = Assert.ThrowsExactly<InvalidDataException>(() => Sod.Read(data));
        StringAssert.Contains(e.Message, "unknown node type 99");
    }

    [TestMethod]
    [DataRow(1.4f)]
    [DataRow(1.5f)]
    [DataRow(1.6f)]
    [DataRow(1.7f)]
    [DataRow(1.8f)]
    public void TrailingBytesAreMalformedAndCounted(float version)
    {
        var whole = Start(version).Lighting().Nodes().End();
        var e = Assert.ThrowsExactly<InvalidDataException>(() => Sod.Read([.. whole, 0, 0, 0]));
        StringAssert.Contains(e.Message, "3 trailing bytes");
    }

    [TestMethod]
    [DataRow(1.4f)]
    [DataRow(1.5f)]
    [DataRow(1.6f)]
    public void TextureTableCutOffIsMalformedAndNamed(float version)
    {
        var whole = Start(version).Lighting().Nodes().End();
        // 10 header bytes, 4 version bytes, 2 count bytes: the cut lands inside the first entry's name.
        var cut = whole[..19];
        var e = Assert.ThrowsExactly<InvalidDataException>(() => Sod.Read(cut));
        StringAssert.Contains(e.Message, "SOD is cut off (19 bytes)");
    }

    [TestMethod]
    [DataRow(1.4f)]
    [DataRow(1.5f)]
    [DataRow(1.6f)]
    [DataRow(1.7f)]
    [DataRow(1.8f)]
    public void ChannelSectionCutOffIsMalformedAndNamed(float version)
    {
        var whole = Start(version).Lighting().Nodes().Channels(Channel()).End();
        // From 1.6 on a 2-byte reference count follows the channels; the cut lands inside the keyframe.
        var cut = whole[..(whole.Length - (version >= 1.55f ? 2 : 0) - 10)];
        var e = Assert.ThrowsExactly<InvalidDataException>(() => Sod.Read(cut));
        StringAssert.Contains(e.Message, $"SOD is cut off ({cut.Length} bytes)");
    }
}
