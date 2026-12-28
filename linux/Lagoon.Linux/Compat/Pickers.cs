// Диалоги выбора файла/папки и WinForms/SystemEvents-имена на Linux.
// Пикеры — Avalonia StorageProvider (родной диалог рабочего стола через портал),
// фильтр в WPF-формате «Имя|*.png;*.jpg|Все|*.*» разбирается в FilePickerFileType.
using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace Lagoon.Compat;

public static class Pickers
{
    private static List<FilePickerFileType> ParseFilter(string filter)
    {
        var types = new List<FilePickerFileType>();
        var parts = (filter ?? "").Split('|');
        for (int i = 0; i + 1 < parts.Length; i += 2)
        {
            var patterns = parts[i + 1].Split(';', StringSplitOptions.RemoveEmptyEntries)
                .Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
            if (patterns.Count == 0) continue;
            types.Add(new FilePickerFileType(parts[i].Trim()) { Patterns = patterns });
        }
        return types;
    }

    public static async Task<string?> PickFileAsync(Window owner, string title, string filter = "")
    {
        var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title, AllowMultiple = false,
            FileTypeFilter = ParseFilter(filter) is { Count: > 0 } t ? t : null,
        });
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    public static async Task<string?> PickFolderAsync(Window owner, string title, string? startAt = null)
    {
        IStorageFolder? start = null;
        if (!string.IsNullOrEmpty(startAt))
            try { start = await owner.StorageProvider.TryGetFolderFromPathAsync(startAt); } catch { }
        var folders = await owner.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = title, AllowMultiple = false, SuggestedStartLocation = start,
        });
        return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
    }

    public static async Task<string?> SaveFileAsync(Window owner, string title, string filter, string suggestedName)
    {
        var file = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title, SuggestedFileName = suggestedName,
            FileTypeChoices = ParseFilter(filter) is { Count: > 0 } t ? t : null,
        });
        return file?.TryGetLocalPath();
    }
}
