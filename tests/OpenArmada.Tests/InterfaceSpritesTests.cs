using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Assets;

namespace OpenArmada.Tests;

[TestClass]
public class InterfaceSpritesTests
{
    const string Head = "sprite_table\n";

    readonly TempInstall temp = new();

    [TestCleanup]
    public void CleanUp() => temp.CleanUp();

    GameFileSystem Install(params (string Path, string Content)[] files) => new(temp.MakeInstall(files));

    [TestMethod]
    public void Unreadable_global_table_is_one_error_naming_the_table_and_the_reason()
    {
        var files = Install(("Sprites/gui_global.spr", "not a table\n"));
        using var log = new CapturedLog();

        var found = InterfaceSprites.Of(files, "gui_fed.cfg");

        var line = log.Lines.Should().ContainSingle().Which;
        line.Should()
            .MatchRegex(
                new Regex(
                    " ERROR browser: gui_fed.cfg: sprite table \"Sprites/gui_global.spr\" cannot be read: .*sprite_table"
                )
            );
        found.FailedTables.ToArray().Should().Equal(new[] { "Sprites/gui_global.spr" });
    }

    [TestMethod]
    public void Table_whose_include_is_not_found_is_one_error_and_the_tables_that_load_still_resolve()
    {
        var files = Install(
            ("Sprites/gui_fed.spr", Head + "@include gone.spr\n"),
            ("Sprites/gui_global.spr", Head + "ok t 0 0 1 1\n")
        );
        using var log = new CapturedLog();

        var found = InterfaceSprites.Of(files, "gui_fed.cfg");

        var line = log.Lines.Should().ContainSingle().Which;
        line.Should()
            .MatchRegex(
                new Regex(
                    " ERROR browser: gui_fed.cfg: sprite table \"Sprites/gui_fed.spr\" cannot be read: .*gone.spr"
                )
            );
        found.Sprites.Keys.ToArray().Should().Equal(new[] { "ok" });
    }

    [TestMethod, System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public void Table_that_cannot_be_opened_is_one_error_and_the_tables_that_load_still_resolve()
    {
        if (OperatingSystem.IsWindows())
            Assert.Inconclusive("file modes are a Unix feature");
        var root = temp.MakeInstall(
            ("Sprites/gui_fed.spr", Head + "a t 0 0 1 1\n"),
            ("Sprites/gui_global.spr", Head + "ok t 0 0 1 1\n")
        );
        var locked = Path.Combine(root, "Sprites", "gui_fed.spr");
        File.SetUnixFileMode(locked, UnixFileMode.None);
        try
        {
            // Root reads a file whatever its mode (container CI), so the fault cannot be staged there.
            try
            {
                File.ReadAllBytes(locked);
                Assert.Inconclusive("the file stays readable (running as root)");
            }
            catch (UnauthorizedAccessException) { }

            using var log = new CapturedLog();

            var found = InterfaceSprites.Of(new GameFileSystem(root), "gui_fed.cfg");

            var line = log.Lines.Should().ContainSingle().Which;
            line.Should()
                .MatchRegex(
                    new Regex(" ERROR browser: gui_fed.cfg: sprite table \"Sprites/gui_fed.spr\" cannot be read: .+")
                );
            found.Sprites.Keys.ToArray().Should().Equal(new[] { "ok" });
        }
        finally
        {
            File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    [TestMethod]
    public void Later_configuration_needing_a_failed_table_is_one_info_pointing_back_and_a_repeat_writes_nothing()
    {
        var files = Install(("Sprites/gui_global.spr", "not a table\n"));
        using var log = new CapturedLog();

        InterfaceSprites.Of(files, "gui_fed.cfg");
        InterfaceSprites.Of(files, "gui_kling.cfg");
        InterfaceSprites.Of(files, "gui_fed.cfg");
        InterfaceSprites.Of(files, "gui_kling.cfg");

        log.Lines.Count.Should().Be(2, log.Text);
        log.Lines[0].Should().Contain(" ERROR browser: gui_fed.cfg: ");
        log.Lines[1]
            .Should()
            .MatchRegex(
                new Regex(
                    " INFO browser: gui_kling.cfg: sprite table \"Sprites/gui_global.spr\" did not load \\(see its first entry above\\)$"
                )
            );
    }

    [TestMethod]
    public void Race_with_no_table_and_tables_that_load_write_nothing_and_resolve_by_stem_prefix()
    {
        var files = Install(
            ("Sprites/gui_federation.spr", Head + "fed t 0 0 1 1\n"),
            ("Sprites/gui_global.spr", Head + "shared t 0 0 1 1\n"),
            ("Sprites/gui_klingon.spr", Head + "kling t 0 0 1 1\n")
        );
        using var log = new CapturedLog();

        var fed = InterfaceSprites.Of(files, "gui_fed.cfg");
        var none = InterfaceSprites.Of(files, "gui_rom.cfg");

        log.Lines.Count.Should().Be(0, log.Text);
        fed.Sprites.Keys.ToArray().Should().BeEquivalentTo(new[] { "fed", "shared" });
        none.Sprites.Keys.ToArray().Should().Equal(new[] { "shared" });
        (fed.FailedTables.Count + none.FailedTables.Count).Should().Be(0);
    }

    [TestMethod]
    public void Repeated_sprite_name_resolves_to_the_first_table_in_listing_order()
    {
        var files = Install(
            ("Sprites/gui_fed_a.spr", Head + "same ta 0 0 1 1\n"),
            ("Sprites/gui_fed_b.spr", Head + "SAME tb 0 0 1 1\n")
        );
        var first = new SpriteTableKind().Enumerate(files).First();

        var found = InterfaceSprites.Of(files, "gui_fed.cfg");

        found.Sprites["same"].Texture.Should().Be(first.EndsWith("_a.spr") ? "ta" : "tb");
    }

    [TestMethod]
    public void Each_captured_log_sees_the_failed_table_error()
    {
        for (var run = 0; run < 2; run++)
        {
            var files = Install(("Sprites/gui_global.spr", "not a table\n"));
            using var log = new CapturedLog();

            InterfaceSprites.Of(files, "gui_fed.cfg");

            log.Lines.Should().ContainSingle().Which.Should().Contain(" ERROR browser: ");
        }
    }
}
