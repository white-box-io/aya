using System.Runtime.InteropServices;

namespace PcControl;

public record FileEntry(string Path, string Name, long Bytes, string Changed, bool IsFolder);

// Lists, copies and moves files without clicking through Explorer. It never overwrites and never deletes.
public static class FileTools
{
    public static List<FileEntry> List(string folder, int most) =>
        new DirectoryInfo(FolderPath(folder)).EnumerateFileSystemInfos()
            .Where(entry => (entry.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0)
            .OrderByDescending(entry => entry.LastWriteTime)
            .Take(most)
            .Select(entry => new FileEntry(entry.FullName, entry.Name, (entry as FileInfo)?.Length ?? 0,
                entry.LastWriteTime.ToString("yyyy-MM-dd HH:mm"), entry is DirectoryInfo))
            .ToList();

    public static List<string> Move(string[] paths, string folder) => Transfer(paths, folder, File.Move);

    public static List<string> Copy(string[] paths, string folder) => Transfer(paths, folder, File.Copy);

    // "Downloads", "Pictures" and so on, also when the user moved them to another drive. Or a full path.
    public static string FolderPath(string folder) => folder.Trim().ToLowerInvariant() switch
    {
        "downloads" => DownloadsFolder(),
        "desktop" => Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
        "documents" => Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        "pictures" => Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
        "music" => Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),
        "videos" => Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
        _ when Path.IsPathFullyQualified(folder) => folder,
        _ => throw new ArgumentException($"'{folder}' is not a known folder. Use a full path, or Downloads, Desktop, Documents, Pictures, Music or Videos.")
    };

    // All or nothing at the start: a missing file or a taken name stops it before the first file moves.
    private static List<string> Transfer(string[] paths, string folder, Action<string, string> transfer)
    {
        var target = FolderPath(folder);
        var newPaths = paths.Select(path => Path.Combine(target, Path.GetFileName(path))).ToList();
        if (paths.FirstOrDefault(path => !File.Exists(path)) is { } missing) throw new FileNotFoundException($"No file at '{missing}'.");
        if (newPaths.FirstOrDefault(Path.Exists) is { } taken) throw new IOException($"'{taken}' already exists. Nothing was changed.");
        if (newPaths.Distinct(StringComparer.OrdinalIgnoreCase).Count() != newPaths.Count) throw new IOException("Two of the files have the same name. Nothing was changed.");
        Directory.CreateDirectory(target);
        for (var index = 0; index < paths.Length; index++) transfer(paths[index], newPaths[index]);
        return newPaths;
    }

    private static string DownloadsFolder()
    {
        SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, IntPtr.Zero, out var text);
        var folder = Marshal.PtrToStringUni(text)!;
        Marshal.FreeCoTaskMem(text);
        return folder;
    }

    [DllImport("shell32.dll")]
    private static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid folder, uint flags, IntPtr token, out IntPtr path);
}
