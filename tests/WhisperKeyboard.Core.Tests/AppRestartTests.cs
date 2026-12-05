using System.Diagnostics;
using Xunit;

namespace WhisperKeyboard.Core.Tests;

/// <summary>
/// Restart: the helper waits for the old process to end, then launches exactly one
/// new instance the way the old one was launched.
/// </summary>
public class AppRestartTests
{
    private const string Exe = "/Applications/WhisperKeyboard.app/Contents/MacOS/WhisperKeyboard";

    [Theory]
    [InlineData("com.whisper-keyboard", "com.whisper-keyboard")]
    [InlineData("application.com.whisper-keyboard.1234567.1234570", null)] // Finder / open
    [InlineData("0", null)]                                                // shell
    [InlineData("", null)]
    [InlineData(null, null)]
    [InlineData("bad label; rm -rf ~", null)]
    public void Launchd_label_comes_only_from_an_agent(string? xpcServiceName, string? expected)
        => Assert.Equal(expected, AppRestart.LaunchdLabel(xpcServiceName));

    [Theory]
    [InlineData(Exe, "/Applications/WhisperKeyboard.app")]
    [InlineData("/Users/x/My Apps/WhisperKeyboard.app/Contents/MacOS/WhisperKeyboard", "/Users/x/My Apps/WhisperKeyboard.app")]
    [InlineData("/Users/x/wk/bin/Debug/net8.0/WhisperKeyboard", null)]
    [InlineData("", null)]
    public void Bundle_path_from_executable(string exe, string? expected)
        => Assert.Equal(expected, AppRestart.AppBundlePath(exe));

    [Fact]
    public void Login_item_launch_restarts_through_launchd_without_killing()
    {
        var cmd = AppRestart.LaunchCommand(Exe, "com.whisper-keyboard");
        Assert.StartsWith("/bin/launchctl kickstart \"gui/$(/usr/bin/id -u)/com.whisper-keyboard\"", cmd);
        Assert.DoesNotContain(" -k ", cmd); // the old process is gone; never kill
        Assert.EndsWith("|| /usr/bin/open -n '/Applications/WhisperKeyboard.app'", cmd); // agent unloaded
    }

    [Fact]
    public void Finder_launch_restarts_through_LaunchServices()
        => Assert.Equal("/usr/bin/open -n '/Applications/WhisperKeyboard.app'", AppRestart.LaunchCommand(Exe, null));

    [Fact]
    public void Quote_survives_single_quotes()
        => Assert.Equal("'/a/it'\\''s.app'", AppRestart.Quote("/a/it's.app"));

    // --- The helper script, run for real with sh ---

    private static bool HasPosixShell => !OperatingSystem.IsWindows() && File.Exists("/bin/sh");

    private static Process StartSleeper(double seconds)
    {
        var p = Process.Start(new ProcessStartInfo("/bin/sleep", seconds.ToString(System.Globalization.CultureInfo.InvariantCulture))
            { UseShellExecute = false })!;
        return p;
    }

    private static int RunScript(string script, int timeoutMs = 20000)
    {
        var psi = new ProcessStartInfo("/bin/sh") { UseShellExecute = false };
        psi.ArgumentList.Add("-c");
        psi.ArgumentList.Add(script);
        using var p = Process.Start(psi)!;
        if (!p.WaitForExit(timeoutMs)) { p.Kill(); throw new TimeoutException("relauncher script hung"); }
        return p.ExitCode;
    }

    [Fact]
    public void Helper_launches_only_after_the_old_process_exits()
    {
        if (!HasPosixShell) return;
        var dir = Directory.CreateTempSubdirectory("wk-restart-");
        try
        {
            var marker = Path.Combine(dir.FullName, "launched");
            using var old = StartSleeper(1.0);
            var started = DateTime.UtcNow;
            var script = AppRestart.RelauncherScript(old.Id, Path.Combine(dir.FullName, "NotRunning"),
                $"echo \"$(kill -0 {old.Id} 2>/dev/null && echo alive || echo gone)\" > {AppRestart.Quote(marker)}");
            Assert.Equal(0, RunScript(script));
            Assert.True(DateTime.UtcNow - started >= TimeSpan.FromSeconds(0.9));
            Assert.Equal("gone", File.ReadAllText(marker).Trim());
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void Helper_skips_launch_when_an_instance_is_already_running()
    {
        if (!HasPosixShell) return;
        var dir = Directory.CreateTempSubdirectory("wk-restart-");
        try
        {
            var marker = Path.Combine(dir.FullName, "launched");
            using var other = StartSleeper(5); // ps shows its comm as /bin/sleep
            try
            {
                var script = AppRestart.RelauncherScript(999999, "/bin/sleep", $"touch {AppRestart.Quote(marker)}");
                Assert.Equal(0, RunScript(script));
                Assert.False(File.Exists(marker));
            }
            finally { other.Kill(); }
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void Helper_stops_a_stuck_process_before_launching()
    {
        if (!HasPosixShell) return;
        var dir = Directory.CreateTempSubdirectory("wk-restart-");
        try
        {
            var marker = Path.Combine(dir.FullName, "launched");
            using var stuck = StartSleeper(60);
            var script = AppRestart.RelauncherScript(stuck.Id, Path.Combine(dir.FullName, "NotRunning"),
                $"touch {AppRestart.Quote(marker)}", quitTimeoutSeconds: 1);
            Assert.Equal(0, RunScript(script));
            Assert.True(stuck.WaitForExit(2000));
            Assert.True(File.Exists(marker));
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void Detached_helper_outlives_the_shell_that_started_it()
    {
        if (!HasPosixShell) return;
        var dir = Directory.CreateTempSubdirectory("wk-restart-");
        try
        {
            var marker = Path.Combine(dir.FullName, "launched");
            var args = AppRestart.DetachedShellArguments($"sleep 0.5; touch {AppRestart.Quote(marker)}");
            var psi = new ProcessStartInfo("/bin/sh") { UseShellExecute = false };
            foreach (var a in args) psi.ArgumentList.Add(a);
            using (var p = Process.Start(psi)!)
            {
                Assert.True(p.WaitForExit(2000)); // returns at once
                Assert.False(File.Exists(marker));
            }
            for (int i = 0; i < 50 && !File.Exists(marker); i++) Thread.Sleep(100);
            Assert.True(File.Exists(marker));
        }
        finally { dir.Delete(true); }
    }
}
