using System;
using System.Collections.Generic;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using FbxImporter.Util;

namespace FbxImporter.Views;

/// <summary>
/// Reads what is being dragged over the main window. DragEnter, DragOver and Drop all ask <see cref="Effects"/>, so
/// the cursor and what a drop does can't disagree.
/// </summary>
public static class FileDrop
{
    /// <summary>The dragged files' full paths in the order given, or null when nothing is dragged or any item is a
    /// folder or has no local path.</summary>
    public static IReadOnlyList<string>? LocalFilePaths(IDataObject data)
    {
        var paths = new List<string>();
        foreach (IStorageItem item in data.GetFiles() ?? Array.Empty<IStorageItem>())
        {
            if (item is not IStorageFile || item.TryGetLocalPath() is not { } path) return null;
            paths.Add(path);
        }

        return paths.Count == 0 ? null : paths;
    }

    /// <summary>Copy when the app isn't busy and the dragged files make a drop the window takes; otherwise None.</summary>
    /// <param name="data">What is being dragged.</param>
    /// <param name="busy">True while a command runs (the progress box shows).</param>
    public static DragDropEffects Effects(IDataObject data, bool busy) =>
        !busy && LocalFilePaths(data) is { } paths && DroppedFiles.Sort(paths).Accepted
            ? DragDropEffects.Copy
            : DragDropEffects.None;
}
