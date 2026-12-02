using System.Linq;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Formats;
using OpenArmada.Sandbox;
using static OpenArmada.Tests.SodBytes;

namespace OpenArmada.Tests;

// A model with tens of thousands of nodes in one parent chain or loop is read and walked in linear time (INV-0002).
[TestClass]
public class SodParentChainTests
{
    const int Count = 65535;

    static Sod Chain(bool loop)
    {
        var nodes = Enumerable
            .Range(0, Count)
            .Select(i => new NodeSpec { Name = $"n{i}", Parent = i == 0 ? (loop ? $"n{Count - 1}" : "") : $"n{i - 1}" })
            .ToArray();

        return Sod.Read(new SodBytes(1.8f).Lighting().Nodes(nodes).End());
    }

    [TestMethod]
    [Timeout(30000)]
    public void ParentChainIsReadCheckedAndWalkedInLinearTime()
    {
        var sod = Chain(loop: false);

        sod.Problems.Count.Should().Be(0);
        sod.InParentCycle(sod.Nodes[Count - 1]).Should().BeFalse();
        sod.ChildrenOf(sod.Nodes[0]).Single().Name.Should().Be("n1");
        HardpointGeometry.Offsets(sod).Count.Should().Be(Count);
    }

    [TestMethod]
    [Timeout(30000)]
    public void ParentLoopIsReadCheckedAndWalkedInLinearTime()
    {
        var sod = Chain(loop: true);

        sod.Problems.Count.Should().Be(Count);
        sod.Nodes.All(sod.InParentCycle).Should().BeTrue();
        sod.ChildrenOf(sod.Nodes[0]).Count().Should().Be(0);
        HardpointGeometry.Offsets(sod).Count.Should().Be(Count);
    }
}
