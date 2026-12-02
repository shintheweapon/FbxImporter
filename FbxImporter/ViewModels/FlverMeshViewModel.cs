using SoulsFormats;

namespace FbxImporter.ViewModels;

public class FlverMeshViewModel : ViewModelBase
{
    private readonly string? _nodeName;

    public FlverMeshViewModel(FLVER2 flver, FLVER2.Mesh mesh)
    {
        Mesh = mesh;
        Material = flver.Materials[mesh.MaterialIndex];
        if (Material.GXIndex != -1)
        {
            GxList = flver.GXLists[Material.GXIndex];
        }
        _nodeName = NodeName(flver, mesh);
    }

    public FlverMeshViewModel(FLVER2 flver, FLVER2.Mesh mesh, FLVER2.Material material, FLVER2.GXList gxList)
    {
        Mesh = mesh;
        Material = material;
        GxList = gxList;
        _nodeName = NodeName(flver, mesh);
    }

    public FLVER2.Mesh Mesh { get; }

    public FLVER2.Material Material { get; }

    public FLVER2.GXList? GxList { get; }

    /// <summary>
    /// The label in the FLVER mesh list: "node name [slot name]", or the slot name alone when the mesh has no node
    /// with a name. The slot name is read each time, so a slot renamed before the mesh enters the list shows its new
    /// name.
    /// </summary>
    public string Name => _nodeName is null ? Material.Name : $"{_nodeName} [{Material.Name}]";

    // The node's name is recorded once: an add can insert a node mid-list, which moves the nodes after it.
    private static string? NodeName(FLVER2 flver, FLVER2.Mesh mesh) =>
        mesh.NodeIndex >= 0 && mesh.NodeIndex < flver.Nodes.Count && !string.IsNullOrEmpty(flver.Nodes[mesh.NodeIndex].Name)
            ? flver.Nodes[mesh.NodeIndex].Name
            : null;
}
