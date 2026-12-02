using System.Linq;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Formats;
using static OpenArmada.Tests.SodBytes;

namespace OpenArmada.Tests;

[TestClass]
public class SodModelDataTests
{
    [TestMethod]
    public void TextureMaterialBeforeV17KeepsItsBlendBytes()
    {
        var sod = Sod.Read(
            new SodBytes(1.6f).TextureMaterials(("fx", "fxtex", 0.25f, 5, 6, 2)).Lighting().Nodes().End()
        );
        var t = sod.TextureMaterials.Single();
        t.Transparency.Should().Be(0.25f);
        (t.SrcBlend, t.DstBlend, t.Filter).Should().Be(((byte)5, (byte)6, (byte)2));
    }

    [TestMethod]
    public void LightingModelByteOfAnOldFileIsOneAboveTheModel()
    {
        // Versions up to 1.4 store model + 1 (Armada.exe 0x59bd80); the installed files hold 1 to 3 there.
        var old = Sod.Read(new SodBytes(1.4f).TextureMaterials().Lighting(("a", 1f, 3), ("b", 1f, 1)).Nodes().End());
        old.LightingMaterials.Select(m => m.Model).ToArray().Should().Equal(new byte[] { 2, 0 });
    }

    [TestMethod]
    public void LightingModelByteOfV15IsTheModel()
    {
        var sod = Sod.Read(new SodBytes(1.5f).TextureMaterials().Lighting(("a", 1f, 2)).Nodes().End());
        sod.LightingMaterials.Single().Model.Should().Be(2);
    }

    [TestMethod]
    public void ParentCycleIsReportedForEveryNodeInIt()
    {
        var sod = Sod.Read(
            new SodBytes(1.8f)
                .Lighting()
                .Nodes(
                    new NodeSpec { Name = "a", Parent = "b" },
                    new NodeSpec { Name = "b", Parent = "a" },
                    new NodeSpec { Name = "c", Parent = "a" }
                )
                .End()
        );
        sod.Problems.Count.Should().Be(2);
        sod.Problems.Any(p => p.Contains("'a'") && p.Contains("cycle")).Should().BeTrue();
        sod.Problems.Any(p => p.Contains("'b'") && p.Contains("cycle")).Should().BeTrue();
    }

    [TestMethod]
    public void NodeNamingItselfAsParentIsReported()
    {
        var sod = Sod.Read(new SodBytes(1.8f).Lighting().Nodes(new NodeSpec { Name = "a", Parent = "a" }).End());
        sod.Problems.Single().Should().Contain("'a'");
    }

    [TestMethod]
    public void FaceCornerPastTheVerticesIsReportedForTheNode()
    {
        var mesh = Triangle() with { Corners = new[] { (0, 0), (1, 1), (9, 2) } };
        var sod = Sod.Read(
            new SodBytes(1.8f)
                .Lighting(("lit", 1f, 1))
                .Nodes(
                    new NodeSpec
                    {
                        Name = "hull",
                        Parent = "",
                        Mesh = mesh,
                    }
                )
                .End()
        );
        sod.Problems.Single().Should().Contain("hull");
        sod.Problems.Single().Should().Contain("vertex 9");
    }

    [TestMethod]
    public void FaceCornerPastTheTexCoordsIsReportedForTheNode()
    {
        var mesh = Triangle() with { Corners = new[] { (0, 0), (1, 7), (2, 2) } };
        var sod = Sod.Read(
            new SodBytes(1.8f)
                .Lighting(("lit", 1f, 1))
                .Nodes(
                    new NodeSpec
                    {
                        Name = "hull",
                        Parent = "",
                        Mesh = mesh,
                    }
                )
                .End()
        );
        sod.Problems.Single().Should().Contain("texture coordinate 7");
    }

    [TestMethod]
    public void NodeWithUnknownParentIsReported()
    {
        var sod = Sod.Read(
            new SodBytes(1.8f)
                .Lighting()
                .Nodes(new NodeSpec { Name = "root", Parent = "" }, new NodeSpec { Name = "wing", Parent = "nowhere" })
                .End()
        );
        sod.Problems.Single().Should().Contain("'wing'");
        sod.Problems.Single().Should().Contain("'nowhere'");
    }

    [TestMethod]
    public void WellFormedModelHasNoProblems()
    {
        var sod = Sod.Read(
            new SodBytes(1.8f)
                .Lighting(("lit", 1f, 1))
                .Nodes(
                    new NodeSpec { Name = "root", Parent = "" },
                    new NodeSpec
                    {
                        Name = "hull",
                        Parent = "root",
                        Mesh = Triangle(),
                    }
                )
                .End()
        );
        sod.Problems.Count.Should().Be(0);
    }

    [TestMethod]
    public void CutOffFileIsInvalidData()
    {
        var whole = new SodBytes(1.7f)
            .Lighting(("lit", 1f, 1))
            .Nodes(new NodeSpec { Name = "root", Parent = "" })
            .End((0, "root", "spin", 0f));
        // Cut inside a value, and inside the last name.
        foreach (var cut in new[] { 20, whole.Length - 2 })
        {
            FluentActions
                .Invoking(() => Sod.Read(whole[..cut]))
                .Should()
                .ThrowExactly<System.IO.InvalidDataException>();
        }
    }

    [TestMethod]
    [DataRow((byte)0, false)]
    [DataRow((byte)1, true)]
    [DataRow((byte)2, false)]
    public void OnlyCullByteOneCullsBackFaces(byte cull, bool culled)
    {
        // Armada.exe culls in software only for the value 1 (0x5a3de0); every other value draws both sides.
        var sod = Sod.Read(
            new SodBytes(1.8f)
                .Lighting(("lit", 1f, 1))
                .Nodes(
                    new NodeSpec
                    {
                        Name = "m",
                        Parent = "",
                        Mesh = Triangle() with { Cull = cull },
                    }
                )
                .End()
        );
        sod.Nodes.Single().Mesh!.BackfaceCull.Should().Be(culled);
    }
}
