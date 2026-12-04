using System;
using System.IO;
using System.Text.RegularExpressions;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Assets;
using OpenArmada.Diagnostics;

namespace OpenArmada.Tests;

[TestClass]
public class ViewerLogTests
{
    [TestMethod]
    public void Category_selection_is_one_info_naming_the_category()
    {
        using var log = new CapturedLog();
        ViewerLog.CategorySelected("models");
        log.Lines.Count.Should().Be(1);
        log.Text.Should().Contain(" INFO browser: ");
        log.Text.Should().Contain("models");
    }

    [TestMethod]
    public void Asset_selection_is_one_info_naming_category_and_asset()
    {
        using var log = new CapturedLog();
        ViewerLog.AssetSelected("models", "Fente.sod");
        log.Lines.Count.Should().Be(1);
        log.Text.Should().Contain(" INFO browser: ");
        log.Text.Should().Contain("models");
        log.Text.Should().Contain("Fente.sod");
    }

    [TestMethod]
    public void Browser_failure_is_one_error()
    {
        using var log = new CapturedLog();
        ViewerLog.Failed("no install given");
        log.Text.Should().Contain(" ERROR browser: no install given");
        Log.ErrorCount.Should().Be(1);
    }

    [TestMethod]
    public void No_browser_failure_writes_nothing()
    {
        using var log = new CapturedLog();
        ViewerLog.Failed(null);
        log.Lines.Count.Should().Be(0);
    }

    [TestMethod]
    public void Failed_preview_is_one_error_with_asset_name_and_reason()
    {
        using var log = new CapturedLog();
        ViewerLog.Failed(AssetBrowser.FailureMessage("Wviracod", new InvalidDataException("bad magic")));
        log.Lines.Count.Should().Be(1);
        log.Text.Should().Contain(" ERROR browser: Wviracod: bad magic");
    }

    [TestMethod]
    public void Start_problems_are_one_warn_each()
    {
        using var log = new CapturedLog();
        ViewerLog.StartProblems(["first", "second"]);
        log.Lines.Count.Should().Be(2);
        log.Lines[0].Should().Contain(" WARN browser: first");
        log.Lines[1].Should().Contain(" WARN browser: second");
    }

    [TestMethod]
    public void Missing_preview_is_one_warn_naming_the_kind()
    {
        using var log = new CapturedLog();
        ViewerLog.NoPreview("sounds");
        log.Text.Should().Contain(" WARN browser: no preview for sounds");
        log.Lines.Count.Should().Be(1);
    }

    [TestMethod]
    public void Preview_notes_are_one_warn_each_with_the_asset_name()
    {
        using var log = new CapturedLog();
        ViewerLog.Notes("keys.odf", ["line 3 skipped", "line 9 skipped"]);
        log.Lines.Count.Should().Be(2);
        log.Lines[0].Should().Contain(" WARN browser: keys.odf: line 3 skipped");
        log.Lines[1].Should().Contain(" WARN browser: keys.odf: line 9 skipped");
    }

    [TestMethod]
    public void No_notes_write_nothing()
    {
        using var log = new CapturedLog();
        ViewerLog.Notes("keys.odf", []);
        log.Lines.Count.Should().Be(0);
    }

    [TestMethod]
    public void Texture_missing_from_the_install_is_one_warn_naming_texture_and_reason()
    {
        using var log = new CapturedLog();
        ViewerLog.TextureFailed(
            Area.Render,
            "missing01",
            new FileNotFoundException("'missing01.tga' is not in the install")
        );
        var line = log.Lines.Should().ContainSingle().Which;
        line.Should()
            .MatchRegex(
                new Regex(" WARN render: texture \"missing01\" missing: 'missing01.tga' is not in the install$")
            );
    }

    [TestMethod]
    public void Texture_that_cannot_be_read_is_one_error_naming_texture_and_reason()
    {
        using var log = new CapturedLog();
        ViewerLog.TextureFailed(Area.Combat, "corrupt01", new InvalidDataException("bad magic"));
        var line = log.Lines.Should().ContainSingle().Which;
        line.Should().MatchRegex(new Regex(" ERROR combat: texture \"corrupt01\" cannot be read: bad magic$"));
    }

    [TestMethod]
    public void Team_color_findings_log_at_their_level_naming_the_first_model()
    {
        using var log = new CapturedLog();
        ViewerLog.TeamColorFindings(
            "a.sod",
            [(Level.Error, "teamcolor.odf cannot be read: every team color is black: bad data"), (Level.Warn, "x")]
        );
        log.Lines.Count.Should().Be(2);
        log.Lines[0]
            .Should()
            .EndWith(" ERROR browser: a.sod: teamcolor.odf cannot be read: every team color is black: bad data");
        log.Lines[1].Should().EndWith(" WARN browser: a.sod: x");
    }

    [TestMethod]
    public void An_info_team_color_finding_logs_at_info()
    {
        using var log = new CapturedLog();
        ViewerLog.TeamColorFindings("a.sod", [(Level.Info, "x")]);
        log.Lines.Should().ContainSingle().Which.Should().EndWith(" INFO browser: a.sod: x");
    }

    [TestMethod]
    public void No_team_color_findings_write_no_entry_and_leave_the_first_logging_to_a_later_model()
    {
        using var log = new CapturedLog();
        ViewerLog.TeamColorFindings("clean.sod", []);
        log.Lines.Should().BeEmpty();
        ViewerLog.TeamColorFindings("a.sod", [(Level.Warn, "x"), (Level.Warn, "y")]);
        ViewerLog.TeamColorFindings("b.sod", [(Level.Warn, "x"), (Level.Warn, "y")]);
        log.Lines.Count.Should().Be(3);
        log.Lines[2]
            .Should()
            .EndWith(
                " INFO browser: b.sod: team colors: 2 findings about teamcolor.odf (see their first entries above)"
            );
    }

    [TestMethod]
    public void A_new_run_logs_the_team_color_findings_again()
    {
        using (new CapturedLog())
        {
            ViewerLog.TeamColorFindings("a.sod", [(Level.Warn, "x")]);
        }

        using var log = new CapturedLog();
        ViewerLog.TeamColorFindings("a.sod", [(Level.Warn, "x")]);
        log.Lines.Should().ContainSingle().Which.Should().EndWith(" WARN browser: a.sod: x");
    }

    [TestMethod]
    public void Texture_that_failed_is_one_entry_per_run_whichever_view_loads_it()
    {
        using var log = new CapturedLog();
        ViewerLog.TextureFailed(Area.Render, "twice01", new InvalidDataException("bad magic"));
        ViewerLog.TextureFailed(Area.Combat, "TWICE01", new InvalidDataException("bad magic"));
        log.Lines.Should().ContainSingle();
    }

    [TestMethod]
    public void Later_asset_using_a_failed_texture_is_one_info_naming_asset_and_texture()
    {
        using var log = new CapturedLog();
        ViewerLog.TextureFailed(Area.Render, "shared01", new InvalidDataException("bad magic"), "a.sod");
        ViewerLog.TextureFailed(Area.Render, "SHARED01", new InvalidDataException("bad magic"), "b.sod");
        log.Lines.Count.Should().Be(2);
        log.Lines[1]
            .Should()
            .MatchRegex(
                new Regex(" INFO render: b.sod: texture \"SHARED01\" did not load \\(see its first entry above\\)$")
            );
    }

    [TestMethod]
    public void Same_asset_using_a_failed_texture_again_writes_nothing()
    {
        using var log = new CapturedLog();
        ViewerLog.TextureFailed(Area.Render, "shared02", new InvalidDataException("bad magic"), "a.sod");
        ViewerLog.TextureFailed(Area.Render, "shared02", new InvalidDataException("bad magic"), "b.sod");
        ViewerLog.TextureFailed(Area.Render, "shared02", new InvalidDataException("bad magic"), "B.SOD");
        ViewerLog.TextureFailed(Area.Render, "shared02", new InvalidDataException("bad magic"), "a.sod");
        log.Lines.Count.Should().Be(2);
    }

    [TestMethod]
    public void Later_asset_using_a_failed_texture_adds_no_error()
    {
        using var log = new CapturedLog();
        ViewerLog.TextureFailed(Area.Render, "shared03", new InvalidDataException("bad magic"), "a.sod");
        ViewerLog.TextureFailed(Area.Render, "shared03", new InvalidDataException("bad magic"), "b.sod");
        Log.ErrorCount.Should().Be(1);
    }

    [TestMethod]
    public void Texture_failure_with_an_asset_names_the_asset()
    {
        using var log = new CapturedLog();
        ViewerLog.TextureFailed(Area.Browser, "missing02", new FileNotFoundException("not in the install"), "x.spr");
        var line = log.Lines.Should().ContainSingle().Which;
        line.Should().MatchRegex(new Regex(" WARN browser: x.spr: texture \"missing02\" missing: not in the install$"));
    }

    [TestMethod]
    public void Asset_using_a_texture_that_failed_without_an_asset_is_one_info_pointing_back()
    {
        using var log = new CapturedLog();
        ViewerLog.TextureFailed(Area.Render, "mixed01", new InvalidDataException("bad magic"));
        ViewerLog.TextureFailed(Area.Browser, "mixed01", new InvalidDataException("bad magic"), "a.spr");
        log.Lines.Count.Should().Be(2);
        log.Lines[1]
            .Should()
            .MatchRegex(
                new Regex(" INFO browser: a.spr: texture \"mixed01\" did not load \\(see its first entry above\\)$")
            );
    }

    [TestMethod]
    public void Asset_less_load_after_an_asset_failure_writes_nothing()
    {
        using var log = new CapturedLog();
        ViewerLog.TextureFailed(Area.Render, "mixed02", new InvalidDataException("bad magic"), "a.sod");
        ViewerLog.TextureFailed(Area.Render, "mixed02", new InvalidDataException("bad magic"));
        log.Lines.Should().ContainSingle();
    }

    [TestMethod]
    public void Texture_logged_in_one_captured_log_is_logged_again_in_the_next()
    {
        using (new CapturedLog())
        {
            ViewerLog.TextureFailed(Area.Render, "again01", new InvalidDataException("bad magic"));
        }

        using var log = new CapturedLog();
        ViewerLog.TextureFailed(Area.Render, "again01", new InvalidDataException("bad magic"));
        log.Lines.Should().ContainSingle();
    }

    [TestMethod]
    public void Saved_screenshot_is_one_info_with_the_absolute_path()
    {
        using var log = new CapturedLog();
        ViewerLog.Screenshot(Area.Browser, "out.png", null);
        log.Lines.Count.Should().Be(1);
        log.Text.Should().Contain(" INFO browser: ");
        log.Text.Should().Contain(Log.Quote(Path.GetFullPath("out.png")));
    }

    [TestMethod]
    public void A_viewport_with_no_image_is_a_failed_capture_naming_the_cause()
    {
        ViewerLog.CaptureFailure(false, null).Should().Contain("no viewport image");
    }

    [TestMethod]
    public void A_captured_image_fails_only_with_the_save_error()
    {
        ViewerLog.CaptureFailure(true, null).Should().BeNull();
        ViewerLog.CaptureFailure(true, "Cannot open file").Should().Be("Cannot open file");
    }

    [TestMethod]
    public void Failed_screenshot_is_one_error_with_path_and_reason()
    {
        using var log = new CapturedLog();
        ViewerLog.Screenshot(Area.Browser, "out.png", "Cannot open file");
        log.Lines.Count.Should().Be(1);
        log.Text.Should().Contain(" ERROR browser: ");
        log.Text.Should().Contain(Log.Quote(Path.GetFullPath("out.png")));
        log.Text.Should().Contain("Cannot open file");
    }
}
