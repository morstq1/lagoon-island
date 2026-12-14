using System.IO;
using Lagoon.Services;
using Xunit;

namespace Lagoon.Tests;

public class FolderWidgetTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "lagoon-folder-widget-" + Guid.NewGuid().ToString("N"));

    public FolderWidgetTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* temp litter is harmless */ }
    }

    private void File(string name) => System.IO.File.WriteAllText(Path.Combine(_dir, name), "x");

    [Fact]
    public void No_folder_chosen_is_its_own_state()
    {
        Assert.Equal(FolderWidgetStatus.NotChosen, FolderWidgetFiles.Scan(null).Status);
        Assert.Equal(FolderWidgetStatus.NotChosen, FolderWidgetFiles.Scan("").Status);
        Assert.Equal(FolderWidgetStatus.NotChosen, FolderWidgetFiles.Scan("   ").Status);
        Assert.Empty(FolderWidgetFiles.Scan(null).Entries);
    }

    [Fact]
    public void A_deleted_folder_is_unavailable_not_a_crash()
    {
        string gone = Path.Combine(_dir, "была и нет");
        var listing = FolderWidgetFiles.Scan(gone);
        Assert.Equal(FolderWidgetStatus.Unavailable, listing.Status);
        Assert.Empty(listing.Entries);
        Assert.Equal(0, listing.Total);
        // a file where a folder is expected is unavailable too
        File("файл.txt");
        Assert.Equal(FolderWidgetStatus.Unavailable, FolderWidgetFiles.Scan(Path.Combine(_dir, "файл.txt")).Status);
    }

    [Fact]
    public void An_empty_folder_is_ok_and_empty()
    {
        var listing = FolderWidgetFiles.Scan(_dir);
        Assert.Equal(FolderWidgetStatus.Ok, listing.Status);
        Assert.Empty(listing.Entries);
        Assert.Equal(0, listing.Total);
        Assert.False(listing.TotalIsLowerBound);
    }

    [Fact]
    public void Subfolders_first_then_files_by_name()
    {
        File("бета.txt");
        File("Альфа.txt");
        File("гамма.txt");
        Directory.CreateDirectory(Path.Combine(_dir, "Ящик"));
        Directory.CreateDirectory(Path.Combine(_dir, "архив"));
        var listing = FolderWidgetFiles.Scan(_dir);
        Assert.Equal(FolderWidgetStatus.Ok, listing.Status);
        Assert.Equal(5, listing.Total);
        Assert.Equal(["архив", "Ящик", "Альфа.txt", "бета.txt", "гамма.txt"],
                     listing.Entries.Select(e => e.Name));
        Assert.True(listing.Entries[0].IsFolder);
        Assert.False(listing.Entries[2].IsFolder);
        Assert.Equal(Path.Combine(_dir, "Альфа.txt"), listing.Entries[2].Path);
    }

    [Fact]
    public void Hidden_and_system_things_stay_out_like_in_explorer()
    {
        File("видимый.txt");
        File("скрытый.txt");
        System.IO.File.SetAttributes(Path.Combine(_dir, "скрытый.txt"), FileAttributes.Hidden);
        var listing = FolderWidgetFiles.Scan(_dir);
        Assert.Equal(["видимый.txt"], listing.Entries.Select(e => e.Name));
    }

    [Fact]
    public void Only_the_top_level_is_read()
    {
        string sub = Path.Combine(_dir, "внутри");
        Directory.CreateDirectory(sub);
        System.IO.File.WriteAllText(Path.Combine(sub, "глубоко.txt"), "x");
        var listing = FolderWidgetFiles.Scan(_dir);
        Assert.Equal(["внутри"], listing.Entries.Select(e => e.Name));
    }

    [Fact]
    public void Display_name_is_the_folders_own()
    {
        Assert.Equal("Документы", FolderWidgetFiles.DisplayName(@"C:\Users\кто-то\Документы"));
        Assert.Equal("Документы", FolderWidgetFiles.DisplayName(@"C:\Users\кто-то\Документы\"));
        Assert.Equal(@"C:\", FolderWidgetFiles.DisplayName(@"C:\"));
        Assert.Equal("", FolderWidgetFiles.DisplayName(null));
        Assert.Equal("", FolderWidgetFiles.DisplayName(""));
    }
}
