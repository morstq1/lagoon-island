using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;

namespace Lagoon.Services;

/// <summary>
/// The sound output devices (speakers, headphones, a monitor…) and switching the Windows default
/// between them in one click.
///
/// Render endpoints only, ever: capture devices are not enumerated here at all (the microphone is
/// not this feature's business, and merely opening capture endpoints is what antivirus flagged).
///
/// Listing is documented Core Audio (MMDeviceEnumerator). Setting the default is not: Windows has
/// no public API for it, so — like SoundSwitch, EarTrumpet and every other switcher — this uses
/// the undocumented IPolicyConfig COM interface of the audio policy service. It has been stable
/// since Windows 7, but because it is undocumented every call's HRESULT is checked, the result is
/// verified by reading the default back, and a refusal is reported to the user honestly instead
/// of pretending the switch happened.
///
/// Call from a background thread: each call makes its own enumerator there, so nothing marshals
/// back to the UI thread and the island never waits on the audio stack.
/// </summary>
public static class AudioOutput
{
    public sealed record Device(string Id, string Name, bool IsDefault);

    public enum Kind { Headphones, Speakers }

    /// <summary>Active output devices, in Windows' order, the current default (multimedia role) marked.</summary>
    public static List<Device> List()
    {
        var found = new List<Device>();
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            string defaultId = "";
            try
            {
                using var current = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
                defaultId = current.ID;
            }
            catch { /* no default at all: the list still shows what exists, unmarked */ }
            foreach (var dev in enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
            {
                using (dev)
                {
                    try { found.Add(new Device(dev.ID, dev.FriendlyName ?? "", dev.ID == defaultId)); }
                    catch { /* the device went away mid-list */ }
                }
            }
        }
        catch (Exception ex) { Log.Write("audio output: list: " + ex.GetType().Name + ": " + ex.Message); }
        return Normalize(found);
    }

    /// <summary>Pure: drop nameless/id-less rows and duplicates (the same endpoint can be listed twice).</summary>
    public static List<Device> Normalize(IEnumerable<Device> devices)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<Device>();
        foreach (var d in devices)
        {
            if (string.IsNullOrWhiteSpace(d.Id) || string.IsNullOrWhiteSpace(d.Name)) continue;
            if (!seen.Add(d.Id)) continue;
            result.Add(d with { Name = d.Name.Trim() });
        }
        return result;
    }

    private static readonly string[] HeadphoneWords =
        ["headphone", "headset", "earbud", "earphone", "airpods", "buds", "наушник", "гарнитур", "вкладыш"];
    private static readonly string[] SpeakerWords =
        ["speaker", "колонк", "динамик", "акустик"];

    /// <summary>
    /// Pure: the device a typed «наушники» / «колонки» means, by its Windows name. A matching
    /// device that is not the current default wins (the user asked to switch); if the only match
    /// already is the default, that one is returned so the caller can say so. Null = no match.
    /// </summary>
    public static Device? PickByKind(IReadOnlyList<Device> devices, Kind kind)
    {
        var words = kind == Kind.Headphones ? HeadphoneWords : SpeakerWords;
        var matches = devices.Where(d => words.Any(w => d.Name.Contains(w, StringComparison.OrdinalIgnoreCase))).ToList();
        return matches.FirstOrDefault(d => !d.IsDefault) ?? matches.FirstOrDefault();
    }

    /// <summary>
    /// Make <paramref name="deviceId"/> the default output for every role (console, multimedia,
    /// communications), so music, games and calls all move together — the same thing the Windows
    /// quick-settings switch does. Verified by reading the multimedia default back.
    /// </summary>
    public static (bool Ok, string Error) SetDefault(string deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId)) return (false, "empty device id");
        object? client = null;
        try
        {
            client = new PolicyConfigClient();
            var policy = (IPolicyConfig)client;
            var failures = new List<string>();
            foreach (var role in new[] { Role.Console, Role.Multimedia, Role.Communications })
            {
                int hr = policy.SetDefaultEndpoint(deviceId, role);
                if (hr != 0) failures.Add($"{role}: 0x{hr:X8}");
            }
            // trust, but verify: the multimedia default must now be the chosen device
            using var enumerator = new MMDeviceEnumerator();
            using var current = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            if (string.Equals(current.ID, deviceId, StringComparison.OrdinalIgnoreCase))
            {
                if (failures.Count > 0)
                    Log.Write("audio output: switched, but some roles refused: " + string.Join(", ", failures));
                return (true, "");
            }
            string error = failures.Count > 0 ? string.Join(", ", failures) : "default did not change";
            Log.Write("audio output: switch refused: " + error);
            return (false, error);
        }
        catch (Exception ex)
        {
            Log.Write("audio output: switch: " + ex.GetType().Name + ": " + ex.Message);
            return (false, ex.GetType().Name);
        }
        finally
        {
            if (client != null) try { Marshal.ReleaseComObject(client); } catch { /* already gone */ }
        }
    }

    // ------------------------------------------------------------------ IPolicyConfig (undocumented)

    [ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")]
    private class PolicyConfigClient { }

    /// <summary>
    /// The audio policy service's interface, in vtable order. Only SetDefaultEndpoint is called;
    /// the methods before it exist so the slot numbers line up. PreserveSig keeps the HRESULTs
    /// as return values instead of exceptions, so a refusal can be reported, not thrown.
    /// </summary>
    [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPolicyConfig
    {
        [PreserveSig] int GetMixFormat([MarshalAs(UnmanagedType.LPWStr)] string deviceId, out IntPtr format);
        [PreserveSig] int GetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string deviceId, int isDefault, out IntPtr format);
        [PreserveSig] int ResetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string deviceId);
        [PreserveSig] int SetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string deviceId, IntPtr endpointFormat, IntPtr mixFormat);
        [PreserveSig] int GetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string deviceId, int isDefault, out long defaultPeriod, out long minimumPeriod);
        [PreserveSig] int SetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string deviceId, IntPtr period);
        [PreserveSig] int GetShareMode([MarshalAs(UnmanagedType.LPWStr)] string deviceId, out IntPtr mode);
        [PreserveSig] int SetShareMode([MarshalAs(UnmanagedType.LPWStr)] string deviceId, IntPtr mode);
        [PreserveSig] int GetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string deviceId, IntPtr key, out IntPtr value);
        [PreserveSig] int SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string deviceId, IntPtr key, IntPtr value);
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string deviceId, Role role);
        [PreserveSig] int SetEndpointVisibility([MarshalAs(UnmanagedType.LPWStr)] string deviceId, int visible);
    }
}
