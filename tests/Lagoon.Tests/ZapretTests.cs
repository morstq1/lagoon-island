using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Lagoon.Services;
using Xunit;

namespace Lagoon.Tests;

public class ZapretTests
{
    [Fact]
    public void StrategiesSortGeneralThenAltByNumber()
    {
        var names = new[]
        {
            "general (ALT11).bat", "service.bat", "general (ALT2).bat", "general.bat",
            "general (ALT).bat", "general (FAKE TLS AUTO).bat", "general (ALT10).bat",
            "general (SIMPLE FAKE).bat", "notes.txt",
        };
        var got = Zapret.StrategiesIn(names).Select(s => s.Name).ToList();
        Assert.Equal(
            ["general", "general (ALT)", "general (ALT2)", "general (ALT10)", "general (ALT11)",
             "general (FAKE TLS AUTO)", "general (SIMPLE FAKE)"],
            got);
    }

    [Fact]
    public void ServiceBatIsNeverAStrategy()
    {
        Assert.Empty(Zapret.StrategiesIn(["service.bat", "service2.bat"]));
    }

    [Fact]
    public void FolderFromWinwsPathFindsTheRoot()
    {
        Assert.Equal(@"C:\zapret", Zapret.FolderFromWinwsPath("\"C:\\zapret\\bin\\winws.exe\" --wf-tcp=80"));
        Assert.Equal(@"D:\tools\zapret-discord-youtube",
            Zapret.FolderFromWinwsPath(@"D:\tools\zapret-discord-youtube\bin\winws.exe"));
        Assert.Null(Zapret.FolderFromWinwsPath(@"C:\Windows\notepad.exe"));
        Assert.Null(Zapret.FolderFromWinwsPath(null));
    }

    [Fact]
    public void IsZapretFolderNeedsServiceBatWinwsAndAStrategy()
    {
        var root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "lagoon-zapret-" + Guid.NewGuid().ToString("N")));
        try
        {
            Assert.False(Zapret.IsZapretFolder(root.FullName));
            File.WriteAllText(Path.Combine(root.FullName, "service.bat"), "@echo off");
            Directory.CreateDirectory(Path.Combine(root.FullName, "bin"));
            File.WriteAllText(Path.Combine(root.FullName, "bin", "winws.exe"), "");
            Assert.False(Zapret.IsZapretFolder(root.FullName));   // no strategy yet
            File.WriteAllText(Path.Combine(root.FullName, "general (ALT11).bat"), "@echo off");
            Assert.True(Zapret.IsZapretFolder(root.FullName));
            Assert.False(Zapret.IsZapretFolder(null));
            Assert.False(Zapret.IsZapretFolder(Path.Combine(root.FullName, "nope")));
        }
        finally { root.Delete(recursive: true); }
    }

    [Fact]
    public void ParseWinwsArgsSubstitutesPathsAndGameFilter()
    {
        var bat = """
            @echo off
            cd /d "%~dp0"
            call service.bat load_game_filter
            set "BIN=%~dp0bin\"
            set "LISTS=%~dp0lists\"
            start "zapret: general (ALT11)" /min "%BIN%winws.exe" --wf-tcp=80,443,%GameFilterTCP% --wf-udp=443,%GameFilterUDP% ^
            --filter-udp=443 --hostlist="%LISTS%list-general.txt" --dpi-desync=fake --new ^
            --filter-tcp=443 --dpi-desync-fake-tls="%BIN%tls_clienthello_www_google_com.bin"
            """;
        var args = Zapret.ParseWinwsArgs(bat, @"C:\zapret", "1024-65535", "12");
        Assert.StartsWith("--wf-tcp=80,443,1024-65535 --wf-udp=443,12", args);
        Assert.Contains("--hostlist=\"C:\\zapret\\lists\\list-general.txt\"", args);
        Assert.Contains("--dpi-desync-fake-tls=\"C:\\zapret\\bin\\tls_clienthello_www_google_com.bin\"", args);
        Assert.DoesNotContain("%", args);
        Assert.DoesNotContain("start", args);
    }

    [Fact]
    public void GameFilterRoundTripsModesAndKeepsCustomRanges()
    {
        var root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "lagoon-zapret-" + Guid.NewGuid().ToString("N")));
        try
        {
            Assert.Equal(Zapret.GameMode.Disabled, Zapret.ReadGameFilter(root.FullName).Mode);
            Zapret.WriteGameFilter(root.FullName, Zapret.GameMode.Tcp);
            var (mode, tcp, udp) = Zapret.ReadGameFilter(root.FullName);
            Assert.Equal(Zapret.GameMode.Tcp, mode);
            Assert.Equal("1024-65535", tcp);
            Assert.Equal("12", udp);

            // a custom range the user set in service.bat survives a mode change
            File.WriteAllText(Path.Combine(root.FullName, "utils", "game_filter.enabled"),
                "mode=tcp\r\ntcp=27015-27050\r\nudp=12\r\n");
            Zapret.WriteGameFilter(root.FullName, Zapret.GameMode.TcpUdp);
            (mode, tcp, udp) = Zapret.ReadGameFilter(root.FullName);
            Assert.Equal(Zapret.GameMode.TcpUdp, mode);
            Assert.Equal("27015-27050", tcp);
            Assert.Equal("1024-65535", udp);
        }
        finally { root.Delete(recursive: true); }
    }

    [Fact]
    public void IpsetModesFollowTheServiceBatFileSemantics()
    {
        var root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "lagoon-zapret-" + Guid.NewGuid().ToString("N")));
        try
        {
            var lists = Directory.CreateDirectory(Path.Combine(root.FullName, "lists"));
            var active = Path.Combine(lists.FullName, "ipset-all.txt");
            File.WriteAllText(active, "1.2.3.0/24\r\n5.6.0.0/16\r\n");
            Assert.Equal(Zapret.IpsetMode.Loaded, Zapret.ReadIpsetMode(root.FullName));

            Zapret.WriteIpsetMode(root.FullName, Zapret.IpsetMode.None);
            Assert.Equal(Zapret.IpsetMode.None, Zapret.ReadIpsetMode(root.FullName));
            Assert.True(File.Exists(active + ".backup"));

            Zapret.WriteIpsetMode(root.FullName, Zapret.IpsetMode.Loaded);
            Assert.Equal(Zapret.IpsetMode.Loaded, Zapret.ReadIpsetMode(root.FullName));
            Assert.Contains("1.2.3.0/24", File.ReadAllText(active));

            Zapret.WriteIpsetMode(root.FullName, Zapret.IpsetMode.Any);
            Assert.Equal(Zapret.IpsetMode.Any, Zapret.ReadIpsetMode(root.FullName));
        }
        finally { root.Delete(recursive: true); }
    }
}
