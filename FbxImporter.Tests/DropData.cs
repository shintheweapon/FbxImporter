using System.Reflection;
using Avalonia.Input;
using Avalonia.Platform.Storage;

namespace FbxImporter.Tests;

/// <summary>
/// Storage items for drop tests, put into a real DataObject the way a drop delivers them. Avalonia's storage interfaces
/// can't be implemented outside Avalonia, so these are Avalonia's own file-system items (BclStorageFile and
/// BclStorageFolder), built through their public constructors by reflection since the classes are internal. A real
/// drag from Explorer is checked by hand.
/// </summary>
public static class DropData
{
    private static readonly Assembly AvaloniaBase = typeof(IStorageItem).Assembly;

    /// <summary>A drop's data holding these items under DataFormats.Files.</summary>
    public static IDataObject Data(params IStorageItem[] items)
    {
        var data = new DataObject();
        data.Set(DataFormats.Files, items);
        return data;
    }

    /// <summary>A file at a local path (it need not exist).</summary>
    public static IStorageItem File(string path) =>
        Create("Avalonia.Platform.Storage.FileIO.BclStorageFile", new FileInfo(path));

    /// <summary>A folder at a local path; Avalonia requires it to exist.</summary>
    public static IStorageItem Folder(string path) =>
        Create("Avalonia.Platform.Storage.FileIO.BclStorageFolder", new DirectoryInfo(path));

    private static IStorageItem Create(string typeName, FileSystemInfo info) =>
        (IStorageItem)Activator.CreateInstance(AvaloniaBase.GetType(typeName, throwOnError: true)!, info)!;
}
