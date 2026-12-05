using System.Text.Json;
using Xunit;
using Command = WhisperKeyboard.Core.ToggleRecord.Command;
using Decision = WhisperKeyboard.Core.CancelKeyFilter.Decision;

namespace WhisperKeyboard.Core.Tests;

/// <summary>
/// Toggle record (Toggle-to-Talk): the hotkey starts it and the same hotkey stops it.
/// Silence never stops it, and Escape neither cancels it nor gets swallowed.
/// </summary>
public class ToggleRecordTests
{
    private static readonly Config Defaults = new();

    [Fact]
    public void Hotkey_starts_then_the_same_hotkey_stops()
    {
        bool recording = false;
        var first = ToggleRecord.OnPress(recording);
        Assert.Equal(Command.Start, first);
        recording = true;

        Assert.Equal(Command.Stop, ToggleRecord.OnPress(recording));
        recording = false;

        Assert.Equal(Command.Start, ToggleRecord.OnPress(recording)); // and again
    }

    [Theory]
    [InlineData(2.0)]
    [InlineData(60.0)]
    [InlineData(30 * 60.0)]
    public void Silence_never_stops_a_toggle_recording(double silenceSeconds)
    {
        Assert.False(ToggleRecord.SilenceEndsRecording(longRecording: true, silenceSeconds,
            Defaults.MaxSilenceDuration, Defaults.PostRollSeconds));
    }

    [Fact]
    public void Hands_free_listening_still_stops_on_silence()
    {
        // Default timeout 1.0 s + 0.3 s post-roll: unchanged.
        Assert.False(ToggleRecord.SilenceEndsRecording(false, 1.2, Defaults.MaxSilenceDuration, Defaults.PostRollSeconds));
        Assert.True(ToggleRecord.SilenceEndsRecording(false, 1.4, Defaults.MaxSilenceDuration, Defaults.PostRollSeconds));
        Assert.True(ToggleRecord.SilenceEndsRecording(false, 1.1, 1.0, -5)); // negative post-roll counts as 0
    }

    [Fact]
    public void Escape_during_a_toggle_recording_is_ignored_and_passed_through()
    {
        var armed = ToggleRecord.EscapeCancels(pushToTalkRecording: false, toggleRecording: true);
        Assert.False(armed);

        // What the key hook does with that: the app gets the Escape, nothing cancels.
        var filter = new CancelKeyFilter();
        Assert.Equal(Decision.PassThrough, filter.KeyDown(armed, nowMs: 0));
        Assert.Equal(Decision.PassThrough, filter.KeyDown(armed, nowMs: 40)); // key repeat
        Assert.Equal(Decision.PassThrough, filter.KeyUp());
    }

    [Fact]
    public void Escape_still_cancels_push_to_talk()
    {
        Assert.True(ToggleRecord.EscapeCancels(pushToTalkRecording: true, toggleRecording: false));

        var filter = new CancelKeyFilter();
        Assert.Equal(Decision.Cancel, filter.KeyDown(true, 0));
        Assert.Equal(Decision.Swallow, filter.KeyUp());
    }

    [Fact]
    public void Saved_toggle_hotkeys_are_kept_including_none()
    {
        var custom = JsonSerializer.Deserialize<Config>("{\"LongRecordHotkey\":\"Cmd+Shift+9\"}")!;
        Assert.Equal("Cmd+Shift+9", custom.LongRecordHotkey);

        // A config saved before the default existed holds "", and stays off.
        var off = JsonSerializer.Deserialize<Config>("{\"LongRecordHotkey\":\"\"}")!;
        Assert.Equal("", off.LongRecordHotkey);

        // A config without the key gets the default.
        var missing = JsonSerializer.Deserialize<Config>("{}")!;
        Assert.Equal(Config.DefaultToggleRecordHotkey, missing.LongRecordHotkey);
    }

    [Fact]
    public void Default_toggle_hotkey_differs_from_every_other_default()
    {
        var c = new Config();
        Assert.NotEqual("", c.LongRecordHotkey);
        Assert.DoesNotContain(c.LongRecordHotkey, new[] { c.ToggleRecordingHotkey, c.PauseResumeHotkey, c.OpenSettingsHotkey });
        // Not the browser's hard reload, which caused trouble before.
        Assert.NotEqual("Cmd+Shift+R", c.LongRecordHotkey);
        Assert.NotEqual("Ctrl+Shift+R", c.LongRecordHotkey);
    }

    [Theory]
    [InlineData("Ctrl+Option+R", true, "⌃⌥R")]
    [InlineData("Ctrl+Alt+R", false, "Ctrl+Alt+R")]
    [InlineData("cmd+shift+r", true, "⇧⌘R")]
    [InlineData("Shift+Ctrl+F5", false, "Ctrl+Shift+F5")]
    [InlineData("", true, "")]
    [InlineData(null, false, "")]
    public void Hotkeys_are_shown_the_platform_way(string? hotkey, bool mac, string expected)
    {
        Assert.Equal(expected, HotkeyText.Describe(hotkey, mac));
    }

    [Fact]
    public void Recording_bar_says_how_to_stop()
    {
        Assert.Equal("Recording — press ⌃⌥R to stop", ToggleRecord.RecordingStatus("Ctrl+Option+R", mac: true));
        Assert.Equal("Recording — press Ctrl+Alt+R to stop", ToggleRecord.RecordingStatus("Ctrl+Alt+R", mac: false));
        Assert.Equal("Recording — click ■ to stop", ToggleRecord.RecordingStatus("", mac: true));
    }
}
