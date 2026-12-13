using Lagoon.Services;
using Xunit;

namespace Lagoon.Tests;

public class TaskManagerTests
{
    private static TaskManager.Proc P(int pid, string name, double cpu = 0, long mem = 0,
        string title = "", bool window = false, bool self = false) =>
        new(pid, name, title, "", cpu, mem, 1, window, self, "Normal");

    [Fact]
    public void CpuPercentUsesDeltaAndCores()
    {
        // 1 core busy for the whole second on an 8-core machine = 12.5% of the machine
        Assert.Equal(12.5, TaskManager.CpuPercent(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1), 8), 3);
        Assert.Equal(50, TaskManager.CpuPercent(TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(1), 1), 3);
        Assert.Equal(0, TaskManager.CpuPercent(TimeSpan.Zero, TimeSpan.FromSeconds(1), 8));
        Assert.Equal(0, TaskManager.CpuPercent(TimeSpan.FromSeconds(1), TimeSpan.Zero, 8));
        Assert.Equal(100, TaskManager.CpuPercent(TimeSpan.FromSeconds(99), TimeSpan.FromSeconds(1), 1));
    }

    [Fact]
    public void FormatMemIsReadable()
    {
        Assert.Equal("512 KB", TaskManager.FormatMem(512 * 1024));
        Assert.Equal("123 MB", TaskManager.FormatMem(123L * 1024 * 1024));
        Assert.Equal("1.5 GB", TaskManager.FormatMem(1610612736));
    }

    [Fact]
    public void GroupsFoldSameNameAndAppsComeFirst()
    {
        var procs = new[]
        {
            P(1, "chrome", cpu: 5, mem: 100, title: "YouTube", window: true),
            P(2, "chrome", cpu: 3, mem: 50),
            P(3, "svchost", cpu: 40, mem: 10),
            P(4, "code", cpu: 1, mem: 200, title: "Lagoon", window: true),
        };
        var groups = TaskManager.GroupUp(procs, TaskManager.SortKey.Cpu, descending: true, "");
        Assert.Equal(3, groups.Count);
        Assert.True(groups[0].IsApp && groups[1].IsApp);
        Assert.Equal("chrome", groups[0].Name);
        Assert.Equal(2, groups[0].Count);
        Assert.Equal(8, groups[0].Cpu);
        Assert.Equal(150, groups[0].Mem);
        Assert.Equal("svchost", groups[2].Name);   // background last even with the most CPU
    }

    [Fact]
    public void SortAndSearchWork()
    {
        var procs = new[]
        {
            P(1, "beta", mem: 300), P(2, "alpha", mem: 100), P(3, "gamma", mem: 200, title: "My Window", window: true),
        };
        var byMem = TaskManager.GroupUp(procs, TaskManager.SortKey.Mem, descending: false, "");
        Assert.Equal("gamma", byMem[0].Name);       // app first
        Assert.Equal("alpha", byMem[1].Name);
        Assert.Equal("beta", byMem[2].Name);
        var found = TaskManager.GroupUp(procs, TaskManager.SortKey.Name, descending: false, "window");
        Assert.Single(found);
        Assert.Equal("gamma", found[0].Name);
        Assert.Empty(TaskManager.GroupUp(procs, TaskManager.SortKey.Name, false, "nope"));
    }

    [Fact]
    public void CriticalAndPainfulAreMarked()
    {
        Assert.True(TaskManager.IsCritical(P(4, "System")));
        Assert.True(TaskManager.IsCritical(P(500, "csrss")));
        Assert.False(TaskManager.IsCritical(P(600, "notepad")));
        Assert.True(TaskManager.IsPainful(P(700, "explorer")));
        Assert.True(TaskManager.IsPainful(P(800, "Lagoon", self: true)));
        Assert.False(TaskManager.IsPainful(P(900, "notepad")));
    }
}
