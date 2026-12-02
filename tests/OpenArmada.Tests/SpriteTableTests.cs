using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Formats;

namespace OpenArmada.Tests;

// Sprite tables are built in code (INV-0001).
[TestClass]
public class SpriteTableTests
{
    static SpriteTable Read(string root, params (string Name, string Text)[] tables)
    {
        var map = tables.ToDictionary(t => t.Name, t => t.Text, System.StringComparer.OrdinalIgnoreCase);

        return SpriteTable.Read(root, n => map.TryGetValue(n, out var t) ? t : null);
    }

    const string Head = "sprite_table\n\n";

    [TestMethod]
    public void ReadsRowsWithReferenceMaterialAndComments()
    {
        var t = Read(
            "a.spr",
            ("a.spr", Head + "# c\n@reference=256\n@tmaterial=interface\nbtn.0\tfguic04\t0\t176\t256\t80\t#left\n")
        );
        var s = t.Sprites.Single();
        s.Name.Should().Be("btn.0");
        s.Texture.Should().Be("fguic04");
        ((s.U, s.V, s.W, s.H)).Should().Be((0, 176, 256, 80));
        ((s.ReferenceWidth, s.ReferenceHeight)).Should().Be((256, 256));
        s.Material.Should().Be("interface");
        s.Table.Should().Be("a.spr");
        s.Line.Should().Be(6);
    }

    [TestMethod]
    public void ReferenceWidthAndHeightSetEachAxisAndStayInForce()
    {
        var t = Read(
            "a.spr",
            ("a.spr", Head + "@referenceWidth=128\n@referenceHeight=64\nx t 0 0 32 32\ny t 0 0 32 32\n")
        );
        t.Sprites.All(s => (s.ReferenceWidth, s.ReferenceHeight) == (128, 64)).Should().BeTrue();
    }

    [TestMethod]
    public void RowTrailingDirectivesAreRead()
    {
        var t = Read(
            "a.spr",
            ("a.spr", Head + "@skip=(0,0,0)\nc t 0 32 32 32 @anim=cursor4x1 @cursor @origin=(16,8)\n")
        );
        var s = t.Sprites.Single();
        s.Anim.Should().Be("cursor4x1");
        s.Cursor.Should().BeTrue();
        s.Origin.Should().Be((16, 8));
        s.Skip.Should().Be("(0,0,0)");
    }

    [TestMethod]
    public void IncludeBringsItsSpritesAndAnimationsInOrder()
    {
        var t = Read(
            "m.spr",
            ("m.spr", Head + "@include b.spr\nfirst t 0 0 1 1\n"),
            ("b.spr", Head + "inner t 0 0 1 1\n")
        );
        t.Sprites.Select(s => s.Name).ToArray().Should().Equal(new[] { "inner", "first" });
        t.Sprites[0].Table.Should().Be("b.spr");
    }

    [TestMethod]
    public void IncludeCycleIsReported()
    {
        var e = FluentActions
            .Invoking(() => Read("a.spr", ("a.spr", Head + "@include b.spr\n"), ("b.spr", Head + "@include a.spr\n")))
            .Should()
            .ThrowExactly<InvalidDataException>()
            .Which;
        e.Message.Should().Contain("cycle");
        e.Message.Should().Contain("b.spr:3");
    }

    [TestMethod]
    public void MissingIncludeIsReportedWithTableAndLine()
    {
        var e = FluentActions
            .Invoking(() => Read("a.spr", ("a.spr", Head + "@include gone.spr\n")))
            .Should()
            .ThrowExactly<InvalidDataException>()
            .Which;
        e.Message.Should().Contain("a.spr:3");
        e.Message.Should().Contain("gone.spr");
    }

    [TestMethod]
    public void IncludeOfTheSameTableTwiceIsNotACycle()
    {
        var t = Read(
            "a.spr",
            ("a.spr", Head + "@include b.spr\n@include c.spr\n"),
            ("b.spr", Head + "@include d.spr\n"),
            ("c.spr", Head + "@include d.spr\n"),
            ("d.spr", Head + "x t 0 0 1 1\n")
        );
        t.Sprites.Count.Should().Be(1);
    }

    [TestMethod]
    [Timeout(10000)]
    public void ChainOfIncludeDiamondsReadsPromptly()
    {
        var tables = Enumerable
            .Range(0, 30)
            .Select(i => ($"t{i}.spr", Head + $"@include t{i + 1}.spr\n@include t{i + 1}.spr\n"))
            .Append(("t30.spr", Head + "x t 0 0 1 1\n"))
            .ToArray();
        Read("t0.spr", tables).Sprites.Count.Should().Be(1);
    }

    [TestMethod]
    public void HugeFlipbookCountIsReportedAtItsLine()
    {
        var e = FluentActions
            .Invoking(() =>
                Read(
                    "a.spr",
                    ("a.spr", Head + "@animation a\noffset 2147483647 1 step\n@auto=square\ns t 0 0 8 8 @anim=a\n")
                )
            )
            .Should()
            .ThrowExactly<InvalidDataException>()
            .Which;
        e.Message.Should().Contain("a.spr:4");
    }

    [TestMethod]
    public void FlipbookLeavingTheReferenceAreaIsReportedAtTheSprite()
    {
        var e = FluentActions
            .Invoking(() =>
                Read(
                    "a.spr",
                    (
                        "a.spr",
                        Head + "@animation a\noffset 4 1 step\n@auto=square\n@reference=32\ns t 0 0 32 32 @anim=a\n"
                    )
                )
            )
            .Should()
            .ThrowExactly<InvalidDataException>()
            .Which;
        e.Message.Should().Contain("a.spr:7");
    }

    [TestMethod]
    public void FlipbookWhoseCellsOverflowIntegersIsReported() =>
        FluentActions
            .Invoking(() =>
                Read(
                    "a.spr",
                    ("a.spr", Head + "@animation a\noffset 4 1 step\n@auto=square\ns t 0 0 2000000000 8 @anim=a\n")
                )
            )
            .Should()
            .ThrowExactly<InvalidDataException>();

    const string SprayBlock =
        "@emitter plasmasml\ntype=spray\npixel=(0.9,0.9,0.2)\nsprite=ventplas\nexpansion_rate=1.1\n"
        + "firing_period=0.1\nlifespan=2.999\nvelocity=8.0\nspread_angle=5.0\n";

    [TestMethod]
    public void ASprayEmitterReadsItsFieldsWithTheirUnits()
    {
        var e = Read("a.spr", ("a.spr", Head + SprayBlock + "@end_emitter\n")).Emitters.Single();
        e.Kind.Should().Be(EmitterKind.Spray);
        e.Sprite.Should().Be("ventplas");
        ((e.SpreadAngle, e.ExpansionRate, e.Velocity, e.Lifespan, e.FiringPeriod))
            .Should()
            .Be((5.0, 1.1, 8.0, 2.999, 0.1));
    }

    [TestMethod]
    public void CloudAndBeamEmittersReadTheirType()
    {
        var t = Read(
            "a.spr",
            (
                "a.spr",
                Head
                    + "@emitter c\ntype=cloud\nparticle_count=30\ncloud_radius=20\n@end_emitter\n@emitter b\ntype=beam\n@end_emitter\n"
            )
        );
        t.Emitters.Select(e => e.Kind).ToArray().Should().Equal(new[] { EmitterKind.Cloud, EmitterKind.Beam });
        t.Notes.Count.Should().Be(0);
    }

    [TestMethod]
    public void AnUnknownEmitterKeyIsReportedAndTheRestStillParses()
    {
        var t = Read("a.spr", ("a.spr", Head + SprayBlock + "wobble=3\n@end_emitter\n"));
        t.Emitters.Single().Velocity.Should().Be(8.0);
        t.Notes.Single().Should().Contain("a.spr:12: emitter 'plasmasml' has an unknown key 'wobble'");
    }

    [TestMethod]
    public void AnEmitterBlockWithNoSpriteKeyIsReportedByName()
    {
        var t = Read("a.spr", ("a.spr", Head + "@emitter vent\ntype=spray\nvelocity=3\n@end_emitter\n"));
        t.Emitters.Single().Name.Should().Be("vent");
        t.Notes.Single().Should().Contain("a.spr: emitter 'vent' has no sprite key");
    }

    [TestMethod]
    public void AnUnreadableEmitterValueIsReportedAndTheFieldKeepsItsDefault()
    {
        var t = Read("a.spr", ("a.spr", Head + "@emitter e\ntype=spray\nsprite=s\nvelocity=fast\n@end_emitter\n"));
        t.Emitters.Single().Velocity.Should().Be(0.0);
        t.Notes.Single().Should().Contain("a.spr:6: emitter 'e' key 'velocity' value 'fast' is not a number");
    }

    [TestMethod]
    public void UnterminatedEmitterIsReportedAtItsLine()
    {
        var e = FluentActions
            .Invoking(() => Read("a.spr", ("a.spr", Head + "@emitter rift\ntype=spray\nx t 0 0 1 1\n")))
            .Should()
            .ThrowExactly<InvalidDataException>()
            .Which;
        e.Message.Should().Contain("a.spr:3");
    }

    [TestMethod]
    public void ShortRowAfterKeyframesIsReportedNotSwallowed()
    {
        var e = FluentActions
            .Invoking(() =>
                Read(
                    "a.spr",
                    ("a.spr", Head + "@animation f\ncolour 2 1 linear\n@keyframes\n0 (1,0,0)\n1 (0,0,0)\nx t 0 0 1\n")
                )
            )
            .Should()
            .ThrowExactly<InvalidDataException>()
            .Which;
        e.Message.Should().Contain("a.spr:8");
    }

    [TestMethod]
    public void KeyframeCountOtherThanTheAnimationsCountIsReported()
    {
        // The game's own font tables declare one keyframe more than they hold, so too few is a note.
        var few = Read(
            "a.spr",
            ("a.spr", Head + "@animation f\ncolour 3 1 linear\n@keyframes\n0 (1,0,0)\n1 (0,0,0)\n")
        );
        few.Notes.Single().Should().Contain("a.spr:3");
        var many = FluentActions
            .Invoking(() =>
                Read(
                    "a.spr",
                    ("a.spr", Head + "@animation f\ncolour 1 1 linear\n@keyframes\n0 (1,0,0)\n1 (0,0,0)\ns t 0 0 1 1\n")
                )
            )
            .Should()
            .ThrowExactly<InvalidDataException>()
            .Which;
        many.Message.Should().Contain("a.spr:3");
    }

    [TestMethod]
    public void KeyframeLinesOfOneOrTwoNumbersAreKept()
    {
        var t = Read(
            "a.spr",
            (
                "a.spr",
                Head
                    + "@animation w\nwidth 2 0.0 step\n@keyframes\n3\t\n5\n@animation o\noffset 2 0.0 step\n@keyframes\n0\t0\n4 0 #c\n"
            )
        );
        t.Animations["w"].Keyframes.Count.Should().Be(2);
        t.Animations["o"].Keyframes.Count.Should().Be(2);
    }

    [TestMethod]
    public void AnimationWithoutFieldLineIsReported()
    {
        var e = FluentActions
            .Invoking(() => Read("a.spr", ("a.spr", Head + "@animation f\n")))
            .Should()
            .ThrowExactly<InvalidDataException>()
            .Which;
        e.Message.Should().Contain("a.spr:3");
    }

    [TestMethod]
    public void NumericLinesBeforeTheFieldLineAreReportedByTheFieldLineCheck()
    {
        var e = FluentActions
            .Invoking(() => Read("a.spr", ("a.spr", Head + "@animation f\n1 2\noffset 1 1 step\n")))
            .Should()
            .ThrowExactly<InvalidDataException>()
            .Which;
        e.Message.Should().Contain("a.spr:4");
        e.Message.Should().Contain("expected '<offset|colour|draw|width>");
    }

    [TestMethod]
    public void EmitterWithoutNameIsReported()
    {
        var e = FluentActions
            .Invoking(() => Read("a.spr", ("a.spr", Head + "@emitter\n@end_emitter\n")))
            .Should()
            .ThrowExactly<InvalidDataException>()
            .Which;
        e.Message.Should().Contain("a.spr:3");
        e.Message.Should().Contain("@emitter names no emitter");
    }

    [TestMethod]
    public void UnrecognizedDirectiveIsReportedWithTableAndLine()
    {
        var e = FluentActions
            .Invoking(() => Read("a.spr", ("a.spr", Head + "@bogus=1\n")))
            .Should()
            .ThrowExactly<InvalidDataException>()
            .Which;
        e.Message.Should().Contain("a.spr:3");
        e.Message.Should().Contain("@bogus");
    }

    [TestMethod]
    public void UnrecognizedRowDirectiveIsReported()
    {
        var e = FluentActions
            .Invoking(() => Read("a.spr", ("a.spr", Head + "x t 0 0 1 1 @weird\n")))
            .Should()
            .ThrowExactly<InvalidDataException>()
            .Which;
        e.Message.Should().Contain("a.spr:3");
        e.Message.Should().Contain("@weird");
    }

    [TestMethod]
    public void MalformedRowIsReported()
    {
        var e = FluentActions
            .Invoking(() => Read("a.spr", ("a.spr", Head + "x t 0 zero 1 1\n")))
            .Should()
            .ThrowExactly<InvalidDataException>()
            .Which;
        e.Message.Should().Contain("a.spr:3");
    }

    [TestMethod]
    public void MissingHeaderIsReported() =>
        FluentActions
            .Invoking(() => Read("a.spr", ("a.spr", "x t 0 0 1 1\n")))
            .Should()
            .ThrowExactly<InvalidDataException>();

    [TestMethod]
    public void SquareAnimationStepsRowMajorOverTheGrid()
    {
        var t = Read(
            "a.spr",
            (
                "a.spr",
                Head
                    + "@animation tex2x2\noffset 4 2.0 step\n@auto=square\n@keyframes\n@reference=64\ns t 0 0 32 32 @anim=tex2x2\n"
            )
        );
        var s = t.Sprites.Single();
        t.Frames(s).Select(f => (f.U, f.V)).ToArray().Should().Equal(new[] { (0, 0), (32, 0), (0, 32), (32, 32) });
        t.Animations["tex2x2"].FrameSeconds.Should().Be(0.5);
    }

    [TestMethod]
    public void RowAnimationStepsAcrossAndColumnDown()
    {
        var t = Read(
            "a.spr",
            (
                "a.spr",
                Head
                    + "@animation r\noffset 3 1 step\n@auto=row\n@keyframes\n@animation c\noffset 2 1 step\n@auto=column\n@keyframes\n"
                    + "a t 0 0 8 8 @anim=r\nb t 0 0 8 8 @anim=c\n"
            )
        );
        t.Frames(t.Sprites[0]).Select(f => (f.U, f.V)).ToArray().Should().Equal(new[] { (0, 0), (8, 0), (16, 0) });
        t.Frames(t.Sprites[1]).Select(f => (f.U, f.V)).ToArray().Should().Equal(new[] { (0, 0), (0, 8) });
    }

    [TestMethod]
    public void SpriteWithoutAnimationHasItsOwnRegionAsOnlyFrame()
    {
        var t = Read("a.spr", ("a.spr", Head + "s t 1 2 3 4\n"));
        t.Frames(t.Sprites[0]).Select(f => (f.U, f.V, f.W, f.H)).ToArray().Should().Equal(new[] { (1, 2, 3, 4) });
    }

    [TestMethod]
    public void AnimationDefinedInAnIncludedTableServesAnEarlierSprite()
    {
        var t = Read(
            "m.spr",
            ("m.spr", Head + "@include a.spr\ns t 0 0 8 8 @anim=r\n"),
            ("a.spr", Head + "@animation r\noffset 2 1 step\n@auto=row\n@keyframes\n")
        );
        t.Frames(t.Sprites[0]).Count.Should().Be(2);
    }

    [TestMethod]
    public void KeyframesMayFollowTheFieldLineWithoutTheDirective()
    {
        var t = Read(
            "a.spr",
            ("a.spr", Head + "@animation f\ncolour 2 1.0 linear\n0.0 (1,0,0)\n1.0 (0,0,0)\ns t 0 0 8 8\n")
        );
        t.Animations["f"].Keyframes.Count.Should().Be(2);
        t.Sprites.Count.Should().Be(1);
    }

    [TestMethod]
    public void AnimationsOfAmbientTablesServeSpritesAndSilenceTheNote()
    {
        var other = Read("o.spr", ("o.spr", Head + "@animation r\noffset 2 1 step\n@auto=row\n@keyframes\n"));
        var t = SpriteTable.Read("a.spr", n => n == "a.spr" ? Head + "s t 0 0 8 8 @anim=r\n" : null, new[] { other });
        t.Frames(t.Sprites[0]).Count.Should().Be(2);
        t.Notes.Count.Should().Be(0);
    }

    [TestMethod]
    public void UndefinedAnimationIsANoteAndTheSpriteKeepsItsRegion()
    {
        var t = Read("a.spr", ("a.spr", Head + "s t 0 0 8 8 @anim=nope\n"));
        t.Frames(t.Sprites[0]).Count.Should().Be(1);
        t.Notes.Single().Should().Contain("nope");
        t.Notes.Single().Should().Contain("a.spr:3");
    }

    [TestMethod]
    public void ExplicitKeyframesAreKeptAndEndAtTheNextDirective()
    {
        var t = Read(
            "a.spr",
            (
                "a.spr",
                Head + "@animation f\ncolour 2 1.0 linear\n@keyframes\n0.0\t(1,0,0)\n1.0 (0,0,0)\n\ns t 0 0 8 8\n"
            )
        );
        t.Animations["f"].Keyframes.Count.Should().Be(2);
        t.Sprites.Count.Should().Be(1);
    }

    [TestMethod]
    public void UnknownAnimationFieldOrMethodIsReported()
    {
        FluentActions
            .Invoking(() => Read("a.spr", ("a.spr", Head + "@animation f\nspin 2 1.0 linear\n")))
            .Should()
            .ThrowExactly<InvalidDataException>();
        FluentActions
            .Invoking(() => Read("a.spr", ("a.spr", Head + "@animation f\ncolour 2 1.0 wobble\n")))
            .Should()
            .ThrowExactly<InvalidDataException>();
    }

    [TestMethod]
    public void EmitterBlocksAndSpriteNodesAreKept()
    {
        var t = Read(
            "a.spr",
            (
                "a.spr",
                Head
                    + "@emitter rift\ntype=spray\nvelocity=12\n@end_emitter\n@sprite_node n s const (1,1) (1,1,1) billboard\nx t 0 0 1 1\n"
            )
        );
        t.Emitters.Single().Name.Should().Be("rift");
        t.Emitters.Single().Velocity.Should().Be(12.0);
        var node = t.SpriteNodes.Single();
        ((node.Node, node.Sprite, node.Animation)).Should().Be(("n", "s", "const"));
        ((node.Width, node.Height, node.Colour, node.Billboard)).Should().Be((1f, 1f, new Vector3(1, 1, 1), true));
        ((node.Table, node.Line)).Should().Be(("a.spr", 7));
        t.Sprites.Count.Should().Be(1);
    }

    // The install's own spellings: tabs, leading dots, an unclosed or doubled parenthesis, a commented-out flag.
    [TestMethod]
    public void SpriteNodeLinesAreReadAsTheInstallSpellsThem()
    {
        var t = Read(
            "a.spr",
            (
                "a.spr",
                Head
                    + "@sprite_node a s fire (2.35,10.88) (1,1,1\n"
                    + "@sprite_node b s const (2.5,2.5) (.8,.7,.6)) billboard\n"
                    + "@sprite_node c s const (.7,.7)) (1,.8,0)\n"
                    + "@sprite_node d\ts const\t(.5,.5) (.7,.8,1)\n"
                    + "@sprite_node e s strobe (.5,.5) (1,1,1) //billboard\n"
            )
        );
        var n = t.SpriteNodes.ToDictionary(x => x.Node);
        ((n["a"].Width, n["a"].Height, n["a"].Colour)).Should().Be((2.35f, 10.88f, new Vector3(1, 1, 1)));
        ((n["b"].Colour, n["b"].Billboard)).Should().Be((new Vector3(.8f, .7f, .6f), true));
        ((n["c"].Width, n["c"].Height, n["c"].Colour)).Should().Be((.7f, .7f, new Vector3(1, .8f, 0)));
        ((n["d"].Sprite, n["d"].Animation, n["d"].Width)).Should().Be(("s", "const", .5f));
        n["e"].Billboard.Should().BeFalse();
        t.Notes.Count.Should().Be(0);
    }

    [TestMethod]
    public void ARootTableThatIsNotFoundIsRejectedNamingIt()
    {
        var e = FluentActions.Invoking(() => Read("a.spr")).Should().ThrowExactly<InvalidDataException>().Which;
        e.Message.Should().Be("a.spr: sprite table not found");
    }

    [TestMethod]
    [DataRow("@auto square\n", "a.spr:3: @auto 'square' is not square, row, or column of an @animation")]
    [DataRow(
        "@animation a\n@auto diagonal\n",
        "a.spr:4: @auto 'diagonal' is not square, row, or column of an @animation"
    )]
    [DataRow("@keyframes\n", "a.spr:3: @keyframes outside an @animation")]
    [DataRow("@animation\n", "a.spr:3: @animation names no animation")]
    [DataRow("@include\n", "a.spr:3: @include names no table")]
    [DataRow("@animation a\ndraw 1 x step\n", "a.spr:4: length 'x' is not a number")]
    [DataRow("s t 0 0 8 8 @origin=(1)\n", "a.spr:3: @origin '(1)' is not (x,y)")]
    [DataRow("s t 0 0 8 8 @origin=(a,2)\n", "a.spr:3: @origin 'a' is not a whole number")]
    public void AMalformedConstructIsRejectedNamingTheConstructAndItsLine(string body, string message)
    {
        var e = FluentActions
            .Invoking(() => Read("a.spr", ("a.spr", Head + body)))
            .Should()
            .ThrowExactly<InvalidDataException>()
            .Which;
        e.Message.Should().Be(message);
    }

    [TestMethod]
    [DataRow("-1 0 8 8", "U")]
    [DataRow("0 -1 8 8", "V")]
    [DataRow("0 0 -1 8", "W")]
    [DataRow("0 0 8 -1", "H")]
    public void ANegativeRegionNumberIsRejectedNamingTheField(string region, string field)
    {
        var e = FluentActions
            .Invoking(() => Read("a.spr", ("a.spr", Head + "s t " + region + "\n")))
            .Should()
            .ThrowExactly<InvalidDataException>()
            .Which;
        e.Message.Should().StartWith($"a.spr:3: {field} '-1' is not a whole number");
    }

    [TestMethod]
    public void AnEmitterOfAnUnknownTypeIsANoteNamingTheType()
    {
        var t = Read("a.spr", ("a.spr", Head + "@emitter e\ntype=laser\n@end_emitter\n"));
        t.Notes.Single().Should().Be("a.spr:4: emitter 'e' has unknown type 'laser'");
    }

    [TestMethod]
    public void MalformedSpriteNodeLineIsANoteForThatLineAlone()
    {
        var t = Read(
            "a.spr",
            (
                "a.spr",
                Head
                    + "@animation f\ndraw 1 1 step\n0 1\n"
                    + "@sprite_node bad s const (1,x) (1,1,1)\n"
                    + "@sprite_node\n"
                    + "@sprite_node short s const (1,1)\n"
                    + "@sprite_node good s const (1,1) (1,1,1) billboard\n"
                    + "s t 0 0 8 8\n"
            )
        );
        t.SpriteNodes.Single().Node.Should().Be("good");
        t.Sprites.Count.Should().Be(1);
        t.Animations.ContainsKey("f").Should().BeTrue();
        t.UnreadSpriteNodes.Select(u => u.Note[..u.Note.IndexOf(": ", System.StringComparison.Ordinal)])
            .ToArray()
            .Should()
            .Equal(new[] { "a.spr:6", "a.spr:7", "a.spr:8" });
        t.UnreadSpriteNodes.Select(u => u.Node).ToArray().Should().Equal(new[] { "bad", "", "short" });
        t.UnreadSpriteNodes.Select(u => u.Note).ToArray().Should().BeSubsetOf(t.Notes.ToArray());
    }
}
