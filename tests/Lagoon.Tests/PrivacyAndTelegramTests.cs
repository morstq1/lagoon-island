using Lagoon.Services;
using Xunit;

namespace Lagoon.Tests;

public class PrivacyAndTelegramTests
{
    [Theory]
    [InlineData("Telegram Desktop", null)]
    [InlineData("Telegram", "TelegramMessengerLLP.TelegramDesktop_x!App")]
    [InlineData("", "Telegram.TelegramDesktop")]
    [InlineData("Телеграм", null)]
    [InlineData("Messages", "TelegramMessengerLLP.TelegramDesktop_x!App")]
    public void TelegramIdentityIsRecognised(string display, string? id)
    {
        Assert.True(NotificationMirror.IsTelegram(display, id));
        Assert.True(NotificationMirror.IsMessenger(display, id));
    }

    [Fact]
    public void OtherAppsAreNotTelegram()
    {
        Assert.False(NotificationMirror.IsTelegram("Discord", "Discord.App"));
        Assert.False(NotificationMirror.IsMessenger("Calculator", "Microsoft.WindowsCalculator"));
    }

    [Fact]
    public void VisualisationDoesNotNeedAnAudioDevice()
    {
        using var v = new AudioVisualizer();
        v.Frame(1);
        Assert.All(v.Bands, x => Assert.Equal(0f, x));
        v.Start();
        v.Frame(.8f);
        Assert.All(v.Bands, x => Assert.InRange(x, .01f, 1f));
        v.Stop();
        Assert.All(v.Bands, x => Assert.Equal(0f, x));
    }

    [Fact]
    public void IdleMicStateCanBeReadWithoutInitialisingAudio()
    {
        var a = new AudioService();
        Assert.Null(a.MicMuted);
        Assert.False(new Settings().RecordMicrophone);
        Assert.False(new Settings().DetectDiscordCall);
    }
}

public class NotchGeometryTests
{
    [Theory]
    [InlineData(ScreenEdge.Top)]
    [InlineData(ScreenEdge.Bottom)]
    [InlineData(ScreenEdge.Left)]
    [InlineData(ScreenEdge.Right)]
    public void NotchTouchesTheChosenEdge(ScreenEdge edge)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                const double w = 220, h = 36;
                var g = MainWindow.NotchGeometry(w, h, 18, edge);
                var b = g.Bounds;
                Assert.True(g.FillContains(new System.Windows.Point(w / 2, h / 2)));
                double actual = edge switch
                {
                    ScreenEdge.Top => b.Top, ScreenEdge.Bottom => b.Bottom,
                    ScreenEdge.Left => b.Left, _ => b.Right,
                };
                Assert.Equal(edge == ScreenEdge.Bottom ? h : edge == ScreenEdge.Right ? w : 0, actual, 3);
            }
            catch (Exception ex) { error = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error != null) throw error;
    }
}
