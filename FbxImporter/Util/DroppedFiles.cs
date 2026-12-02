using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace FbxImporter.Util;

/// <summary>
/// The rules for files dropped onto the main window: what to open, or why a drop is refused.
/// </summary>
public static class DroppedFiles
{
    /// <summary>What a drop opens.</summary>
    /// <param name="Accepted">False when the drop is empty or holds a file that isn't .fbx or .flver: the window shows
    /// the no-drop cursor and nothing happens.</param>
    /// <param name="FlverPath">The FLVER to open, or null.</param>
    /// <param name="FbxPath">The FBX to import, or null.</param>
    /// <param name="Refusal">Why an accepted drop opens nothing (more than one file of a kind), or null.</param>
    public sealed record Plan(bool Accepted, string? FlverPath, string? FbxPath, string? Refusal);

    /// <summary>Sorts dropped files by their extension, ignoring letter case.</summary>
    /// <param name="paths">The dropped files' full paths.</param>
    public static Plan Sort(IReadOnlyList<string> paths)
    {
        var flvers = new List<string>();
        var fbxs = new List<string>();
        foreach (string path in paths)
        {
            string extension = Path.GetExtension(path);
            if (extension.Equals(".flver", StringComparison.OrdinalIgnoreCase)) flvers.Add(path);
            else if (extension.Equals(".fbx", StringComparison.OrdinalIgnoreCase)) fbxs.Add(path);
            else return new Plan(false, null, null, null);
        }

        if (paths.Count == 0) return new Plan(false, null, null, null);
        if (flvers.Count > 1) return new Plan(true, null, null, $"Drop one FLVER at a time: {flvers.Count} were dropped.");
        if (fbxs.Count > 1) return new Plan(true, null, null, $"Drop one FBX at a time: {fbxs.Count} were dropped.");
        return new Plan(true, flvers.FirstOrDefault(), fbxs.FirstOrDefault(), null);
    }
}
