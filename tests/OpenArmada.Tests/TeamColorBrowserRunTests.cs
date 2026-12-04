using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace OpenArmada.Tests;

// The asset browser, run headless on the user's install with a compressed teamcolor.odf layered over it: the install's
// entries are linked into a temp folder, and its addon folder gains an archive whose teamcolor.odf member is
// compressed, which the reader does not support. The model preview opens with every team color black and reports the
// file once. The integration command runs this class; the unit test commands skip it.
[TestCategory(Needs.Install)]
[TestCategory(Needs.Godot)]
[OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
[TestClass]
public class TeamColorBrowserRunTests
{
    const string Model = "Fente";

    readonly TempInstall temp = new();

    [TestCleanup]
    public void CleanUp() => temp.CleanUp();

    [TestMethod]
    public void AModelPreviewOpensOnACompressedTeamColorFile()
    {
        var armada = Environment.GetEnvironmentVariable("ARMADA_DIR");
        if (string.IsNullOrEmpty(armada) || !Directory.Exists(armada))
            Assert.Inconclusive("set ARMADA_DIR to an Armada install");

        var godot = Environment.GetEnvironmentVariable("PLAY_RUN_GODOT") ?? "godot-mono";
        if (Run(godot, ["--version"], 30_000).Status != 0)
            Assert.Inconclusive($"cannot run {godot}; run the integration tests through mise run test:integration");

        var install = Layered(armada);
        var build = Run("dotnet", ["build", "OpenArmada.csproj"], 600_000);
        build.Status.Should().Be(0, $"dotnet build failed:\n{build.Output}");

        var shot = Path.Combine(temp.MakeDir(), "shot.png");
        var (_, output) = Run(
            godot,
            ["--headless", "--path", ".", "--", "--game", install, "--model", Model, "--screenshot", shot],
            300_000
        );
        var lines = output.Split('\n');

        lines
            .Where(l => l.Contains($"ERROR browser: {Model}.sod:", StringComparison.OrdinalIgnoreCase))
            .Should()
            .BeEmpty($"the model preview failed:\n{output}");
        lines
            .Where(l => l.Contains(" WARN ") && l.Contains("teamcolor.odf"))
            .Should()
            .ContainSingle($"one WARN names teamcolor.odf:\n{output}");
    }

    // A temp install that links every entry of `armada` but its addon folder, which it copies as links and extends
    // with an archive holding a compressed teamcolor.odf.
    string Layered(string armada)
    {
        var root = temp.MakeDir();
        foreach (var entry in Directory.EnumerateFileSystemEntries(armada))
        {
            var name = Path.GetFileName(entry);
            if (!name.Equals("addon", StringComparison.OrdinalIgnoreCase))
            {
                File.CreateSymbolicLink(Path.Combine(root, name), entry);
            }
        }

        var addon = Directory.CreateDirectory(Path.Combine(root, "addon")).FullName;
        var source = Directory
            .EnumerateDirectories(armada)
            .FirstOrDefault(d => Path.GetFileName(d).Equals("addon", StringComparison.OrdinalIgnoreCase));
        if (source != null)
        {
            foreach (var entry in Directory.EnumerateFileSystemEntries(source))
            {
                Path.GetFileName(entry)
                    .Equals("teamcolor.odf", StringComparison.OrdinalIgnoreCase)
                    .Should()
                    .BeFalse("a loose addon teamcolor.odf would win over the compressed archive member");
                File.CreateSymbolicLink(Path.Combine(addon, Path.GetFileName(entry)), entry);
            }
        }

        File.WriteAllBytes(
            Path.Combine(addon, "zzteam.zfs"),
            ZfsBuilder.Build(0, ZfsBuilder.M("teamcolor.odf", "red = 1 0 0\n", 2))
        );

        return root;
    }

    static (int Status, string Output) Run(string file, string[] args, int timeout)
    {
        var info = new ProcessStartInfo(file)
        {
            WorkingDirectory = CheckedInPlayTests.Root(),
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var arg in args)
            info.ArgumentList.Add(arg);

        Process process;
        try
        {
            process = Process.Start(info)!;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return (-1, $"{file} not found");
        }

        using (process)
        {
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(timeout))
            {
                process.Kill(true);
                Assert.Fail($"{file} {string.Join(' ', args)} did not exit within {timeout / 1000} s");
            }

            return (process.ExitCode, stdout.Result + stderr.Result);
        }
    }
}
