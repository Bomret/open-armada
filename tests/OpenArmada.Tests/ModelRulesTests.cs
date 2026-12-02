using System.Numerics;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Assets;
using OpenArmada.Formats;

namespace OpenArmada.Tests;

// The rules the model preview draws by, tested without Godot on models built in code (INV-0001).
[TestClass]
public class ModelRulesTests
{
    static Sod.Mesh MeshOf(string textureMaterial, string texture = "tex") =>
        new() { TextureMaterial = textureMaterial, Texture = texture };

    static Sod V17() => new() { Version = 1.7f };

    [TestMethod]
    [DataRow("default", BlendMode.Opaque, 1f)]
    [DataRow("additive", BlendMode.Add, 1f)]
    [DataRow("translucent", BlendMode.Alpha, 0.5f)]
    [DataRow("alpha", BlendMode.Alpha, 1f)]
    [DataRow("alphathreshold", BlendMode.Cutout, 1f)]
    [DataRow("Additive", BlendMode.Add, 1f)]
    public void NamedTextureMaterialBlendsAsTheGameDefinesIt(string name, BlendMode mode, float opacity)
    {
        var look = ModelRules.Look(V17(), MeshOf(name));
        look.Problem.Should().BeNull();
        look.Blend.Should().Be(new BlendState { Mode = mode, Opacity = opacity });
    }

    [TestMethod]
    public void RenderTypeNamedAloneIsReadWithoutRegardToCase()
    {
        ModelRules.Blend("Additive")!.Mode.Should().Be(BlendMode.Add);
        ModelRules.Blend("ALPHATHRESHOLD")!.Mode.Should().Be(BlendMode.Cutout);
        ModelRules.Blend("nosuch").Should().BeNull();
    }

    [TestMethod]
    public void WireframeTextureMaterialDrawsEdges()
    {
        ModelRules.Look(V17(), MeshOf("wireframe")).Blend!.Wireframe.Should().BeTrue();
    }

    [TestMethod]
    public void UnknownTextureMaterialIsReportedWithItsName()
    {
        var look = ModelRules.Look(V17(), MeshOf("sparkly"));
        look.Blend.Should().BeNull();
        look.Problem.Should().Contain("'sparkly'");
    }

    static Sod Old(float transparency, byte src, byte dst, byte filter = 2) =>
        new()
        {
            Version = 1.2f,
            TextureMaterials =
            [
                new Sod.TextureMaterial
                {
                    Name = "fx",
                    Texture = "fxtex",
                    Transparency = transparency,
                    SrcBlend = src,
                    DstBlend = dst,
                    Filter = filter,
                },
            ],
        };

    [TestMethod]
    public void OldEntryNamesTheTextureAndBlendsAdditivelyWithOneOne()
    {
        var look = ModelRules.Look(Old(0.2f, 2, 2), MeshOf("", "fx"));
        look.Texture.Should().Be("fxtex");
        look.Blend.Should().Be(new BlendState { Mode = BlendMode.Add, Opacity = 0.8f });
    }

    [TestMethod]
    public void OldEntryWithSourceAlphaBlendsByAlphaAtItsOpacityAndAlphaTests()
    {
        // The alpha test is on for every entry but one/one (FUN_0059b230): texels below 128/255 are dropped.
        var look = ModelRules.Look(Old(0.25f, 5, 6), MeshOf("", "fx"));
        look.Blend.Should()
            .Be(
                new BlendState
                {
                    Mode = BlendMode.Alpha,
                    Opacity = 0.75f,
                    AlphaTest = true,
                }
            );
    }

    [TestMethod]
    public void OldEntryWithSourceAlphaAndHighTransparencyKeepsItsOpacityAndAlphaTests()
    {
        var look = ModelRules.Look(Old(0.75f, 5, 6), MeshOf("", "fx"));
        look.Blend.Should()
            .Be(
                new BlendState
                {
                    Mode = BlendMode.Alpha,
                    Opacity = 0.25f,
                    AlphaTest = true,
                }
            );
    }

    [TestMethod]
    public void OldEntryWithOneZeroAlphaTests()
    {
        // The game turns alpha test on for every entry whose blend is not one/one (FUN_0059b230).
        ModelRules.Look(Old(0f, 2, 1), MeshOf("", "fx")).Blend!.Mode.Should().Be(BlendMode.Cutout);
    }

    [TestMethod]
    public void OldEntryFilterOneIsNearest()
    {
        ModelRules.Look(Old(0f, 2, 1, 1), MeshOf("", "fx")).Blend!.Nearest.Should().BeTrue();
    }

    [TestMethod]
    public void OldEntryWithAnUnknownBlendValueIsReportedWithItsName()
    {
        var look = ModelRules.Look(Old(0f, 3, 9), MeshOf("", "fx"));
        look.Blend.Should().BeNull();
        look.Problem.Should().Contain("'fx'");
        look.Problem.Should().Contain("3/9");
    }

    [TestMethod]
    public void OldMeshNamingNoEntryIsReported()
    {
        ModelRules.Look(Old(0f, 2, 1), MeshOf("", "gone")).Problem.Should().Contain("'gone'");
    }

    [TestMethod]
    public void MeshWithoutAnyTextureMaterialNameDrawsOpaque()
    {
        var look = ModelRules.Look(Old(0f, 2, 1), MeshOf("", ""));
        look.Problem.Should().BeNull();
        look.Blend!.Mode.Should().Be(BlendMode.Opaque);
    }

    static Sod.LightingMaterial Material(string name, byte model, float power = 8f) =>
        new()
        {
            Name = name,
            Model = model,
            Ambient = new Vector3(0.1f, 0.1f, 0.1f),
            Diffuse = new Vector3(0.2f, 0.4f, 0.6f),
            Specular = new Vector3(1f, 0.5f, 0f),
            SpecularPower = power,
        };

    [TestMethod]
    public void LightingMaterialKeepsItsModelColorsAndPower()
    {
        var s = ModelRules.Lighting(Material("hull", 2))!;
        s.Model.Should().Be(LightingModel.Phong);
        s.Diffuse.Should().Be(new Vector3(0.2f, 0.4f, 0.6f));
        s.Specular.Should().Be(new Vector3(1f, 0.5f, 0f));
        s.Power.Should().Be(8f);
    }

    [TestMethod]
    [DataRow((byte)0, LightingModel.Constant)]
    [DataRow((byte)1, LightingModel.Lambert)]
    public void LightingModelsOfTheGame(byte model, LightingModel expected) =>
        ModelRules.Lighting(Material("hull", model))!.Model.Should().Be(expected);

    [TestMethod]
    public void UnknownLightingModelIsNotInvented()
    {
        ModelRules.Lighting(Material("hull", 7)).Should().BeNull();
    }

    [TestMethod]
    public void TeamMaterialTakesTheTeamColorForDiffuseAndSpecularAndNoAmbient()
    {
        var s = ModelRules.Lighting(Material("Team_Fed", 2, 30f))!.WithTeam(new Vector3(0f, 0.4f, 1f));
        ModelRules.IsTeam("Team_Fed").Should().BeTrue();
        s.Ambient.Should().Be(Vector3.Zero);
        s.Diffuse.Should().Be(new Vector3(0f, 0.4f, 1f));
        s.Specular.Should().Be(new Vector3(0f, 0.4f, 1f));
        s.Power.Should().Be(30f); // power and model stay the file's
        s.Model.Should().Be(LightingModel.Phong);
    }

    [TestMethod]
    public void TeamNameNeedsNoUnderscore()
    {
        ModelRules.IsTeam("TEAMglow").Should().BeTrue();
        ModelRules.IsTeam("steam").Should().BeFalse();
    }

    static SpriteAnimation Flipbook(string auto, int count, double length, string field = "offset") =>
        new()
        {
            Name = "anim",
            Field = field,
            Count = count,
            Length = length,
            Method = "step",
            Auto = auto,
            Keyframes = System.Array.Empty<string[]>(),
        };

    [TestMethod]
    public void SquareFlipbookStepsThroughTheCellsAtItsFrameTime()
    {
        var a = ModelRules.Animation(Flipbook("square", 16, 4.0), 0, out var problem)!;
        problem.Should().BeNull();
        a.UvOffset(0.1).Should().Be(Vector2.Zero);
        a.UvOffset(0.3).Should().Be(new Vector2(0.25f, 0f)); // 0.25 s per frame
        a.UvOffset(1.1).Should().Be(new Vector2(0f, 0.25f)); // frame 4
    }

    [TestMethod]
    public void ColumnFlipbookStepsDownTheTexture()
    {
        var a = ModelRules.Animation(Flipbook("column", 4, 2.0), 0, out _)!;
        a.UvOffset(0.6).Should().Be(new Vector2(0f, 0.25f));
    }

    [TestMethod]
    public void RowFlipbookStepsAcrossTheTexture()
    {
        var a = ModelRules.Animation(Flipbook("row", 4, 2.0), 0, out _)!;
        a.UvOffset(1.1).Should().Be(new Vector2(0.5f, 0f));
    }

    [TestMethod]
    public void FlipbookLoops()
    {
        var a = ModelRules.Animation(Flipbook("column", 4, 2.0), 0, out _)!;
        a.UvOffset(2.1).Should().Be(a.UvOffset(0.1));
    }

    [TestMethod]
    public void FrameIsPickedOverTheLengthPlusAPad()
    {
        // tex4x4, the shield hit effect's flipbook: 16 frames in 0.5 s, picked over 0.55 s (0x576220, 0x5ccf24)
        var a = ModelRules.Animation(Flipbook("square", 16, 0.5), 0, out _)!;
        a.UvOffset(0.49).Should().Be(new Vector2(0.5f, 0.75f)); // frame 14 of 0..15
        a.UvOffset(0.38).Should().Be(new Vector2(0.75f, 0.5f)); // frame 11; 0.38 / 0.5 · 16 would be 12
        a.UvOffset(0.5).Should().Be(Vector2.Zero); // the time loops over the length
    }

    [TestMethod]
    public void TimeOffsetOfAReferenceShiftsThePhase()
    {
        var a = ModelRules.Animation(Flipbook("column", 4, 2.0), 0.5f, out _)!;
        a.UvOffset(0.1).Should().Be(new Vector2(0f, 0.25f));
    }

    [TestMethod]
    public void AnimationOfAnotherFieldIsReported()
    {
        ModelRules.Animation(Flipbook("column", 4, 2.0, "colour"), 0, out var problem).Should().BeNull();
        problem.Should().Contain("colour");
    }

    [TestMethod]
    public void AnimationWithACountOfZeroIsReportedWithoutDividing()
    {
        var table = SpriteTable.Read(
            "a.spr",
            n =>
                n == "a.spr"
                    ? "sprite_table\n@animation flip\noffset 0 1.0 step\n@auto=square\n@keyframes\n@reference=128\n"
                    : null
        );
        var anim = table.Animations["flip"];
        ModelRules.Animation(anim, 0, out var problem).Should().BeNull();
        problem.Should().Contain("'flip'");
        problem.Should().Contain("no frames");
    }

    [TestMethod]
    public void AnimationWithExplicitKeyframesIsReported()
    {
        ModelRules.Animation(Flipbook(null!, 4, 2.0), 0, out var problem).Should().BeNull();
        problem.Should().Contain("keyframes");
    }
}
