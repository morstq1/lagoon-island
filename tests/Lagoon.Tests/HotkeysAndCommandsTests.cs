using System.IO;
using System.Text.Json;
using Lagoon.Services;
using Xunit;

namespace Lagoon.Tests;

public class HotkeyTests
{
    [Theory]
    [InlineData("Ctrl+Alt+I", "Ctrl+Alt+I")]
    [InlineData("alt+space", "Alt+Space")]
    [InlineData("control+shift+f5", "Ctrl+Shift+F5")]
    [InlineData("Shift+Ctrl+Alt+Win+Delete", "Ctrl+Alt+Shift+Win+Delete")]
    [InlineData("Ctrl+Alt+1", "Ctrl+Alt+1")]
    [InlineData("Alt+Q", "Alt+Q")]
    [InlineData("Ctrl+Shift+Space", "Ctrl+Shift+Space")]
    [InlineData("Ctrl+Alt+;", "Ctrl+Alt+;")]
    [InlineData("Ctrl+Alt+Plus", "Ctrl+Alt+=")]
    [InlineData("Win+E", "Win+E")]
    [InlineData(" Ctrl + Alt + R ", "Ctrl+Alt+R")]
    public void ShortcutsParseAndFormatCanonically(string stored, string shown)
    {
        Assert.True(Hotkey.TryParse(stored, out var hk));
        Assert.Equal(shown, hk.Format());
        Assert.Equal(shown, Hotkeys.Normalize(stored));
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("I")]               // a bare key would break typing everywhere
    [InlineData("Ctrl")]            // modifiers only
    [InlineData("Ctrl+Alt")]        // Alt is a modifier, not the key
    [InlineData("Ctrl+Ctrl+I")]
    [InlineData("Ctrl+Esc")]        // Esc cancels the capture
    [InlineData("Ctrl+CapsLock")]
    [InlineData("Banana+I")]
    [InlineData("Ctrl+Banana")]
    [InlineData("Ctrl+I+J")]
    public void UnusableShortcutsDoNotParse(string? stored)
    {
        Assert.False(Hotkey.TryParse(stored, out _));
        Assert.Equal("", Hotkeys.Normalize(stored));
    }

    [Fact]
    public void TheDefaultsAreTheShortcutsLagoonAlwaysHad()
    {
        var s = new Settings();
        Assert.Equal("Ctrl+Alt+I", s.HideHotkey);
        Assert.Equal("Ctrl+Alt+O", s.OpenHotkey);
        Assert.Equal("Ctrl+Alt+S", s.ScreenshotHotkey);
        Assert.Equal("Ctrl+Alt+R", s.RecordHotkey);
        Assert.Equal("Ctrl+Alt+T", s.ThemeHotkey);
        Assert.Equal("Alt+Space", s.CommandHotkey);
        Assert.Empty(s.CustomCommands);
    }

    private static (string, string?)[] Others(params (string, string?)[] rows) => rows;

    [Fact]
    public void ACombinationAnotherActionUsesConflicts()
    {
        var others = Others(("hide", "Ctrl+Alt+I"), ("screenshot", "Ctrl+Alt+S"), ("command", "Alt+Space"));
        Assert.Equal("screenshot", Hotkeys.FindConflict("theme", "Ctrl+Alt+S", others));
        Assert.Equal("hide", Hotkeys.FindConflict("theme", "control+alt+i", others));
        Assert.Null(Hotkeys.FindConflict("theme", "Ctrl+Alt+T", others));
        Assert.Null(Hotkeys.FindConflict("screenshot", "Ctrl+Alt+S", others));   // its own current one
        Assert.Null(Hotkeys.FindConflict("theme", "", others));                  // turning off never conflicts
    }

    [Fact]
    public void TheCommandBarsSpareShortcutCountsOnBothSides()
    {
        // while the command bar sits on Alt+Space it also takes Ctrl+Alt+Space
        var others = Others(("command", "Alt+Space"), ("hide", "Ctrl+Alt+I"));
        Assert.Equal("command", Hotkeys.FindConflict("theme", "Ctrl+Alt+Space", others));
        Assert.Equal("command", Hotkeys.FindConflict("theme", "Alt+Space", others));
        // and moving the command bar onto Alt+Space clashes with whoever holds the spare
        var spareTaken = Others(("theme", "Ctrl+Alt+Space"), ("hide", "Ctrl+Alt+I"));
        Assert.Equal("theme", Hotkeys.FindConflict("command", "Alt+Space", spareTaken));
        Assert.Null(Hotkeys.FindConflict("command", "Ctrl+Shift+Space", spareTaken));
    }

    [Fact]
    public void CapturedKeysAreCheckedBeforeTheyBecomeShortcuts()
    {
        Assert.True(Hotkey.IsUsable(Hotkey.Control | Hotkey.Alt, 0x49));   // Ctrl+Alt+I
        Assert.False(Hotkey.IsUsable(0, 0x49));                            // no modifier
        Assert.False(Hotkey.IsUsable(Hotkey.Control, 0x1B));               // Esc
        Assert.False(Hotkey.IsUsable(Hotkey.Control, 0x11));               // Ctrl itself
        Assert.False(Hotkey.IsUsable(Hotkey.Alt, 0x14));                   // Caps Lock
    }
}

public class CustomCommandTests
{
    private static (CustomCommandKind, string) Classify(string value, string[]? onDisk = null, string[]? folders = null) =>
        CustomCommands.Classify(value,
            exists: p => onDisk?.Contains(p) == true,
            isFolder: p => folders?.Contains(p) == true);

    [Theory]
    [InlineData("https://example.com/page", CustomCommandKind.Website, "https://example.com/page")]
    [InlineData("http://example.com", CustomCommandKind.Website, "http://example.com/")]
    [InlineData("example.com", CustomCommandKind.Website, "https://example.com")]
    [InlineData("www.example.com/news", CustomCommandKind.Website, "https://www.example.com/news")]
    [InlineData("sub.example.co.uk:8080/x", CustomCommandKind.Website, "https://sub.example.co.uk:8080/x")]
    [InlineData(@"C:\Programs\app.exe", CustomCommandKind.Program, @"C:\Programs\app.exe")]
    [InlineData("notepad.exe", CustomCommandKind.Program, "notepad.exe")]
    [InlineData("notepad", CustomCommandKind.Program, "notepad")]
    [InlineData(@"C:\Users\me\Documents", CustomCommandKind.Folder, @"C:\Users\me\Documents")]
    [InlineData(@"C:\Users\me\Documents\", CustomCommandKind.Folder, @"C:\Users\me\Documents\")]
    [InlineData(@"D:\notes\todo.txt", CustomCommandKind.File, @"D:\notes\todo.txt")]
    [InlineData("todo.txt", CustomCommandKind.File, "todo.txt")]
    [InlineData("\"C:\\My Files\\a b.pdf\"", CustomCommandKind.File, @"C:\My Files\a b.pdf")]
    [InlineData("", CustomCommandKind.Unknown, "")]
    [InlineData("steam://run/123", CustomCommandKind.Unknown, "steam://run/123")]
    public void TheKindIsWorkedOutFromTheValue(string value, CustomCommandKind kind, string target)
    {
        var (got, gotTarget) = Classify(value);
        Assert.Equal(kind, got);
        Assert.Equal(target, gotTarget);
    }

    [Fact]
    public void WhatIsOnDiskWinsOverGuessing()
    {
        // "example.com" the folder on disk, not the site; an existing .txt is a file, an .exe a program
        Assert.Equal(CustomCommandKind.Folder, Classify(@"C:\example.com", [@"C:\example.com"], [@"C:\example.com"]).Item1);
        Assert.Equal(CustomCommandKind.File, Classify(@"C:\a.txt", [@"C:\a.txt"]).Item1);
        Assert.Equal(CustomCommandKind.Program, Classify(@"C:\a.exe", [@"C:\a.exe"]).Item1);
    }

    [Fact]
    public void EmptyFieldsAreNotSavedAndNamesMatchByTyping()
    {
        Assert.False(CustomCommands.IsValid("", "example.com"));
        Assert.False(CustomCommands.IsValid("почта", "  "));
        Assert.False(CustomCommands.IsValid(null, null));
        Assert.True(CustomCommands.IsValid("почта", "example.com"));

        var command = new CustomCommand { Name = "Почта", Value = "example.com" };
        Assert.True(CustomCommands.Matches(command, "поч"));
        Assert.True(CustomCommands.Matches(command, "ОЧТ"));
        Assert.False(CustomCommands.Matches(command, "музыка"));
        Assert.False(CustomCommands.Matches(command, ""));
    }
}

public class LangTests
{
    [Fact]
    public void EveryLanguageHasTheSameKeys()
    {
        var assembly = typeof(Settings).Assembly;
        var tables = assembly.GetManifestResourceNames()
            .Where(n => n.StartsWith("Lagoon.Assets.lang.") && n.EndsWith(".json"))
            .ToDictionary(n => n, n =>
            {
                using var stream = assembly.GetManifestResourceStream(n)!;
                return JsonSerializer.Deserialize<Dictionary<string, string>>(stream)!;
            });
        Assert.Equal(6, tables.Count);   // en, uk, de, es, pt, zh — Russian is the source text
        var first = tables.First();
        foreach (var (name, table) in tables)
        {
            Assert.True(first.Value.Keys.ToHashSet().SetEquals(table.Keys),
                $"{name} and {first.Key} have different keys: " +
                string.Join(", ", first.Value.Keys.Except(table.Keys).Concat(table.Keys.Except(first.Value.Keys)).Take(5)));
            Assert.All(table, pair => Assert.False(string.IsNullOrWhiteSpace(pair.Value), $"{name}: empty translation for '{pair.Key}'"));
        }
    }
}
