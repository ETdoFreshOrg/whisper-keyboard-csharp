using System.Diagnostics;
using WhisperKeyboard.Core;

namespace WhisperKeyboard;

/// <summary>
/// Starts the detached helper that relaunches the app after it quits (see
/// <see cref="AppRestart"/>). Call it just before quitting.
/// </summary>
public static class AppRelauncher
{
    public static bool TryStart(out string? error)
    {
        error = null;
        var exe = Environment.ProcessPath;
        if (string.IsNullOrEmpty(exe))
        {
            error = "unknown executable path";
            return false;
        }

        try
        {
            ProcessStartInfo psi;
            if (OperatingSystem.IsWindows())
            {
                // Wait for this process to exit, then start the same executable.
                var ps = $"Wait-Process -Id {Environment.ProcessId} -Timeout {AppRestart.QuitTimeoutSeconds} -ErrorAction SilentlyContinue; " +
                         $"Start-Process -FilePath '{exe.Replace("'", "''")}'";
                psi = new ProcessStartInfo("powershell.exe") { CreateNoWindow = true, UseShellExecute = false };
                foreach (var a in new[] { "-NoProfile", "-WindowStyle", "Hidden", "-Command", ps })
                    psi.ArgumentList.Add(a);
            }
            else
            {
                var label = AppRestart.LaunchdLabel(Environment.GetEnvironmentVariable("XPC_SERVICE_NAME"));
                var script = AppRestart.RelauncherScript(Environment.ProcessId, exe,
                    AppRestart.LaunchCommand(exe, label));
                psi = new ProcessStartInfo("/bin/sh") { UseShellExecute = false };
                foreach (var a in AppRestart.DetachedShellArguments(script))
                    psi.ArgumentList.Add(a);
                Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Relaunching via {(label != null ? $"launchd agent {label}" : "LaunchServices")}");
            }

            using var helper = Process.Start(psi);
            if (helper == null)
            {
                error = "the helper process didn't start";
                return false;
            }
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }
}
