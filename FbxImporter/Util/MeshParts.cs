using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FbxDataExtractor;
using FbxImporter.ViewModels;

namespace FbxImporter.Util;

/// <summary>
/// Turns the meshes read from one FBX file into the entries of the FBX list. A mesh whose triangles all use one
/// material (or none) stays one entry with its own name. A mesh whose triangles use several materials is split into
/// one entry ("part") per material, named "object_material", with "object_no_material" for triangles without one and
/// "object_unnamed" for a material whose name is empty. Every name in the list is unique: a taken name gets the first
/// free "_2", "_3", ... in list order.
/// </summary>
public static class MeshParts
{
    private const string NoMaterial = "no_material";
    private const string Unnamed = "unnamed";

    /// <summary>
    /// The FBX list entries for <paramref name="meshes"/>, in their order, parts in the order their material first
    /// appears among the mesh's triangles.
    /// </summary>
    /// <param name="meshes">The meshes read from the FBX file.</param>
    /// <param name="fbxPath">The FBX file's path; each entry keeps its full path.</param>
    public static List<FbxMeshDataViewModel> FromImport(IReadOnlyList<FbxMeshData> meshes, string fbxPath)
    {
        string sourcePath = Path.GetFullPath(fbxPath);
        var taken = new HashSet<string>(StringComparer.Ordinal);
        var entries = new List<FbxMeshDataViewModel>();
        foreach (FbxMeshData mesh in meshes)
        {
            (string objectName, string? typeSuffix) = SplitName(mesh.Name);
            if (objectName.Length == 0)
            {
                // The same rule FbxMeshDataViewModel applies, here so that the unique-name check sees the shown name.
                objectName = "Unknown";
                Logger.Log("Encountered mesh with no name, renaming to \"Unknown\".");
            }

            List<Group> groups = GroupByMaterial(mesh);
            foreach (Group group in groups)
            {
                string baseName = groups.Count == 1 ? objectName : objectName + "_" + MaterialSuffix(group.MaterialName);
                string name = FirstFreeName(baseName, taken);
                taken.Add(name);
                // One group keeps the mesh's own vertices and triangles as they are (order and all).
                (IReadOnlyList<FbxVertexData> vertices, IReadOnlyList<int> indices) = groups.Count == 1
                    ? (mesh.VertexData, mesh.VertexIndices)
                    : Gather(mesh, group.Triangles);
                entries.Add(new FbxMeshDataViewModel(typeSuffix is null ? name : name + "|" + typeSuffix,
                    vertices, indices, group.MaterialName, sourcePath));
            }
        }
        return entries;
    }

    private sealed record Group(string? MaterialName, List<int> Triangles);

    // "cape|c[amsn]_e.matxml" gives ("cape", "c[amsn]_e.matxml"), as FbxMeshDataViewModel reads it.
    private static (string ObjectName, string? TypeSuffix) SplitName(string fbxName)
    {
        int bar = fbxName.IndexOf('|');
        return bar < 0 ? (fbxName.Trim(), null) : (fbxName[..bar].Trim(), fbxName[(bar + 1)..].Trim());
    }

    // Groups triangles by material name (one name can fill two slots); triangles without a material form one group.
    private static List<Group> GroupByMaterial(FbxMeshData mesh)
    {
        var groups = new List<Group>();
        var byName = new Dictionary<string, Group>(StringComparer.Ordinal);
        Group? none = null;
        int triangleCount = mesh.VertexIndices.Count / 3;
        for (int t = 0; t < triangleCount; t++)
        {
            int slot = t < mesh.TriangleMaterials.Count ? mesh.TriangleMaterials[t] : -1;
            string? material = slot >= 0 && slot < mesh.MaterialNames.Count ? mesh.MaterialNames[slot] : null;
            Group group;
            if (material is null)
            {
                group = none ??= Add(groups, new Group(null, new List<int>()));
            }
            else if (!byName.TryGetValue(material, out group!))
            {
                group = byName[material] = Add(groups, new Group(material, new List<int>()));
            }
            group.Triangles.Add(t);
        }
        if (groups.Count == 0) groups.Add(new Group(null, new List<int>()));
        return groups;
    }

    private static Group Add(List<Group> groups, Group group)
    {
        groups.Add(group);
        return group;
    }

    // How a material is written into a part or slot name. Part names and slot names (SlotNames) both use it.
    internal static string MaterialSuffix(string? materialName) => materialName switch
    {
        null => NoMaterial,
        "" => Unnamed,
        _ => materialName.Replace('|', '_'),
    };

    private static string FirstFreeName(string baseName, HashSet<string> taken)
    {
        if (!taken.Contains(baseName)) return baseName;
        for (int n = 2; ; n++)
        {
            string candidate = baseName + "_" + n;
            if (!taken.Contains(candidate)) return candidate;
        }
    }

    // The group's triangles with only the vertices they use, renumbered from 0 in order of first use. The vertex
    // objects are shared with the imported mesh, not copied.
    private static (IReadOnlyList<FbxVertexData> Vertices, IReadOnlyList<int> Indices) Gather(FbxMeshData mesh, List<int> triangles)
    {
        var vertices = new List<FbxVertexData>();
        var indices = new List<int>(triangles.Count * 3);
        var newIndex = new Dictionary<int, int>();
        foreach (int t in triangles)
        {
            for (int k = 0; k < 3; k++)
            {
                int old = mesh.VertexIndices[3 * t + k];
                if (!newIndex.TryGetValue(old, out int index))
                {
                    index = newIndex[old] = vertices.Count;
                    vertices.Add(mesh.VertexData[old]);
                }
                indices.Add(index);
            }
        }
        return (vertices, indices);
    }
}
