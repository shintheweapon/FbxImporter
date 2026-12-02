using System;
using System.Collections.Generic;
using System.IO;

namespace FbxImporter.Util;

/// <summary>
/// Names the material slots of meshes added from FBX files with Blender materials, for one open FLVER. Meshes from
/// the same file (by full path, ignoring letter case) with the same Blender material get the same name,
/// "file_material", so the save merges them into one slot. A name that was a slot when the FLVER was opened, or was
/// given to another file or material, is not shared: the later one gets the first free "_2", "_3", ... Names are
/// compared exactly, as the save compares them.
/// </summary>
public class SlotNames
{
    private readonly HashSet<string> _taken;
    private readonly Dictionary<(string Path, string Material), string> _given = new(new KeyComparer());
    private readonly Dictionary<string, string> _firstType = new(StringComparer.Ordinal);
    private readonly HashSet<string> _warnedTwoTypes = new(StringComparer.Ordinal);

    /// <param name="namesAtOpen">The names of the slots in the FLVER when it was opened.</param>
    public SlotNames(IEnumerable<string> namesAtOpen)
    {
        _taken = new HashSet<string>(namesAtOpen, StringComparer.Ordinal);
    }

    /// <summary>
    /// The slot name for <paramref name="materialName"/> of the FBX file at <paramref name="sourcePath"/>. The first
    /// time a name is given, a clash is logged; the first time a name is used with a second material type, that is
    /// logged as a warning. Asking again gives the same name and logs nothing.
    /// </summary>
    /// <param name="sourcePath">The full path of the FBX file.</param>
    /// <param name="materialName">The Blender material's name, exactly as read.</param>
    /// <param name="materialType">The material type the mesh is added with.</param>
    public string NameFor(string sourcePath, string materialName, string materialType)
    {
        if (!_given.TryGetValue((sourcePath, materialName), out string? name))
        {
            string wanted = Path.GetFileNameWithoutExtension(sourcePath) + "_" + MeshParts.MaterialSuffix(materialName);
            name = wanted;
            for (int n = 2; _taken.Contains(name); n++)
            {
                name = wanted + "_" + n;
            }
            if (name != wanted)
            {
                Logger.Log($"Slot name {wanted} is already in use, so material {materialName} of {sourcePath} gets slot {name}.");
            }
            _taken.Add(name);
            _given[(sourcePath, materialName)] = name;
        }

        if (!_firstType.TryGetValue(name, out string? firstType))
        {
            _firstType[name] = materialType;
        }
        else if (firstType != materialType && _warnedTwoTypes.Add(name))
        {
            Logger.LogWarning($"Slot {name} is used with material types {firstType} and {materialType}; the saved FLVER gets one slot {name} for each.");
        }
        return name;
    }

    // The file by full path ignoring letter case, as Windows folders compare names by default; the material exactly.
    private sealed class KeyComparer : IEqualityComparer<(string Path, string Material)>
    {
        public bool Equals((string Path, string Material) x, (string Path, string Material) y) =>
            StringComparer.OrdinalIgnoreCase.Equals(x.Path, y.Path) && StringComparer.Ordinal.Equals(x.Material, y.Material);

        public int GetHashCode((string Path, string Material) obj) =>
            HashCode.Combine(StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Path), StringComparer.Ordinal.GetHashCode(obj.Material));
    }
}
