namespace WhisperKeyboard.Core;

/// <summary>
/// Plans the "Restart" menu item on macOS: the app quits cleanly, and a small
/// detached shell started just before it waits for the old process to end and
/// then launches exactly one new instance, the same way the app was launched.
///
/// Two launch paths:
/// - Started by its login item (a launchd agent, KeepAlive false): launchd won't
///   restart it by itself, so the helper asks launchd to start the agent again
///   with <c>launchctl kickstart</c> (no <c>-k</c>: the old process is already gone).
///   The new instance runs as the agent again, with the same permissions.
/// - Started from Finder or <c>open</c>: the helper runs <c>open -n</c> on the
///   .app bundle, so LaunchServices starts it (a process launched from a shell
///   would get the shell's microphone permission and record silence).
///
/// launchd kills a job's whole process group when the job exits, so the helper
/// runs as a background job of a <c>set -m</c> shell, which gives it its own
/// process group and lets it outlive the app.
/// </summary>
public static class AppRestart
{
    /// <summary>Seconds to wait for a clean quit before stopping the old process.</summary>
    public const int QuitTimeoutSeconds = 15;

    /// <summary>
    /// The launchd agent label the process runs as, from its XPC_SERVICE_NAME, or
    /// null when it wasn't started by an agent. Apps started by LaunchServices get
    /// "application.&lt;bundle id&gt;.&lt;n&gt;" there, and a shell launch gets "0" or nothing.
    /// </summary>
    public static string? LaunchdLabel(string? xpcServiceName)
    {
        if (string.IsNullOrWhiteSpace(xpcServiceName)) return null;
        var name = xpcServiceName.Trim();
        if (name == "0" || name.StartsWith("application.", StringComparison.Ordinal)) return null;
        // A label goes into a launchctl service target; refuse anything odd.
        foreach (var c in name)
        {
            if (!(char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_')) return null;
        }
        return name;
    }

    /// <summary>
    /// The .app bundle holding the executable (".../X.app/Contents/MacOS/X" gives
    /// ".../X.app"), or null when the executable isn't inside one (e.g. dotnet run).
    /// </summary>
    public static string? AppBundlePath(string? executablePath)
    {
        if (string.IsNullOrEmpty(executablePath)) return null;
        var macOsDir = Path.GetDirectoryName(executablePath);
        if (macOsDir == null || Path.GetFileName(macOsDir) != "MacOS") return null;
        var contentsDir = Path.GetDirectoryName(macOsDir);
        if (contentsDir == null || Path.GetFileName(contentsDir) != "Contents") return null;
        var bundle = Path.GetDirectoryName(contentsDir);
        if (bundle == null || !bundle.EndsWith(".app", StringComparison.OrdinalIgnoreCase)) return null;
        return bundle;
    }

    /// <summary>
    /// The shell command that starts the new instance: kickstart the agent (falling
    /// back to LaunchServices if the agent is no longer loaded), open the bundle, or,
    /// outside a bundle, run the executable directly.
    /// </summary>
    public static string LaunchCommand(string executablePath, string? launchdLabel)
    {
        var bundle = AppBundlePath(executablePath);
        var direct = bundle != null
            ? $"/usr/bin/open -n {Quote(bundle)}"
            : $"{Quote(executablePath)} </dev/null >/dev/null 2>&1 &";
        if (launchdLabel == null) return direct;
        return $"/bin/launchctl kickstart \"gui/$(/usr/bin/id -u)/{launchdLabel}\" >/dev/null 2>&1 || {direct}";
    }

    /// <summary>
    /// The helper script: wait (up to the timeout) for <paramref name="pid"/> to exit,
    /// stop it if it's stuck, and then run <paramref name="launchCommand"/> unless an
    /// instance of <paramref name="executablePath"/> is already running, so a restart
    /// never ends with two instances.
    /// </summary>
    public static string RelauncherScript(int pid, string executablePath, string launchCommand,
        int quitTimeoutSeconds = QuitTimeoutSeconds)
    {
        var ticks = Math.Max(1, quitTimeoutSeconds * 5); // polls every 0.2 s
        return string.Join("\n",
            $"pid={pid}",
            $"exe={Quote(executablePath)}",
            $"i=0; while kill -0 \"$pid\" 2>/dev/null && [ $i -lt {ticks} ]; do sleep 0.2; i=$((i+1)); done",
            // A stuck quit: ask once more, then force it, so it can't linger beside the new one.
            "if kill -0 \"$pid\" 2>/dev/null; then kill -TERM \"$pid\" 2>/dev/null; sleep 3; kill -KILL \"$pid\" 2>/dev/null; sleep 0.5; fi",
            "kill -0 \"$pid\" 2>/dev/null && exit 1",
            // ps comm is the full executable path on macOS; this shell's own is /bin/sh.
            "/bin/ps -axo comm= | /usr/bin/grep -Fxq -- \"$exe\" && exit 0",
            "sleep 0.5",
            launchCommand,
            "");
    }

    /// <summary>
    /// Arguments for /bin/sh that start <paramref name="script"/> detached: in its own
    /// process group (set -m), with no ties to the app's stdin/stdout.
    /// </summary>
    public static string[] DetachedShellArguments(string script)
        => new[] { "-c", $"set -m\n( {script} ) </dev/null >/dev/null 2>&1 &\n" };

    /// <summary>Single-quotes a value for /bin/sh.</summary>
    public static string Quote(string value) => "'" + value.Replace("'", "'\\''") + "'";
}
