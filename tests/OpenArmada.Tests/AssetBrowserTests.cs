using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Assets;
using OpenArmada.Diagnostics;

namespace OpenArmada.Tests;

[TestClass]
public class AssetBrowserTests
{
    sealed class FakeKind(string name, params string[] assets) : AssetKind
    {
        public override string Name => name;

        public override IEnumerable<string> Enumerate(GameFileSystem f) => assets;

        public override object Load(GameFileSystem f, string n) => n;
    }

    sealed class CountingKind(string name, params string[] assets) : AssetKind
    {
        public int Listings { get; private set; }

        public override string Name => name;

        public override IEnumerable<string> Enumerate(GameFileSystem f)
        {
            Listings++;
            return assets;
        }

        public override object Load(GameFileSystem f, string n) => n;
    }

    sealed class ThrowingKind : AssetKind
    {
        public override string Name => "broken";

        public override IEnumerable<string> Enumerate(GameFileSystem f) => throw new IOException("disk gone");

        public override object Load(GameFileSystem f, string n) => n;
    }

    readonly TempInstall temp = new();

    [TestCleanup]
    public void CleanUp() => temp.CleanUp();

    AssetBrowser Open(params AssetKind[] kinds) => AssetBrowser.Open(temp.MakeInstall(), kinds);

    [TestMethod]
    public void No_install_path_names_what_is_missing()
    {
        var b = AssetBrowser.Open(null, new[] { new FakeKind("models") });
        b.Problem.Should().Contain("--game");
        b.Problem.Should().Contain("ARMADA_DIR");
        b.Kinds.Count.Should().Be(0);
    }

    [TestMethod]
    public void Folder_without_install_names_what_is_missing()
    {
        var b = AssetBrowser.Open(temp.MakeDir(), new[] { new FakeKind("models") });
        b.Problem.Should().Contain("SOD");
    }

    [TestMethod]
    public void Install_lists_every_kind_and_selects_the_first()
    {
        var b = Open(new FakeKind("textures", "a"), new FakeKind("models", "m"));
        b.Problem.Should().BeNull();
        b.Kinds.Select(k => k.Name).ToArray().Should().Equal(new[] { "models", "textures" });
        b.Kind!.Name.Should().Be("models");
    }

    [TestMethod]
    public void Assets_are_sorted_without_regard_to_case()
    {
        var b = Open(new FakeKind("models", "b", "C", "a"));
        b.Assets.ToArray().Should().Equal(new[] { "a", "b", "C" });
    }

    [TestMethod]
    public void Kind_with_no_assets_is_an_empty_list_not_an_error()
    {
        var b = Open(new FakeKind("models"));
        b.Assets.Count.Should().Be(0);
        b.Problem.Should().BeNull();
    }

    [TestMethod]
    public void Kind_that_cannot_list_is_empty_and_reports_why()
    {
        var b = Open(new ThrowingKind());
        b.Assets.Count.Should().Be(0);
        b.Notice.Should().Contain("disk gone");
    }

    [TestMethod]
    public void Selecting_another_kind_changes_the_assets()
    {
        var b = Open(new FakeKind("models", "m"), new FakeKind("textures", "t"));
        b.SelectKind(1);
        b.Kind!.Name.Should().Be("textures");
        b.Assets.ToArray().Should().Equal(new[] { "t" });
    }

    [TestMethod]
    public void SelectModel_selects_the_models_kind_even_when_another_kind_sorts_first()
    {
        var b = Open(new FakeKind("audio", "fente.wav"), new FakeKind("models", "Fente.sod", "Other.sod"));
        b.Kind!.Name.Should().Be("audio");
        b.SelectModel("fente").Should().Be(0);
        b.Kind!.Name.Should().Be("models");
        b.Assets[0].Should().Be("Fente.sod");
    }

    [TestMethod]
    public void SelectModel_matches_with_or_without_extension_in_any_case()
    {
        var b = Open(new FakeKind("models", "Fente.sod", "Other.sod"));
        b.SelectModel("OTHER.sod").Should().Be(1);
        b.SelectModel("other").Should().Be(1);
    }

    [TestMethod]
    public void SelectModel_returns_minus_one_when_the_model_or_the_kind_is_absent()
    {
        Open(new FakeKind("models", "Fente.sod")).SelectModel("nope").Should().Be(-1);
        Open(new FakeKind("audio", "a")).SelectModel("a").Should().Be(-1);
    }

    // A preview that returns the asset's name as its view, writing `entry` to the log first when given.
    static AssetBrowser.CreatePreview Previewing(string? entry = null) =>
        (files, kind, name) =>
        {
            if (entry != null)
            {
                OpenArmada.Diagnostics.Log.Info(OpenArmada.Diagnostics.Area.Browser, entry);
            }

            return new Preview { View = name };
        };

    AssetBrowser OpenWith(IReadOnlyDictionary<string, AssetBrowser.CreatePreview> previews, params AssetKind[] kinds) =>
        AssetBrowser.Open(temp.MakeInstall(), kinds, previews);

    // The text of each captured line after its time stamp.
    static string[] Entries(CapturedLog log) => log.Lines.Select(l => l[(l.IndexOf(' ') + 1)..]).ToArray();

    [TestMethod]
    public void Showing_a_category_and_an_asset_logs_both_before_the_preview_entries()
    {
        var b = OpenWith(
            new Dictionary<string, AssetBrowser.CreatePreview>
            {
                ["models"] = Previewing(),
                ["textures"] = Previewing("preview built"),
            },
            new FakeKind("models", "m"),
            new FakeKind("textures", "a", "b")
        );
        using var log = new CapturedLog();

        var kind = b.ShowKind(1);
        var asset = b.ShowAsset(1);

        Entries(log)
            .Should()
            .Equal(
                new[]
                {
                    "INFO browser: category selected: textures",
                    "INFO browser: asset selected: a (category textures)",
                    "INFO browser: preview built",
                    "INFO browser: asset selected: b (category textures)",
                    "INFO browser: preview built",
                }
            );
        kind.Preview.Should().Be("a");
        kind.Asset.Should().Be(0);
        asset.Preview.Should().Be("b");
        asset.Text.Should().Be("");
    }

    [TestMethod]
    public void Showing_an_asset_with_no_kind_selected_is_out_of_range_and_logs_no_selection()
    {
        var b = OpenWith(new Dictionary<string, AssetBrowser.CreatePreview>());
        using var log = new CapturedLog();

        b.Kind.Should().BeNull();
        FluentActions.Invoking(() => b.ShowAsset(0)).Should().ThrowExactly<ArgumentOutOfRangeException>();
        log.Lines.Count.Should().Be(0);
    }

    [TestMethod]
    public void Showing_an_asset_outside_the_selected_kind_is_out_of_range()
    {
        var b = OpenWith(new Dictionary<string, AssetBrowser.CreatePreview>(), new FakeKind("models", "a", "b"));
        b.ShowKind(0);

        FluentActions.Invoking(() => b.ShowAsset(-1)).Should().ThrowExactly<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => b.ShowAsset(2)).Should().ThrowExactly<ArgumentOutOfRangeException>();
    }

    [TestMethod]
    public void Each_note_of_a_shown_asset_is_one_warn_after_its_info_on_every_showing()
    {
        var b = OpenWith(
            new Dictionary<string, AssetBrowser.CreatePreview>
            {
                ["models"] = (files, kind, name) =>
                    new Preview { View = name, Notes = name == "a" ? ["line 3 skipped", "line 9 skipped"] : [] },
            },
            new FakeKind("models", "a", "b")
        );
        using var log = new CapturedLog();

        b.ShowAsset(0);
        b.ShowAsset(0);
        b.ShowAsset(1);

        var showing = new[]
        {
            "INFO browser: asset selected: a (category models)",
            "WARN browser: a: line 3 skipped",
            "WARN browser: a: line 9 skipped",
        };
        Entries(log)
            .Should()
            .Equal(showing.Concat(showing).Append("INFO browser: asset selected: b (category models)").ToArray());
    }

    [TestMethod]
    public void Each_failure_of_a_shown_asset_is_one_error_before_its_notes_on_every_showing()
    {
        var b = OpenWith(
            new Dictionary<string, AssetBrowser.CreatePreview>
            {
                ["definitions"] = (files, kind, name) =>
                    new Preview
                    {
                        View = name,
                        Failures = ["problem: include cycle"],
                        Notes = ["note: line 3 skipped"],
                    },
            },
            new FakeKind("definitions", "c.odf")
        );
        using var log = new CapturedLog();

        b.ShowAsset(0);
        b.ShowAsset(0);

        var showing = new[]
        {
            "INFO browser: asset selected: c.odf (category definitions)",
            "ERROR browser: c.odf: problem: include cycle",
            "WARN browser: c.odf: note: line 3 skipped",
        };
        Entries(log).Should().Equal(showing.Concat(showing).ToArray());
    }

    [TestMethod]
    public void Team_color_findings_are_logged_once_per_run_at_the_first_built_preview_and_an_info_for_each_later_model()
    {
        var finding = "teamcolor.odf cannot be read: every team color is black: compressed archive entry";
        var b = OpenWith(
            new Dictionary<string, AssetBrowser.CreatePreview>
            {
                ["models"] = (files, kind, name) =>
                    name == "bad.sod"
                        ? throw new NotSupportedException("bad magic")
                        : new Preview
                        {
                            View = name,
                            Notes = ["a note"],
                            TeamColorFindings = [(Level.Warn, finding)],
                        },
            },
            new FakeKind("models", "bad.sod", "a.sod", "b.sod")
        );
        using var log = new CapturedLog();

        b.Assets.Should().Equal("a.sod", "b.sod", "bad.sod");

        b.ShowAsset(2);
        b.ShowAsset(0);
        b.ShowAsset(1);
        b.ShowAsset(0);
        b.ShowAsset(1);

        Entries(log)
            .Should()
            .Equal(
                "INFO browser: asset selected: bad.sod (category models)",
                "ERROR browser: bad.sod: bad magic",
                "INFO browser: asset selected: a.sod (category models)",
                "WARN browser: a.sod: a note",
                $"WARN browser: a.sod: {finding}",
                "INFO browser: asset selected: b.sod (category models)",
                "WARN browser: b.sod: a note",
                "INFO browser: b.sod: team colors: 1 finding about teamcolor.odf (see its first entry above)",
                "INFO browser: asset selected: a.sod (category models)",
                "WARN browser: a.sod: a note",
                "INFO browser: asset selected: b.sod (category models)",
                "WARN browser: b.sod: a note"
            );
    }

    [TestMethod]
    public void Start_without_model_logs_only_the_first_category_and_its_first_asset()
    {
        var b = OpenWith(
            new Dictionary<string, AssetBrowser.CreatePreview> { ["audio"] = Previewing() },
            new FakeKind("audio", "x.wav", "y.wav"),
            new FakeKind("models", "Fente.sod")
        );
        using var log = new CapturedLog();

        var pane = b.Start(null);

        Entries(log)
            .Should()
            .Equal(
                new[]
                {
                    "INFO browser: category selected: audio",
                    "INFO browser: asset selected: x.wav (category audio)",
                }
            );
        pane.Preview.Should().Be("x.wav");
    }

    [TestMethod]
    public void Open_and_start_list_the_first_kind_once()
    {
        var audio = new CountingKind("audio", "x.wav");
        var b = Open(audio, new FakeKind("models", "Fente.sod"));

        b.Start(null);

        audio.Listings.Should().Be(1);
    }

    [TestMethod]
    public void Open_and_start_with_model_list_the_models_kind_once()
    {
        var models = new CountingKind("models", "Fente.sod");
        var b = Open(new FakeKind("audio", "x.wav"), models);

        b.Start("Fente");

        models.Listings.Should().Be(1);
    }

    [TestMethod]
    public void Open_and_start_with_model_list_the_models_kind_once_when_it_is_the_first_kind()
    {
        var models = new CountingKind("models", "Fente.sod");
        var b = Open(models, new FakeKind("sounds", "x.wav"));

        b.Start("Fente");

        models.Listings.Should().Be(1);
    }

    [TestMethod]
    public void Start_with_model_logs_only_the_models_category_and_that_model()
    {
        var b = OpenWith(
            new Dictionary<string, AssetBrowser.CreatePreview> { ["models"] = Previewing() },
            new FakeKind("audio", "x.wav"),
            new FakeKind("models", "Fente.sod", "Other.sod")
        );
        using var log = new CapturedLog();

        var pane = b.Start("other");

        Entries(log)
            .Should()
            .Equal(
                new[]
                {
                    "INFO browser: category selected: models",
                    "INFO browser: asset selected: Other.sod (category models)",
                }
            );
        b.Kind!.Name.Should().Be("models");
        pane.Asset.Should().Be(1);
        pane.Preview.Should().Be("Other.sod");
    }

    [TestMethod]
    public void Failing_preview_is_one_error_and_the_next_selection_previews_normally()
    {
        var b = OpenWith(
            new Dictionary<string, AssetBrowser.CreatePreview>
            {
                ["models"] = (files, kind, name) =>
                    name == "bad.sod"
                        ? throw new NotSupportedException("bad magic")
                        : new Preview { View = name, Notes = ["a note"] },
            },
            new FakeKind("models", "bad.sod", "good.sod")
        );
        b.Start(null);
        using var log = new CapturedLog();

        var failed = b.ShowAsset(0);
        var next = b.ShowAsset(1);

        Entries(log)
            .Should()
            .Equal(
                new[]
                {
                    "INFO browser: asset selected: bad.sod (category models)",
                    "ERROR browser: bad.sod: bad magic",
                    "INFO browser: asset selected: good.sod (category models)",
                    "WARN browser: good.sod: a note",
                }
            );
        failed.Text.Should().Be("bad.sod: bad magic");
        failed.Preview.Should().BeNull();
        next.Preview.Should().Be("good.sod");
    }

    [TestMethod]
    public void Preview_whose_view_the_browser_cannot_show_is_one_error_and_the_pane_says_why()
    {
        var b = OpenWith(
            new Dictionary<string, AssetBrowser.CreatePreview>
            {
                ["models"] = AssetBrowser.Showing<string>(
                    (files, kind, name) => new Preview { View = 42, Notes = ["a note"] }
                ),
            },
            new FakeKind("models", "m")
        );
        using var log = new CapturedLog();

        var pane = b.ShowAsset(0);

        Entries(log)
            .Should()
            .Equal(
                new[]
                {
                    "INFO browser: asset selected: m (category models)",
                    "ERROR browser: m: the preview built a Int32 view, which the browser cannot show",
                }
            );
        pane.Text.Should().Be("m: the preview built a Int32 view, which the browser cannot show");
        pane.Preview.Should().BeNull();
    }

    [TestMethod]
    public void Preview_whose_view_the_browser_can_show_passes_through()
    {
        var created = new Preview { View = "view", Notes = ["a note"] };

        var shown = AssetBrowser.Showing<string>((files, kind, name) => created)(null!, new FakeKind("models"), "m");

        shown.Should().BeSameAs(created);
    }

    [TestMethod]
    public void Kind_without_preview_is_one_warn_on_each_showing()
    {
        var b = OpenWith(new Dictionary<string, AssetBrowser.CreatePreview>(), new FakeKind("sounds", "a", "b"));
        using var log = new CapturedLog();

        var first = b.ShowAsset(0);
        var again = b.ShowAsset(0);

        Entries(log).Count(e => e == "WARN browser: no preview for sounds").Should().Be(2, log.Text);
        first.Text.Should().Be("no preview for sounds");
        again.Text.Should().Be("no preview for sounds");
    }

    [TestMethod]
    public void Browser_without_install_is_one_error_and_nothing_else()
    {
        var b = AssetBrowser.Open(null, new[] { new FakeKind("models", "m") });
        using var log = new CapturedLog();

        var pane = b.Start("m");

        var entry = Entries(log).Should().ContainSingle().Which;
        entry.Should().Be($"ERROR browser: {b.Problem}");
        pane.Text.Should().Be(b.Problem);
    }

    [TestMethod]
    public void Browser_whose_install_cannot_be_opened_is_one_error_and_nothing_else()
    {
        var b = AssetBrowser.Open(temp.MakeDir(), new[] { new FakeKind("models", "m") });
        using var log = new CapturedLog();

        var pane = b.Start("m");

        var entry = Entries(log).Should().ContainSingle().Which;
        entry.Should().Be($"ERROR browser: {b.Problem}");
        pane.Text.Should().Be(b.Problem);
    }

    [TestMethod]
    public void Kind_whose_listing_fails_is_one_error_when_shown()
    {
        var b = OpenWith(new Dictionary<string, AssetBrowser.CreatePreview>(), new ThrowingKind());
        using var log = new CapturedLog();

        var pane = b.ShowKind(0);

        Entries(log)
            .Should()
            .Equal(new[] { "INFO browser: category selected: broken", "ERROR browser: cannot list broken: disk gone" });
        pane.Text.Should().Be("cannot list broken: disk gone");
        pane.Asset.Should().Be(-1);
    }

    [TestMethod]
    public void Empty_kind_writes_no_warn_or_error_and_says_so()
    {
        var b = OpenWith(new Dictionary<string, AssetBrowser.CreatePreview>(), new FakeKind("models"));
        using var log = new CapturedLog();

        var pane = b.ShowKind(0);

        Entries(log).Should().Equal(new[] { "INFO browser: category selected: models" });
        pane.Text.Should().Be("no models in this install");
    }

    [TestMethod]
    public void Failure_message_names_asset_and_reason()
    {
        AssetBrowser
            .FailureMessage("Wviracod", new InvalidDataException("bad magic"))
            .Should()
            .Be("Wviracod: bad magic");
    }
}
