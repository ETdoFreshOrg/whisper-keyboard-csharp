namespace WhisperKeyboard.Core;

/// <summary>
/// Toggle record (shown as "Toggle-to-Talk"): press its hotkey or button once to
/// start, again to stop and transcribe. Unlike hands-free listening it never stops
/// on silence, and unlike push-to-talk Escape doesn't cancel it: Escape goes to the
/// app being used, so only the hotkey (or the button) ends the recording.
/// </summary>
public static class ToggleRecord
{
    public enum Command { Start, Stop }

    /// <summary>The hotkey or button was pressed: what to do with the recording.</summary>
    public static Command OnPress(bool isRecording) => isRecording ? Command.Stop : Command.Start;

    /// <summary>
    /// Whether Escape should cancel (and be swallowed) right now. Only push-to-talk,
    /// including its post-roll: a toggle recording ignores Escape and lets it through.
    /// </summary>
    public static bool EscapeCancels(bool pushToTalkRecording, bool toggleRecording) => pushToTalkRecording;

    /// <summary>
    /// Voice activity detection: whether trailing silence ends the utterance. Never
    /// while a toggle or push-to-talk recording holds the buffer; otherwise after
    /// the silence timeout plus post-roll.
    /// </summary>
    public static bool SilenceEndsRecording(bool longRecording, double silenceSeconds,
        double maxSilenceSeconds, double postRollSeconds)
    {
        if (longRecording) return false;
        return silenceSeconds > maxSilenceSeconds + Math.Max(0, postRollSeconds);
    }

    /// <summary>Text for the recording bar, e.g. "Recording — press ⌃⌥R to stop".</summary>
    public static string RecordingStatus(string? hotkey, bool mac)
    {
        var keys = HotkeyText.Describe(hotkey, mac);
        return keys == "" ? "Recording — click ■ to stop" : $"Recording — press {keys} to stop";
    }
}

/// <summary>Global hotkey strings such as "Ctrl+Option+R", shown the platform's way.</summary>
public static class HotkeyText
{
    /// <summary>
    /// macOS: modifier symbols in Apple's order (⌃⌥⇧⌘) then the key, e.g. "⌃⌥R".
    /// Windows: "Ctrl+Alt+R". Empty when no hotkey is set.
    /// </summary>
    public static string Describe(string? hotkey, bool mac)
    {
        var parts = (hotkey ?? "").Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0) return "";

        bool ctrl = false, alt = false, shift = false, cmd = false;
        var keys = new List<string>();
        foreach (var part in parts)
        {
            switch (part.ToLowerInvariant())
            {
                case "ctrl": case "control": ctrl = true; break;
                case "alt": case "option": case "opt": alt = true; break;
                case "shift": shift = true; break;
                case "cmd": case "command": case "win": case "meta": cmd = true; break;
                default: keys.Add(part.Length == 1 ? part.ToUpperInvariant() : part); break;
            }
        }

        if (mac)
        {
            return (ctrl ? "⌃" : "") + (alt ? "⌥" : "") + (shift ? "⇧" : "") + (cmd ? "⌘" : "")
                   + string.Join("", keys);
        }

        var names = new List<string>();
        if (ctrl) names.Add("Ctrl");
        if (alt) names.Add("Alt");
        if (shift) names.Add("Shift");
        if (cmd) names.Add("Win");
        names.AddRange(keys);
        return string.Join("+", names);
    }
}
