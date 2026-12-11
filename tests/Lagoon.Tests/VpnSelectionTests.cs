using Lagoon.Services;
using Xunit;

namespace Lagoon.Tests;

public class VpnSelectionTests
{
    private const string Start = @"C:\Users\u\AppData\Roaming\Microsoft\Windows\Start Menu\Programs\";

    private static List<VpnSelection.App> Installed(params string[] shortcuts) =>
        VpnSelection.MatchInstalled(shortcuts.Select(s => Start + s));

    [Fact]
    public void SotaIsFoundByItsShortcutSpellings()
    {
        Assert.Equal("Sota VPN", Assert.Single(Installed("Sota VPN.lnk")).Name);
        Assert.Equal("Sota VPN", Assert.Single(Installed("SotaVPN.lnk")).Name);
        Assert.Equal("Sota VPN", Assert.Single(Installed(@"Sota VPN\Sota VPN.lnk")).Name);
        Assert.Equal("Sota", Assert.Single(Installed("Sota.lnk")).Name);
        Assert.Equal("Sota", Assert.Single(Installed(@"Sota\Sota.lnk")).Name);
    }

    [Fact]
    public void OneShortcutIsNeverTwoApps()
    {
        // "Sota VPN" also starts with "Sota", and "AmneziaVPN" with "Amnezia": one entry each
        Assert.Single(Installed("Sota VPN.lnk"));
        Assert.Equal("AmneziaVPN", Assert.Single(Installed("AmneziaVPN.lnk")).Name);
        Assert.Equal("Amnezia", Assert.Single(Installed("Amnezia.lnk")).Name);
    }

    [Fact]
    public void UninstallersAndLookalikesDoNotMatch()
    {
        Assert.Empty(Installed("Sota VPN Uninstall.lnk", "Uninstall Happ.lnk", "Sotavento.lnk", "Happiness.lnk"));
    }

    [Fact]
    public void AutoKeepsTheOldPriority()
    {
        var installed = Installed("Sota VPN.lnk", "Hiddify.lnk", "Happ.lnk");
        Assert.Equal(["Happ", "Hiddify", "Sota VPN"], installed.Select(a => a.Name));
        var pick = VpnSelection.Choose(installed, chosenName: "", chosenPath: "", chosenFileExists: false);
        Assert.Equal("Happ", pick.App?.Name);
        Assert.False(pick.FellBack);
    }

    [Fact]
    public void AHandPickedAppBeatsAuto()
    {
        var installed = Installed("Happ.lnk", "Sota VPN.lnk");
        var pick = VpnSelection.Choose(installed, "Sota VPN", "", chosenFileExists: false);
        Assert.Equal("Sota VPN", pick.App?.Name);
        Assert.EndsWith("Sota VPN.lnk", pick.App?.Path);
        Assert.False(pick.FellBack);
    }

    [Fact]
    public void AHandPickedFileBeatsAutoAndKeepsItsName()
    {
        var installed = Installed("Happ.lnk");
        var pick = VpnSelection.Choose(installed, "My VPN", @"D:\Apps\myvpn.exe", chosenFileExists: true);
        Assert.Equal("My VPN", pick.App?.Name);
        Assert.Equal(@"D:\Apps\myvpn.exe", pick.App?.Path);
        // no saved name: the file's own
        Assert.Equal("myvpn", VpnSelection.Choose(installed, "", @"D:\Apps\myvpn.exe", true).App?.Name);
    }

    [Fact]
    public void AVanishedPickFallsBackToAutoAndSaysSo()
    {
        var installed = Installed("Happ.lnk");
        var byName = VpnSelection.Choose(installed, "Sota VPN", "", chosenFileExists: false);
        Assert.Equal("Happ", byName.App?.Name);
        Assert.True(byName.FellBack);

        var byFile = VpnSelection.Choose(installed, "Sota", @"D:\Apps\Sota.exe", chosenFileExists: false);
        Assert.Equal("Happ", byFile.App?.Name);
        Assert.True(byFile.FellBack);

        var nothingLeft = VpnSelection.Choose([], "Sota VPN", "", chosenFileExists: false);
        Assert.Null(nothingLeft.App);
        Assert.True(nothingLeft.FellBack);
    }

    [Fact]
    public void TheChosenProfileIsTheServerAndAVanishedOneFallsBack()
    {
        string[] profiles = ["Work", "Home"];
        Assert.Equal(("Home", false), VpnSelection.ChooseProfile(profiles, "Home"));
        Assert.Equal(("Work", false), VpnSelection.ChooseProfile(profiles, ""));
        Assert.Equal(("Work", true), VpnSelection.ChooseProfile(profiles, "Old server"));
        Assert.Equal((null, true), VpnSelection.ChooseProfile([], "Home"));
        Assert.Equal((null, false), VpnSelection.ChooseProfile([], ""));
    }

    [Fact]
    public void AHandPickedAppWinsOverWindowsProfilesButAFallbackDoesNot()
    {
        // picked and present: the tile opens it, profiles or not
        Assert.Equal(VpnSelection.Mode.App, VpnSelection.EffectiveMode(manual: true, fellBack: false, profileCount: 2, hasApp: true));
        // picked but gone: back to Auto, where a Windows profile comes first
        Assert.Equal(VpnSelection.Mode.Profile, VpnSelection.EffectiveMode(manual: true, fellBack: true, profileCount: 2, hasApp: true));
        Assert.Equal(VpnSelection.Mode.App, VpnSelection.EffectiveMode(manual: true, fellBack: true, profileCount: 0, hasApp: true));
        // Auto, as before
        Assert.Equal(VpnSelection.Mode.Profile, VpnSelection.EffectiveMode(manual: false, fellBack: false, profileCount: 1, hasApp: true));
        Assert.Equal(VpnSelection.Mode.App, VpnSelection.EffectiveMode(manual: false, fellBack: false, profileCount: 0, hasApp: true));
        Assert.Equal(VpnSelection.Mode.None, VpnSelection.EffectiveMode(manual: false, fellBack: false, profileCount: 0, hasApp: false));
    }
}
