using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace OpenArmada.Tests;

// tools/play-run.sh runs in a throwaway git repository against a fake Godot set through PLAY_RUN_GODOT and a
// fake dotnet set through PLAY_RUN_DOTNET. The fake Godot counts its calls, keeps each call's arguments, writes a
// dump, two named shots, numbered frames, a WAV and log lines, and exits with FAKE_STATUS after FAKE_SLEEP seconds
// and once the file FAKE_HOLD names, where set, is gone.
// A call with --minimized (the repro check's hidden run) exits with FAKE_HIDDEN_STATUS where set, and with
// FAKE_HIDDEN_SHOT, FAKE_HIDDEN_FRAME, and FAKE_NEVER_HIDDEN writes another shot, one more frame, and the
// never-hidden line. The fake dotnet exits with FAKE_BUILD_STATUS. Both append their name and arguments to the
// order file.
// tools/play-run.sh is a POSIX shell script.
[TestClass]
[OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public class PlayRunTests
{
    const string Armada = "/games/Star Trek - Armada";

    const string FakeGodot = """
        #!/bin/sh
        if [ "$1" = --version ]; then
          [ "${FAKE_VERSION_FAIL:-}" = 1 ] && exit 1
          echo "${FAKE_VERSION:-4.5.stable.mono}"
          exit 0
        fi
        echo call >> "$FAKE_DIR/calls"
        echo godot >> "$FAKE_DIR/order"
        printf '%s\n' "$@" > "$FAKE_DIR/args"
        printf '%s\n' "$@" > "$FAKE_DIR/args-$(wc -l < "$FAKE_DIR/calls" | tr -d ' ')"
        prev=
        hidden=
        for a; do
          [ "$prev" = --write-movie ] && out=$(dirname "$a")
          [ "$a" = --minimized ] && hidden=1
          prev=$a
        done
        sleep "${FAKE_SLEEP:-0}"
        while [ -n "${FAKE_HOLD:-}" ] && [ -e "$FAKE_HOLD" ]; do
          sleep 0.05
        done
        echo "state ${FAKE_MARK:-1}" > "$out/end.txt"
        echo shot > "$out/hull.png"
        echo shot > "$out/42.png"
        echo frame > "$out/frame00000000.png"
        echo frame > "$out/frame00000001.png"
        echo wav > "$out/frame.wav"
        mkdir -p "$out/dumps"
        echo dump > "$out/dumps/a.txt"
        echo "WARN: a warning"
        echo "plain output"
        echo "ERROR: an error" >&2
        status=${FAKE_STATUS:-0}
        if [ -n "$hidden" ]; then
          [ "${FAKE_HIDDEN_SHOT:-}" = 1 ] && echo "other shot" > "$out/hull.png"
          [ "${FAKE_HIDDEN_FRAME:-}" = 1 ] && echo frame > "$out/frame00000002.png"
          [ "${FAKE_HIDDEN_NESTED:-}" = 1 ] && echo "other dump" > "$out/dumps/a.txt"
          [ "${FAKE_NEVER_HIDDEN:-}" = 1 ] && echo "WARN sandbox: play run: the window was never hidden"
          status=${FAKE_HIDDEN_STATUS:-$status}
        fi
        exit "$status"
        """;

    const string FakeDotnet = """
        #!/bin/sh
        echo "dotnet $*" >> "$FAKE_DIR/order"
        echo "build output"
        exit "${FAKE_BUILD_STATUS:-0}"
        """;

    string root = "";
    string repo = "";
    string fake = "";

    [TestInitialize]
    public void Init()
    {
        root = Path.Combine(Path.GetTempPath(), "play-run-" + Guid.NewGuid().ToString("N"));
        repo = Path.Combine(root, "repo");
        fake = Path.Combine(root, "fake");
        Directory.CreateDirectory(fake);
        var godot = Path.Combine(fake, "godot");
        File.WriteAllText(godot, FakeGodot);
        File.SetUnixFileMode(godot, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var dotnet = Path.Combine(fake, "dotnet");
        File.WriteAllText(dotnet, FakeDotnet);
        File.SetUnixFileMode(dotnet, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        Write("tools/play-run.sh", File.ReadAllText(Path.Combine(RepoRoot(), "tools", "play-run.sh")));
        Write("src/Game.cs", "class Game {}");
        Write("scenes/main.tscn", "[scene]");
        Write("project.godot", "config");
        Write("OpenArmada.csproj", "<Project />");
        Write("global.json", "{}");
        Write("Directory.Build.props", "<Project />");
        Write("Directory.Packages.props", "<Project />");
        Write("play/demo.play", "wait 1");
        Write("layouts/demo.jsonc", "{}");
        Write("README.md", "readme");
        Write("tests/T.cs", "class T {}");
        Write(".gitignore", "play-out/\nsrc/ignored.txt\n");
        Write("src/ignored.txt", "ignored");
        Git("init", "-q");
        Git("add", "-A");
        Git("-c", "user.name=t", "-c", "user.email=t@t", "commit", "-q", "-m", "init");
    }

    [TestCleanup]
    public void Cleanup() => Directory.Delete(root, true);

    static string RepoRoot()
    {
        var dir = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(dir, "tools", "play-run.sh")))
        {
            dir = Path.GetDirectoryName(dir) ?? throw new InvalidOperationException("tools/play-run.sh not found");
        }

        return dir;
    }

    void Write(string path, string text)
    {
        var full = Path.Combine(repo, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }

    string Out(string path) => Path.Combine(repo, "play-out", path);

    int Calls => File.Exists(Path.Combine(fake, "calls")) ? File.ReadAllLines(Path.Combine(fake, "calls")).Length : 0;

    string[] Order => File.Exists(Path.Combine(fake, "order")) ? File.ReadAllLines(Path.Combine(fake, "order")) : [];

    string[] LogLines => File.Exists(Out("runs.log")) ? File.ReadAllLines(Out("runs.log")) : [];

    static readonly string[] Layout = ["demo", "--layout", "layouts/demo.jsonc", "--fps", "10"];

    void Git(params string[] args) => Exec("git", args, new Dictionary<string, string?>());

    (int Status, string Stdout, string Stderr) Exec(string file, string[] args, Dictionary<string, string?> env)
    {
        var info = new ProcessStartInfo(file)
        {
            WorkingDirectory = repo,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var arg in args)
        {
            info.ArgumentList.Add(arg);
        }

        foreach (var (key, value) in env)
        {
            if (value is null)
            {
                info.Environment.Remove(key);
            }
            else
            {
                info.Environment[key] = value;
            }
        }

        using var process = Process.Start(info)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(30000))
        {
            process.Kill(true);
            Assert.Fail($"{file} did not exit within 30 s");
        }

        return (process.ExitCode, stdout.Result, stderr.Result);
    }

    (int Status, string Stdout, string Stderr) Run(string[] args, Dictionary<string, string?>? env = null)
    {
        var all = new Dictionary<string, string?>
        {
            ["PLAY_RUN_GODOT"] = Path.Combine(fake, "godot"),
            ["PLAY_RUN_DOTNET"] = Path.Combine(fake, "dotnet"),
            ["ARMADA_DIR"] = Armada,
            ["FAKE_DIR"] = fake,
        };
        foreach (var (key, value) in env ?? [])
        {
            all[key] = value;
        }

        return Exec("sh", ["tools/play-run.sh", .. args], all);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    public void SecondCallOnUnchangedInputsReusesTheStoredResult(int status)
    {
        var env = new Dictionary<string, string?> { ["FAKE_STATUS"] = status.ToString() };
        Run(Layout, env).Status.Should().Be(status);
        File.WriteAllText(Out("demo/stray.txt"), "stray");
        File.Delete(Out("demo/end.txt"));

        var (second, stdout, _) = Run(Layout, env);

        Calls.Should().Be(1);
        second.Should().Be(status);
        stdout.Should().Contain("reused");
        stdout.Should().Contain("WARN: a warning");
        stdout.Should().Contain("ERROR: an error");
        stdout.Contains("plain output").Should().BeFalse();
        File.ReadAllText(Out("demo/end.txt")).Should().Be("state 1\n");
        File.Exists(Out("demo/hull.png")).Should().BeTrue();
        File.Exists(Out("demo/frame.wav")).Should().BeTrue();
        File.Exists(Out("demo/stray.txt")).Should().BeFalse();
    }

    [TestMethod]
    [DataRow("src")]
    [DataRow("untracked-scenes")]
    [DataRow("deleted")]
    [DataRow("renamed")]
    [DataRow("project")]
    [DataRow("build-props")]
    [DataRow("package-props")]
    [DataRow("script")]
    [DataRow("layout")]
    [DataRow("map")]
    [DataRow("fps")]
    [DataRow("version")]
    [DataRow("armada")]
    public void AChangedHashedInputStartsGodotAgain(string input)
    {
        var first = input == "map" ? new[] { "demo", "--map", "kling1", "--fps", "10" } : Layout;
        Run(first);
        var second = first;
        var env = new Dictionary<string, string?>();
        switch (input)
        {
            case "src":
                Write("src/Game.cs", "class Game { int x; }");
                break;
            case "untracked-scenes":
                Write("scenes/new.tscn", "[scene]");
                break;
            case "deleted":
                File.Delete(Path.Combine(repo, "scenes/main.tscn"));
                break;
            case "renamed":
                File.Move(Path.Combine(repo, "src/Game.cs"), Path.Combine(repo, "src/Game2.cs"));
                break;
            case "project":
                Write("project.godot", "config 2");
                break;
            case "build-props":
                Write("Directory.Build.props", "<Project><!-- changed --></Project>");
                break;
            case "package-props":
                Write("Directory.Packages.props", "<Project><!-- changed --></Project>");
                break;
            case "script":
                Write("play/demo.play", "wait 2");
                break;
            case "layout":
                Write("layouts/demo.jsonc", "{ }");
                break;
            case "map":
                second = ["demo", "--map", "kling4", "--fps", "10"];
                break;
            case "fps":
                second = ["demo", "--layout", "layouts/demo.jsonc", "--fps", "30"];
                break;
            case "version":
                env["FAKE_VERSION"] = "4.6.stable.mono";
                break;
            case "armada":
                env["ARMADA_DIR"] = "/games/other";
                break;
        }

        Run(second, env);

        Calls.Should().Be(2);
    }

    [TestMethod]
    [DataRow("README.md")]
    [DataRow("tests/T.cs")]
    [DataRow("src/ignored.txt")]
    public void AnEditOutsideTheHashedInputsReuses(string path)
    {
        Run(Layout);
        Write(path, "edited");

        Run(Layout);

        Calls.Should().Be(1);
    }

    [TestMethod]
    public void TheLayoutPathSpellingDoesNotChangeTheHash()
    {
        Run(Layout);

        Run(["demo", "--layout", "./layouts/demo.jsonc", "--fps", "10"]);
        Run(["demo", "--layout", Path.Combine(repo, "layouts/demo.jsonc"), "--fps", "10"]);

        Calls.Should().Be(1);
    }

    [TestMethod]
    public void FreshStartsGodotOnAHitAndReplacesTheEntry()
    {
        Run(Layout);

        Run([.. Layout, "--fresh"], new Dictionary<string, string?> { ["FAKE_MARK"] = "2" });
        File.Delete(Out("demo/end.txt"));
        Run(Layout);

        Calls.Should().Be(2);
        File.ReadAllText(Out("demo/end.txt")).Should().Be("state 2\n");
    }

    [TestMethod]
    public void AnExitOtherThanZeroOrOneStoresNothing()
    {
        var env = new Dictionary<string, string?> { ["FAKE_STATUS"] = "3" };

        Run(Layout, env).Status.Should().Be(3);
        (Directory.Exists(Out(".cache")) && Directory.EnumerateFileSystemEntries(Out(".cache")).Any())
            .Should()
            .BeFalse();
        Run(Layout, env);

        Calls.Should().Be(2);
    }

    [TestMethod]
    public void ARunBuildsTheGameBeforeGodotAndAReuseDoesNot()
    {
        Run(Layout);
        Run(Layout);

        Order.Should().Equal(new[] { "dotnet build OpenArmada.csproj", "godot" });
    }

    [TestMethod]
    public void AFailedBuildStartsNoGodotStoresNothingAndExitsThree()
    {
        var env = new Dictionary<string, string?> { ["FAKE_BUILD_STATUS"] = "1" };

        var (status, stdout, _) = Run(Layout, env);

        status.Should().Be(3);
        stdout.Should().Contain("build output");
        Calls.Should().Be(0);
        (Directory.Exists(Out(".cache")) && Directory.EnumerateFileSystemEntries(Out(".cache")).Any())
            .Should()
            .BeFalse();
        LogLines.Single().Split('\t')[7..].Should().Equal(new[] { "exit=3", "build" });
    }

    [TestMethod]
    public void NumberedFramesAreNotStoredAndAnAllDigitShotIs()
    {
        Run(Layout);
        var entry = Directory.GetDirectories(Out(".cache")).Single();
        var stored = Directory.GetFiles(entry, "*", SearchOption.AllDirectories).Select(Path.GetFileName).ToList();

        stored.Should().Contain("42.png");
        stored.Should().NotContain("frame00000000.png");
        stored.Should().NotContain("frame00000001.png");
    }

    [TestMethod]
    public void EachCallAppendsOneLogLineWithEveryField()
    {
        Run(Layout);
        Write("notes.txt", "untracked");
        Run(Layout);
        Run(["demo", "--map", "kling1", "--fps", "10"]);

        var lines = LogLines;
        var head = "";
        lines.Length.Should().Be(3);
        using (
            var git = Process.Start(
                new ProcessStartInfo("git", "rev-parse HEAD") { WorkingDirectory = repo, RedirectStandardOutput = true }
            )!
        )
        {
            head = git.StandardOutput.ReadToEnd().Trim();
            git.WaitForExit();
        }

        var first = lines[0].Split('\t');
        first.Length.Should().Be(9, lines[0]);
        first[0].Should().MatchRegex(new System.Text.RegularExpressions.Regex(@"^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\dZ$"));
        first[1].Should().MatchRegex(new System.Text.RegularExpressions.Regex("^[0-9a-f]{40}$"));
        first[2..]
            .Should()
            .Equal(new[] { head, "clean", "demo", "layout=layouts/demo.jsonc", "fps=10", "exit=0", "run" });
        var second = lines[1].Split('\t');
        second[1].Should().Be(first[1]);
        new[] { second[3], second[8] }.Should().Equal(new[] { "dirty", "reused" });
        lines[2].Split('\t')[5].Should().Be("map=kling1");
    }

    [TestMethod]
    [DataRow("none", "demo", "--fps", "10")]
    [DataRow("both", "demo", "--layout", "layouts/demo.jsonc", "--map", "kling1", "--fps", "10")]
    [DataRow("no value", "demo", "--layout")]
    [DataRow("no fps", "demo", "--layout", "layouts/demo.jsonc")]
    [DataRow("zero fps", "demo", "--layout", "layouts/demo.jsonc", "--fps", "0")]
    [DataRow("negative fps", "demo", "--layout", "layouts/demo.jsonc", "--fps", "-5")]
    [DataRow("text fps", "demo", "--layout", "layouts/demo.jsonc", "--fps", "ten")]
    [DataRow("slash stem", "play/demo", "--layout", "layouts/demo.jsonc", "--fps", "10")]
    [DataRow("dots stem", "..", "--layout", "layouts/demo.jsonc", "--fps", "10")]
    [DataRow("missing script", "nothing", "--layout", "layouts/demo.jsonc", "--fps", "10")]
    [DataRow("missing layout", "demo", "--layout", "layouts/nothing.jsonc", "--fps", "10")]
    [DataRow("unknown flag", "demo", "--layout", "layouts/demo.jsonc", "--fps", "10", "--fast")]
    [DataRow("no args")]
    public void BadArgumentsExitTwoAndLeaveNoTrace(string reason, params string[] args) =>
        AssertUsageError(Run(args), reason);

    [TestMethod]
    public void AnUnsetArmadaDirExitsTwo() =>
        AssertUsageError(Run(Layout, new Dictionary<string, string?> { ["ARMADA_DIR"] = null }), "unset");

    [TestMethod]
    public void AFailingVersionReadExitsTwo() =>
        AssertUsageError(Run(Layout, new Dictionary<string, string?> { ["FAKE_VERSION_FAIL"] = "1" }), "version");

    [TestMethod]
    [DataRow("0")]
    [DataRow("0.0")]
    [DataRow("-1")]
    [DataRow("1.")]
    [DataRow("a")]
    public void APollThatIsNoPositiveNumberExitsTwo(string poll) =>
        AssertUsageError(Run(Layout, new Dictionary<string, string?> { ["PLAY_RUN_POLL"] = poll }), poll);

    void AssertUsageError((int Status, string Stdout, string Stderr) result, string reason)
    {
        result.Status.Should().Be(2, reason);
        result.Stderr.Trim().Should().NotBe("", reason);
        Calls.Should().Be(0, reason);
        Directory.Exists(Out(".cache")).Should().BeFalse(reason);
        LogLines.Length.Should().Be(0, reason);
    }

    [TestMethod]
    public void AnArmadaDirWithSpacesReachesGodotAsOneArgument()
    {
        Run(Layout);

        File.ReadAllLines(Path.Combine(fake, "args")).Should().Contain(Armada);
    }

    [TestMethod]
    public void TwoConcurrentCallsForOneStemRunGodotOnceAndStoreOneEntry()
    {
        var env = new Dictionary<string, string?> { ["FAKE_SLEEP"] = "2" };
        var calls = new[] { Task.Run(() => Run(Layout, env)), Task.Run(() => Run(Layout, env)) };
        Task.WaitAll(calls);

        var report = string.Join(
            "\n",
            calls
                .Select(c => c.Result.Stderr)
                .Append(string.Join("\n", LogLines))
                .Prepend("stderr of each call, runs.log:")
        );
        calls.Select(c => c.Result.Status).ToArray().Should().Equal(new[] { 0, 0 }, report);
        Calls.Should().Be(1, report);
        var entry = Directory.GetDirectories(Out(".cache")).Single();
        Directory.GetDirectories(entry).Select(Path.GetFileName).ToArray().Should().Equal(new[] { "out" });
        File.ReadAllText(Out("demo/end.txt")).Should().Be("state 1\n");
    }

    // A mkdir shim first on PATH that exits 0 for an existing directory stands in for uutils mkdir, which does so for
    // each of two calls that make one directory at the same moment. It logs each call on the lock once that exists.
    const string LenientMkdirShim = """
        #!/bin/sh
        /bin/mkdir -p "$@"
        for a; do
          [ "$a" = play-out/.lock-demo ] && echo >> "$FAKE_DIR/lock-mkdir"
        done
        exit 0
        """;

    [TestMethod]
    public void ACallWaitsOnALiveLockThatMkdirReportsAsMade()
    {
        var shims = Path.Combine(root, "shims");
        Directory.CreateDirectory(shims);
        File.WriteAllText(Path.Combine(shims, "mkdir"), LenientMkdirShim);
        File.SetUnixFileMode(
            Path.Combine(shims, "mkdir"),
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
        );
        HoldLock(Environment.ProcessId);
        var env = new Dictionary<string, string?>
        {
            ["PATH"] = shims + ":" + Environment.GetEnvironmentVariable("PATH"),
            ["PLAY_RUN_POLL"] = "0.1",
        };
        var call = Task.Run(() => Run(Layout, env));
        var marked = Path.Combine(fake, "lock-mkdir");
        WaitFor(() => File.Exists(marked), call).Should().BeTrue("the call never ran mkdir on the lock");
        FreeLock();
        call.Wait();

        call.Result.Status.Should().Be(0);
        call.Result.Stderr.Should().Contain("waiting on play-out/.lock-demo");
        Calls.Should().Be(1);
    }

    [TestMethod]
    public void ATakeoverWaitsOnAHeldMutexThatMkdirReportsAsMade()
    {
        var shims = Path.Combine(root, "shims");
        Directory.CreateDirectory(shims);
        File.WriteAllText(Path.Combine(shims, "mkdir"), LenientMkdirShim);
        File.SetUnixFileMode(
            Path.Combine(shims, "mkdir"),
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
        );
        using var gone = Process.Start("true")!;
        gone.WaitForExit();
        HoldLock(gone.Id);
        File.WriteAllText(Out(".lock-demo.takeover"), "");
        var env = new Dictionary<string, string?>
        {
            ["PATH"] = shims + ":" + Environment.GetEnvironmentVariable("PATH"),
            ["PLAY_RUN_POLL"] = "0.1",
        };
        var call = Task.Run(() => Run(Layout, env));
        // The second mkdir of the lock comes after the call tried the held mutex once.
        var marked = Path.Combine(fake, "lock-mkdir");
        WaitFor(() => File.Exists(marked) && File.ReadAllLines(marked).Length >= 2, call)
            .Should()
            .BeTrue("the call never ran mkdir on the lock a second time");
        File.Delete(Out(".lock-demo.takeover"));
        call.Wait();

        call.Result.Status.Should().Be(0);
        call.Result.Stderr.Should().Contain("waiting on play-out/.lock-demo");
        Calls.Should().Be(1);
    }

    void HoldLock(int pid)
    {
        Directory.CreateDirectory(Out(".lock-demo"));
        File.WriteAllText(Out(".lock-demo/pid"), pid + "\n");
    }

    // Frees the lock as the wrapper's drop_lock does: off its path first, so a waiter's mark written meanwhile fails
    // or lands in a new lock it owns, never in the directory being deleted. Throws when the lock is missing.
    void FreeLock()
    {
        var freed = Out(".lock-demo.freed-" + Guid.NewGuid().ToString("N"));
        Directory.Move(Out(".lock-demo"), freed);
        Directory.Delete(freed, true);
    }

    // Polls up to 200 × 50 ms for a state another call reaches, stopping early once that call ends, and reports
    // whether the state came.
    static bool WaitFor(Func<bool> reached, Task call)
    {
        for (var i = 0; i < 200 && !reached() && !call.IsCompleted; i++)
        {
            Thread.Sleep(50);
        }

        return reached();
    }

    // A cat shim, first on the PATH of the waiting call only, that writes the mark pid-read just before the call reads
    // the lock's pid and passes every call to cat through unchanged. The mark means the call failed to make a lock
    // held by a pid and is about to read it. On that pass the call says it waits before it sleeps whether the read
    // finds the live pid or the lock is freed first: a missing pid whose waiter mark finds no lock starts no takeover.
    const string PidReadShim = """
        #!/bin/sh
        case "$*" in
          *.lock-demo/pid) : > "$FAKE_DIR/pid-read" ;;
        esac
        exec /bin/cat "$@"
        """;

    string PidRead => Path.Combine(fake, "pid-read");

    Dictionary<string, string?> PidReadEnv()
    {
        var shims = Path.Combine(root, "shims");
        Directory.CreateDirectory(shims);
        File.WriteAllText(Path.Combine(shims, "cat"), PidReadShim);
        File.SetUnixFileMode(
            Path.Combine(shims, "cat"),
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
        );
        return new Dictionary<string, string?> { ["PATH"] = shims + ":" + Environment.GetEnvironmentVariable("PATH") };
    }

    [TestMethod]
    public void ALockOfADeadProcessIsTakenOver()
    {
        using var gone = Process.Start("true")!;
        gone.WaitForExit();
        HoldLock(gone.Id);

        Run(Layout).Status.Should().Be(0);
        Calls.Should().Be(1);
    }

    [TestMethod]
    public void ALockWithoutAPidIsTakenOverAfterTheGrace()
    {
        Directory.CreateDirectory(Out(".lock-demo"));
        var clock = Stopwatch.StartNew();

        var call = Run(Layout, new Dictionary<string, string?> { ["FAKE_STATUS"] = "1", ["PLAY_RUN_POLL"] = "0.02" });

        call.Status.Should().Be(1);
        Calls.Should().Be(1);
        // 5 checks of 0.02 s: the grace follows the check interval.
        (clock.Elapsed < TimeSpan.FromSeconds(3)).Should().BeTrue($"the takeover took {clock.Elapsed}");
    }

    [TestMethod]
    public void ALockThatGainsAPidWithinTheGraceIsWaitedOnAndItsResultReused()
    {
        Run(Layout);
        Directory.CreateDirectory(Out(".lock-demo"));
        // A grace of 5 checks of 0.25 s, 1.25 s after the call marks the lock it counts.
        var call = Task.Run(() => Run(Layout, new Dictionary<string, string?> { ["PLAY_RUN_POLL"] = "0.25" }));
        WaitFor(() => Directory.EnumerateFiles(Out(".lock-demo"), "waiter-*").Any(), call)
            .Should()
            .BeTrue("the call never marked the pid-less lock");
        File.WriteAllText(Out(".lock-demo/pid"), Environment.ProcessId + "\n");
        // Well past the grace: a live owner whose pid appears within the grace is not taken over.
        Thread.Sleep(2500);
        var kept = File.ReadAllText(Out(".lock-demo/pid")).Trim() == Environment.ProcessId.ToString();
        FreeLock();

        call.Result.Status.Should().Be(0);
        kept.Should().BeTrue("the live owner's lock was taken over");
        Calls.Should().Be(1);
    }

    // A cat shim first on PATH stands in for a rival call: when the wrapper, holding the takeover mutex, reads the
    // lock's pid again, the shim first rewrites the stale lock to a live owner, as a rival that took over first would.
    // A later read of the pid without the mutex is the wrapper's retry. The live lock must survive.
    const string LiveOnTakeoverShim = """
        #!/bin/sh
        case "$*" in
          *.lock-demo/pid)
            if [ -e play-out/.lock-demo.takeover ]; then
              if [ ! -f "$FAKE_DIR/shimmed" ]; then
                echo "$FAKE_LIVE_PID" > play-out/.lock-demo/pid
                : > "$FAKE_DIR/shimmed"
              fi
            elif [ -f "$FAKE_DIR/shimmed" ]; then
              : > "$FAKE_DIR/retried"
            fi
            ;;
        esac
        exec /bin/cat "$@"
        """;

    [TestMethod]
    public void ATakeoverKeepsALockThatTurnedLiveAndWaits()
    {
        var shims = Path.Combine(root, "shims");
        Directory.CreateDirectory(shims);
        File.WriteAllText(Path.Combine(shims, "cat"), LiveOnTakeoverShim);
        File.SetUnixFileMode(
            Path.Combine(shims, "cat"),
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
        );
        using var gone = Process.Start("true")!;
        gone.WaitForExit();
        HoldLock(gone.Id);
        var live = Environment.ProcessId.ToString();
        var env = new Dictionary<string, string?>
        {
            ["PATH"] = shims + ":" + Environment.GetEnvironmentVariable("PATH"),
            ["FAKE_LIVE_PID"] = live,
        };
        var call = Task.Run(() => Run(Layout, env));
        // A read of the pid after the takeover is the retry on the kept lock, after which the call says it waits.
        var retried = Path.Combine(fake, "retried");
        WaitFor(() => File.Exists(retried), call).Should().BeTrue("the call never read the kept lock's pid again");
        var survived = File.ReadAllText(Out(".lock-demo/pid")).Trim() == live;
        FreeLock();
        call.Wait();

        survived.Should().BeTrue("the live lock was removed");
        call.Result.Stderr.Should().Contain("waiting on play-out/.lock-demo");
    }

    // As LiveOnTakeoverShim, but the rival that held the dead lock removes it, and a waiter makes a fresh lock there,
    // still without its pid (the gap between its mkdir and its pid file) and marked `fresh`. The wrapper, which counted
    // a dead pid and not this lock, must leave it.
    const string VanishOnTakeoverShim = """
        #!/bin/sh
        case "$*" in
          *.lock-demo/pid)
            if [ -e play-out/.lock-demo.takeover ]; then
              if [ ! -f "$FAKE_DIR/shimmed" ]; then
                /bin/rm -rf play-out/.lock-demo
                /bin/mkdir play-out/.lock-demo
                : > play-out/.lock-demo/fresh
                : > "$FAKE_DIR/shimmed"
              fi
            elif [ -f "$FAKE_DIR/shimmed" ]; then
              : > "$FAKE_DIR/retried"
            fi
            ;;
        esac
        exec /bin/cat "$@"
        """;

    [TestMethod]
    public void ATakeoverKeepsAFreshLockMadeWhereTheDeadOneVanished()
    {
        var shims = Path.Combine(root, "shims");
        Directory.CreateDirectory(shims);
        File.WriteAllText(Path.Combine(shims, "cat"), VanishOnTakeoverShim);
        File.SetUnixFileMode(
            Path.Combine(shims, "cat"),
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
        );
        using var gone = Process.Start("true")!;
        gone.WaitForExit();
        HoldLock(gone.Id);
        var env = new Dictionary<string, string?>
        {
            ["PATH"] = shims + ":" + Environment.GetEnvironmentVariable("PATH"),
        };
        var call = Task.Run(() => Run(Layout, env));
        var retried = Path.Combine(fake, "retried");
        WaitFor(() => File.Exists(retried), call).Should().BeTrue("the call never read the fresh lock's pid");
        // The grace on the fresh lock is 5 one-second checks, so it is still there unless the takeover removed it.
        var survived = File.Exists(Out(".lock-demo/fresh"));
        if (Directory.Exists(Out(".lock-demo")))
        {
            FreeLock();
        }
        call.Wait();

        survived.Should().BeTrue("the fresh lock was removed");
    }

    // As LiveOnTakeoverShim, but the rival replaces the pid-less lock with a fresh pid-less one marked `replacement`
    // (as a call that took over first and is about to write its pid leaves it). The replacement lacks the waiting
    // call's waiter-<pid> mark, wherever its inode, and must survive.
    const string ReplaceOnTakeoverShim = """
        #!/bin/sh
        case "$*" in
          *.lock-demo/pid)
            if [ -e play-out/.lock-demo.takeover ]; then
              if [ ! -f "$FAKE_DIR/shimmed" ]; then
                /bin/mkdir play-out/.lock-demo.new
                : > play-out/.lock-demo.new/replacement
                /bin/mv play-out/.lock-demo play-out/.lock-demo.old
                /bin/mv play-out/.lock-demo.new play-out/.lock-demo
                /bin/rmdir play-out/.lock-demo.old
                : > "$FAKE_DIR/shimmed"
              fi
            elif [ -f "$FAKE_DIR/shimmed" ]; then
              : > "$FAKE_DIR/retried"
            fi
            ;;
        esac
        exec /bin/cat "$@"
        """;

    [TestMethod]
    public void ATakeoverKeepsAPidlessLockReplacedWhileItWaitedForTheMutex()
    {
        var shims = Path.Combine(root, "shims");
        Directory.CreateDirectory(shims);
        File.WriteAllText(Path.Combine(shims, "cat"), ReplaceOnTakeoverShim);
        File.SetUnixFileMode(
            Path.Combine(shims, "cat"),
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
        );
        Directory.CreateDirectory(Out(".lock-demo"));
        // A grace of 5 checks of 0.2 s: short to reach the takeover, long enough that the replacement is still
        // there when the test looks right after the retry.
        var env = new Dictionary<string, string?>
        {
            ["PATH"] = shims + ":" + Environment.GetEnvironmentVariable("PATH"),
            ["PLAY_RUN_POLL"] = "0.2",
        };
        var call = Task.Run(() => Run(Layout, env));
        var retried = Path.Combine(fake, "retried");
        WaitFor(() => File.Exists(retried), call).Should().BeTrue("the call never read the replacement lock's pid");
        var survived = File.Exists(Out(".lock-demo/replacement"));
        FreeLock();
        call.Wait();

        survived.Should().BeTrue("the replacement lock was removed");
    }

    // An rm shim that removes a lock as `rm -rf` does, contents first and the directory last, and in between stands
    // in for a waiter that reads no pid and writes its mark through the lock's path.
    const string MarkingRmShim = """
        #!/bin/sh
        case "$*" in
          *.lock-demo*)
            for a; do dir=$a; done
            /bin/rm -rf "$dir"/* "$dir"/.[!.]*
            : > play-out/.lock-demo/waiter-1 2>/dev/null
            /bin/rmdir "$dir"
            ;;
          *) exec /bin/rm "$@" ;;
        esac
        """;

    [TestMethod]
    public void AWaiterMarkingTheLockWhileTheOwnerRemovesItLeavesNoLock()
    {
        var shims = Path.Combine(root, "shims");
        Directory.CreateDirectory(shims);
        File.WriteAllText(Path.Combine(shims, "rm"), MarkingRmShim);
        File.SetUnixFileMode(
            Path.Combine(shims, "rm"),
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
        );

        var path = shims + ":" + Environment.GetEnvironmentVariable("PATH");

        Run(Layout, new Dictionary<string, string?> { ["PATH"] = path });

        Directory.Exists(Out(".lock-demo")).Should().BeFalse("the owner left its lock behind");
    }

    // A cat shim that, on the waiter's first read of the lock's pid, removes the lock as an owner finishing in that
    // moment does, so the waiter's mark has no lock to go into.
    const string VanishOnReadShim = """
        #!/bin/sh
        case "$*" in
          *.lock-demo/pid)
            if [ ! -f "$FAKE_DIR/shimmed" ]; then
              : > "$FAKE_DIR/shimmed"
              /bin/rm -rf play-out/.lock-demo
              exit 1
            fi
            ;;
        esac
        exec /bin/cat "$@"
        """;

    [TestMethod]
    public void AWaiterWhoseLockVanishesBeforeItsMarkRunsOnceItIsFree()
    {
        var shims = Path.Combine(root, "shims");
        Directory.CreateDirectory(shims);
        File.WriteAllText(Path.Combine(shims, "cat"), VanishOnReadShim);
        File.SetUnixFileMode(
            Path.Combine(shims, "cat"),
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
        );
        Directory.CreateDirectory(Out(".lock-demo"));
        var env = new Dictionary<string, string?>
        {
            ["PATH"] = shims + ":" + Environment.GetEnvironmentVariable("PATH"),
            ["PLAY_RUN_POLL"] = "0.1",
        };

        var (status, _, stderr) = Run(Layout, env);

        File.Exists(Path.Combine(fake, "shimmed")).Should().BeTrue("the shim did not remove the lock");
        status.Should().Be(0, stderr);
        Calls.Should().Be(1);
    }

    // The takeover race is timing-dependent, so this can pass without the atomic rename on a quiet machine.
    [TestMethod]
    public void ConcurrentWaitersOnADeadLockRunGodotOnce()
    {
        using var gone = Process.Start("true")!;
        gone.WaitForExit();
        HoldLock(gone.Id);
        var env = new Dictionary<string, string?> { ["FAKE_SLEEP"] = "2" };
        var calls = Enumerable.Range(0, 6).Select(_ => Task.Run(() => Run(Layout, env))).ToArray();
        Task.WaitAll(calls);

        Calls.Should().Be(1);
        Directory.EnumerateDirectories(Out("")).Any(d => d.Contains(".dead.")).Should().BeFalse();
    }

    [TestMethod]
    public void ACallWaitingOnALiveLockSaysSoAndRunsOnceItIsFree()
    {
        HoldLock(Environment.ProcessId);
        var env = PidReadEnv();
        var call = Task.Run(() => Run(Layout, env));
        // Once the call is about to read the pid, it says it waits before it can take the lock (see PidReadShim).
        WaitFor(() => File.Exists(PidRead), call).Should().BeTrue("the call never came to read the lock's pid");
        FreeLock();

        call.Result.Status.Should().Be(0);
        call.Result.Stderr.Should()
            .Contain("play-run.sh: waiting on play-out/.lock-demo (remove it if no run is live)");
    }

    [TestMethod]
    public void TheHashIsTakenAfterTheLock()
    {
        Run(Layout);
        HoldLock(Environment.ProcessId);
        var env = PidReadEnv();
        var call = Task.Run(() => Run(Layout, env));
        WaitFor(() => File.Exists(PidRead), call).Should().BeTrue("the call never came to read the lock's pid");
        Write("src/Game.cs", "class Game { int changed; }");
        FreeLock();
        call.Wait();

        Calls.Should().Be(2);
    }

    static readonly string[] Repro = [.. Layout, "--repro"];

    string LastOutcome => LogLines.Last().Split('\t')[8];

    string LastExit => LogLines.Last().Split('\t')[7];

    [TestMethod]
    public void AReproWithEqualOutputsMatches()
    {
        var (status, stdout, _) = Run(Repro);

        status.Should().Be(0, stdout);
        stdout.Should().Contain("repro: visible run exit 0, hidden run exit 0");
        stdout.Should().Contain("repro: match");
        LogLines.Should().ContainSingle();
        (LastExit, LastOutcome).Should().Be(("exit=0", "repro-match"));
    }

    [TestMethod]
    public void AReproMatchOfTwoFailingRunsIsNoPass()
    {
        var (status, stdout, _) = Run(Repro, new Dictionary<string, string?> { ["FAKE_STATUS"] = "1" });

        status.Should().Be(8, stdout);
        stdout.Should().Contain("repro: visible run exit 1, hidden run exit 1");
        stdout.Should().Contain("repro: failing match: both runs exited 1 and their output matches");
        stdout.Should().NotContain("repro: match");
        (LastExit, LastOutcome).Should().Be(("exit=8", "repro-match-failing"));
    }

    [TestMethod]
    [DataRow("FAKE_HIDDEN_SHOT", "Files play-out/demo/hull.png and play-out/.repro/demo/hidden/hull.png differ")]
    [DataRow("FAKE_HIDDEN_FRAME", "Only in play-out/.repro/demo/hidden: frame00000002.png")]
    [DataRow(
        "FAKE_HIDDEN_NESTED",
        "Files play-out/demo/dumps/a.txt and play-out/.repro/demo/hidden/dumps/a.txt differ"
    )]
    public void AReproWhoseOutputsDifferNamesTheFirstDifference(string fault, string difference)
    {
        var (status, stdout, _) = Run(Repro, new Dictionary<string, string?> { [fault] = "1" });

        status.Should().Be(5, stdout);
        stdout.Should().Contain($"repro: no match: {difference}\n");
        (LastExit, LastOutcome).Should().Be(("exit=5", "repro-differ"));
    }

    // A diff shim first on PATH that fails as diff does on an unreadable file: a message on stderr, exit 2.
    const string FailingDiffShim = """
        #!/bin/sh
        echo "diff: play-out/demo/hull.png: Permission denied" >&2
        exit 2
        """;

    [TestMethod]
    public void AReproWhoseComparisonFailsIsNoMatch()
    {
        var shims = Path.Combine(root, "shims");
        Directory.CreateDirectory(shims);
        File.WriteAllText(Path.Combine(shims, "diff"), FailingDiffShim);
        File.SetUnixFileMode(
            Path.Combine(shims, "diff"),
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
        );
        var env = new Dictionary<string, string?>
        {
            ["PATH"] = shims + ":" + Environment.GetEnvironmentVariable("PATH"),
        };

        var (status, stdout, _) = Run(Repro, env);

        status.Should().Be(5, stdout);
        stdout
            .Should()
            .Contain("repro: no match: diff -rq exited 2: diff: play-out/demo/hull.png: Permission denied\n");
        (LastExit, LastOutcome).Should().Be(("exit=5", "repro-differ"));
    }

    [TestMethod]
    public void AReproWhoseRunsExitDifferentlyNamesBothStatuses()
    {
        var (status, stdout, _) = Run(Repro, new Dictionary<string, string?> { ["FAKE_HIDDEN_STATUS"] = "1" });

        status.Should().Be(5, stdout);
        stdout.Should().Contain("repro: visible run exit 0, hidden run exit 1");
        stdout.Should().Contain("repro: no match: exit status 0 and 1");
        (LastExit, LastOutcome).Should().Be(("exit=5", "repro-differ"));
    }

    [TestMethod]
    public void AReproWhoseHiddenRunWasNeverHiddenComparesNothing()
    {
        var (status, stdout, _) = Run(Repro, new Dictionary<string, string?> { ["FAKE_NEVER_HIDDEN"] = "1" });

        status.Should().Be(6, stdout);
        stdout.Should().Contain("repro: no comparison: the hidden run's window was never hidden");
        stdout.Should().NotContain("repro: match");
        (LastExit, LastOutcome).Should().Be(("exit=6", "repro-never-hidden"));
    }

    [TestMethod]
    [DataRow("4", "0")]
    [DataRow("4", "1")]
    public void AReproWhoseHiddenRunDidNotEndComparesNothing(string hiddenStatus, string neverHidden)
    {
        var env = new Dictionary<string, string?>
        {
            ["FAKE_HIDDEN_STATUS"] = hiddenStatus,
            ["FAKE_NEVER_HIDDEN"] = neverHidden,
        };

        var (status, stdout, _) = Run(Repro, env);

        status.Should().Be(7, stdout);
        stdout.Should().Contain($"repro: visible run exit 0, hidden run exit {hiddenStatus}");
        stdout.Should().Contain("repro: no comparison: a run did not end with exit 0 or 1");
        (LastExit, LastOutcome).Should().Be(("exit=7", "repro-run"));
    }

    [TestMethod]
    public void AGodotStatusIsNeverTheReproStatus()
    {
        var (status, stdout, _) = Run(Repro, new Dictionary<string, string?> { ["FAKE_STATUS"] = "5" });

        status.Should().Be(7, stdout);
        stdout.Should().Contain("repro: visible run exit 5, hidden run exit 5");
        (LastExit, LastOutcome).Should().Be(("exit=7", "repro-run"));
    }

    [TestMethod]
    public void AReproWhoseBuildFailsRunsNoGodot()
    {
        var (status, stdout, _) = Run(Repro, new Dictionary<string, string?> { ["FAKE_BUILD_STATUS"] = "1" });

        status.Should().Be(3, stdout);
        stdout.Should().Contain("build output");
        Calls.Should().Be(0);
        (LastExit, LastOutcome).Should().Be(("exit=3", "repro-build"));
    }

    [TestMethod]
    public void AReproWritesBothRunsApartAndLeavesTheStoredResultsAlone()
    {
        Run(Layout);
        string[] Stored() =>
            Directory.GetFiles(Out(".cache"), "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal).ToArray();
        var stored = Stored();
        Directory.CreateDirectory(Out(".repro/demo/hidden"));
        File.WriteAllText(Out(".repro/demo/hidden/leftover.txt"), "old");
        File.Delete(Path.Combine(fake, "calls"));

        var (status, stdout, _) = Run([.. Repro, "--fresh"]);

        status.Should().Be(0, stdout);
        File.Exists(Out("demo/end.txt")).Should().BeTrue();
        File.Exists(Out("demo/frame00000001.png")).Should().BeTrue();
        File.Exists(Out(".repro/demo/hidden/end.txt")).Should().BeTrue();
        File.Exists(Out(".repro/demo/hidden/leftover.txt")).Should().BeFalse();
        Stored().Should().Equal(stored);
        Calls.Should().Be(2);
        var visible = File.ReadAllLines(Path.Combine(fake, "args-1"));
        var hidden = File.ReadAllLines(Path.Combine(fake, "args-2"));
        visible.Should().Contain("play-out/demo/frame.png").And.NotContain("--minimized");
        hidden
            .Should()
            .Equal(
                visible
                    .Select(a => a == "play-out/demo/frame.png" ? "play-out/.repro/demo/hidden/frame.png" : a)
                    .Append("--minimized")
            );
    }

    [TestMethod]
    public void ACallStartedDuringAReproWaitsForTheWholeCheckThenRuns()
    {
        var hold = Path.Combine(fake, "hold");
        File.WriteAllText(hold, "");
        Task<(int Status, string Stdout, string Stderr)> repro;
        Task<(int Status, string Stdout, string Stderr)> call;
        try
        {
            repro = Task.Run(() => Run(Repro, new Dictionary<string, string?> { ["FAKE_HOLD"] = hold }));
            // The wrapper calls Godot only while it holds the lock.
            WaitFor(() => File.Exists(Path.Combine(fake, "calls")), repro)
                .Should()
                .BeTrue("the repro never held the lock");
            var env = PidReadEnv();
            call = Task.Run(() => Run([.. Layout, "--fresh"], env));
            // As in ACallWaitingOnALiveLockSaysSoAndRunsOnceItIsFree, the call then says it waits.
            WaitFor(() => File.Exists(PidRead), call).Should().BeTrue("the call never came to read the repro's pid");
        }
        finally
        {
            File.Delete(hold);
        }

        repro.Result.Status.Should().Be(0, repro.Result.Stdout);
        call.Result.Status.Should().Be(0);
        call.Result.Stderr.Should().Contain("waiting on play-out/.lock-demo");
        Calls.Should().Be(3);
        LogLines.Select(l => l.Split('\t')[8]).Should().Equal("repro-match", "run");
        Directory.Exists(Out(".lock-demo")).Should().BeFalse();
    }

    [TestMethod]
    public void ARepeatedReproIsABadArgument() => AssertUsageError(Run([.. Repro, "--repro"]), "repeated --repro");

    [TestMethod]
    [DataRow(".cache")]
    [DataRow(".repro")]
    [DataRow(".x")]
    public void AStemStartingWithADotIsABadArgument(string stem)
    {
        Write($"play/{stem}.play", "wait 1");
        Run(Layout);
        File.Delete(Path.Combine(fake, "calls"));
        string[] Cache() =>
            Directory.GetFiles(Out(".cache"), "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal).ToArray();
        var cache = Cache();
        var lines = LogLines.Length;

        foreach (
            var args in new[]
            {
                new[] { stem, "--layout", "layouts/demo.jsonc", "--fps", "10" },
                [stem, "--layout", "layouts/demo.jsonc", "--fps", "10", "--repro"],
            }
        )
        {
            var (status, _, stderr) = Run(args);

            status.Should().Be(2, stem);
            stderr.Should().Contain($"bad stem: {stem}");
        }

        Calls.Should().Be(0);
        Cache().Should().Equal(cache);
        LogLines.Length.Should().Be(lines);
        Directory.Exists(Out(".repro")).Should().BeFalse();
    }

    [TestMethod]
    public void AnUnwritablePlayOutFailsWithAMessage()
    {
        Directory.CreateDirectory(Out(""));
        File.SetUnixFileMode(Out(""), UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            // Root writes to a folder whatever its mode (container CI), so the fault cannot be staged there.
            try
            {
                File.WriteAllText(Path.Combine(Out(""), "probe"), "");
                Assert.Inconclusive("the folder stays writable (running as root)");
            }
            catch (UnauthorizedAccessException) { }

            var call = Task.Run(() => Run(Layout));
            var finished = call.Wait(10000);

            finished.Should().BeTrue("the call waits forever");
            call.Result.Status.Should().NotBe(0);
            call.Result.Stderr.Should().Contain("play-out");
            Calls.Should().Be(0);
        }
        finally
        {
            File.SetUnixFileMode(Out(""), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }
}
