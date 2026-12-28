using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Lagoon.Services;

/// <summary>
/// Adds / removes the island's hooks in ~/.claude/settings.json.
/// Only ever touches entries whose command mentions claude-hook.sh (or the old .ps1 / --hook forms).
/// </summary>
public static class ClaudeHooks
{
    // PostToolUse only for the task list tools, in the background (async): Claude never waits for the island
    private static readonly string[] Events = ["PermissionRequest", "Notification", "Stop", "PostToolUse"];
    private const string PlanTools = "TaskCreate|TaskUpdate|TodoWrite";
    private const string Marker = "claude-hook.sh";

    private static string SettingsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude", "settings.json");

    // next to the bridge token in ~/.config/lagoon-linux, where Claude Code / Codex can read it
    internal static string ScriptPath => Path.Combine(Path.GetDirectoryName(ClaudeBridge.TokenPath)!, Marker);

    /// <summary>
    /// The hooks run Lagoon itself (--hook): fast, no shell script in between.
    /// When the process path is not a real binary (dotnet run), the generated
    /// claude-hook.sh (curl) is used instead.
    /// </summary>
    private static bool UseExe => Environment.ProcessPath is { } p
        && !Path.GetFileName(p).Equals("dotnet", StringComparison.OrdinalIgnoreCase)
        && File.Exists(LinuxEnv.SelfExe);

    /// <summary>The command a hook for this event runs.</summary>
    internal static string HookCommand(string evt, bool codex = false) => UseExe
        ? $"\"{LinuxEnv.SelfExe}\" --hook {evt}{(codex ? " --src codex" : "")}"
        : $"sh \"{ScriptPath}\" {evt}{(codex ? " codex" : "")}";

    /// <summary>One of the island's hook entries: the shell script, the old .ps1, or the binary.</summary>
    internal static bool IsOurs(string? text) => text != null &&
        (text.Contains(Marker, StringComparison.OrdinalIgnoreCase)
         || text.Contains("claude-hook.ps1", StringComparison.OrdinalIgnoreCase)
         || text.Contains("--hook", StringComparison.Ordinal) && text.Contains("agoon", StringComparison.OrdinalIgnoreCase));

    /// <summary>Write the curl fallback script next to the token (chmod +x).</summary>
    internal static void WriteScript()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ScriptPath)!);
        File.WriteAllText(ScriptPath, ScriptText, new UTF8Encoding(false));
        LinuxEnv.Chmod(ScriptPath, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    private static string ScriptText => $$"""
        #!/bin/sh
        # Lagoon hook for Claude Code / Codex: sends the agent's JSON to the island.
        # Usage: claude-hook.sh <Event> [codex]
        EVT="${1:-Notification}"
        SRC="claude"
        [ "$2" = "codex" ] && SRC="codex"
        TOKEN_FILE="{{ClaudeBridge.TokenPath}}"
        [ -f "$TOKEN_FILE" ] || TOKEN_FILE="$HOME/.lagoon/bridge.token"
        TOKEN="$(cat "$TOKEN_FILE" 2>/dev/null)"
        BODY="$(cat)"
        if [ "$EVT" = "PermissionRequest" ]; then
          TIMEOUT=115; PATH_PART="permission"
        else
          TIMEOUT=3; PATH_PART="notify"
        fi
        if [ -n "$TOKEN" ]; then
          ANSWER="$(printf '%s' "$BODY" | curl -s -m "$TIMEOUT" -X POST \
            -H "Content-Type: application/json" -H "X-Island-Token: $TOKEN" \
            --data-binary @- "http://localhost:{{ClaudeBridge.Port}}/$PATH_PART?src=$SRC")"
          [ "$EVT" = "PermissionRequest" ] && [ -n "$ANSWER" ] && printf '%s' "$ANSWER"
        fi
        [ "$SRC" = "codex" ] && [ "$EVT" = "Stop" ] && printf '{}'
        exit 0
        """;

    public static bool IsInstalled
    {
        get
        {
            try { return File.Exists(SettingsPath) && IsOurs(File.ReadAllText(SettingsPath)); }
            catch { return false; }
        }
    }

    /// <summary>Keep the installed hook script up to date with this version of the app.</summary>
    public static void RefreshScript()
    {
        bool claude = IsInstalled, codex = CodexHooks.IsInstalled;
        if (!claude && !codex) return;
        try
        {
            WriteScript();
            // hooks that run the script (up to 2.0.0) or another copy of Lagoon: point them at this one; hooks set up
            // before 2.0 have no PostToolUse, so the island can't show Claude's plan: add it
            if (claude && (InstalledCommand("Stop") != HookCommand("Stop") || !HasPlanHook())) { Install(); Log.Write("claude hooks: now " + HookCommand("<event>")); }
            if (codex && CodexHooks.InstalledCommand() != HookCommand("Stop", codex: true)) { CodexHooks.Install(); Log.Write("codex hooks: now " + HookCommand("<event>", codex: true)); }
        }
        catch (Exception e) { Log.Write("claude hooks: refresh failed: " + e.Message); }
    }

    public static void Install()
    {
        WriteScript();

        var root = Load();
        var hooks = root["hooks"] as JsonObject ?? new JsonObject();
        root["hooks"] = hooks;

        foreach (var evt in Events)
        {
            var list = hooks[evt] as JsonArray ?? new JsonArray();
            hooks[evt] = list;
            RemoveOurs(list);
            var hook = new JsonObject
            {
                ["type"] = "command",
                ["command"] = HookCommand(evt),
                ["timeout"] = evt == "PermissionRequest" ? 120 : 10,
            };
            var entry = new JsonObject();
            if (evt == "PostToolUse") { entry["matcher"] = PlanTools; hook["async"] = true; }
            entry["hooks"] = new JsonArray { hook };
            list.Add(entry);
        }
        Save(root);
    }

    /// <summary>The command our hook for <paramref name="evt"/> runs, as written in ~/.claude/settings.json.</summary>
    public static string? InstalledCommand(string evt) => OurCommand(Load()["hooks"]?[evt] as JsonArray, "command");

    /// <summary>Our entry's command in a list of hooks (Claude Code's and Codex's lists have the same shape).</summary>
    internal static string? OurCommand(JsonArray? list, string key) =>
        list?.SelectMany(e => (e?["hooks"] as JsonArray) ?? [])
            .Select(h => h?[key] is JsonValue v && v.TryGetValue<string>(out var c) ? c : null)
            .FirstOrDefault(IsOurs);

    /// <summary>The shell hooks run with on Linux (kept name from Windows).</summary>
    internal static string? GitBash() =>
        Environment.GetEnvironmentVariable("CLAUDE_CODE_GIT_BASH_PATH") is { Length: > 0 } set && File.Exists(set)
            ? set
            : LinuxEnv.Which("bash") ?? (File.Exists("/bin/sh") ? "/bin/sh" : null);

    /// <summary>
    /// Runs an installed hook command the way the agent does — through sh —
    /// with <paramref name="input"/> on stdin. Exit code (-1 = still running after 10 s), stderr, the shell used.
    /// </summary>
    public static async Task<(int Exit, string Stderr, string Shell)> RunAsync(string command, string input, bool gitBash)
    {
        var shell = GitBash() ?? "/bin/sh";
        var psi = new ProcessStartInfo
        {
            FileName = shell,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        psi.ArgumentList.Add("-c");
        psi.ArgumentList.Add(command);
        using var p = Process.Start(psi) ?? throw new InvalidOperationException("no process");
        var stderr = p.StandardError.ReadToEndAsync();
        var stdout = p.StandardOutput.ReadToEndAsync();
        await p.StandardInput.WriteAsync(input);
        p.StandardInput.Close();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        try { await p.WaitForExitAsync(cts.Token); }
        catch (OperationCanceledException)
        {
            try { p.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
            return (-1, "", "sh");
        }
        await stdout;
        return (p.ExitCode, (await stderr).Trim(), "sh");
    }

    private static bool HasPlanHook()
    {
        try { return Load()["hooks"] is JsonObject h && IsOurs(h["PostToolUse"]?.ToJsonString()); }
        catch (Exception e) { Log.Write("claude hooks: read: " + e.Message); return true; }
    }

    public static void Uninstall()
    {
        if (!File.Exists(SettingsPath)) return;
        var root = Load();
        if (root["hooks"] is not JsonObject hooks) return;
        foreach (var evt in Events)
        {
            if (hooks[evt] is not JsonArray list) continue;
            RemoveOurs(list);
            if (list.Count == 0) hooks.Remove(evt);
        }
        if (hooks.Count == 0) root.Remove("hooks");
        Save(root);
    }

    private static void RemoveOurs(JsonArray list)
    {
        for (int i = list.Count - 1; i >= 0; i--)
            if (IsOurs(list[i]?.ToJsonString()))
                list.RemoveAt(i);
    }

    private static JsonObject Load()
    {
        if (!File.Exists(SettingsPath)) return new JsonObject();
        var text = File.ReadAllText(SettingsPath);
        if (string.IsNullOrWhiteSpace(text)) return new JsonObject();
        return JsonNode.Parse(text, documentOptions: new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        }) as JsonObject ?? throw new InvalidDataException(L.T("settings.json не является JSON-объектом"));
    }

    private static void Save(JsonObject root)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        var backup = SettingsPath + ".before-lagoon";
        if (File.Exists(SettingsPath) && !File.Exists(backup)) File.Copy(SettingsPath, backup);
        File.WriteAllText(SettingsPath, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    }
}
