namespace Lagoon.Services;

/// <summary>
/// Notes and clipboard text to and from the phone, over the existing
/// @LagoonFiles_bot relay. The relay moves files, so text travels as a small
/// .txt with a telling name: the island sends «lagoon-note-….txt» /
/// «lagoon-clip-….txt» to the paired chat, and when such a file comes back
/// from the phone it is taken in as a note / put on the clipboard instead of
/// landing in the receive folder. Any other file is untouched.
/// </summary>
public static class PhoneSync
{
    public enum Kind { None, Note, Clip, Notify }

    public static string NoteFileName(DateTime at) => $"lagoon-note-{at:yyyyMMdd-HHmmss}.txt";
    public static string ClipFileName(DateTime at) => $"lagoon-clip-{at:yyyyMMdd-HHmmss}.txt";

    /// <summary>
    /// Split a phone notification text into title and body: the first line is the title
    /// (an optional "App: " prefix stays in it), the rest is the body.
    /// </summary>
    public static (string Title, string Body) ParseNotify(string text)
    {
        var lines = text.Trim().Split('\n', 2);
        return lines.Length == 1
            ? (lines[0].Trim(), "")
            : (lines[0].Trim(), lines[1].Trim());
    }

    /// <summary>What a received file is for the island, by its name.</summary>
    public static Kind Classify(string? fileName)
    {
        var name = System.IO.Path.GetFileName(fileName ?? "").ToLowerInvariant();
        if (!name.EndsWith(".txt")) return Kind.None;
        if (name.StartsWith("lagoon-note")) return Kind.Note;
        if (name.StartsWith("lagoon-clip")) return Kind.Clip;
        if (name.StartsWith("lagoon-notify")) return Kind.Notify;
        return Kind.None;
    }
}
