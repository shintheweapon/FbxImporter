using System.Reactive.Concurrency;
using FbxImporter.ViewModels;
using ReactiveHistory;
using ReactiveUI;
using SoulsAssetPipeline.FLVERImporting;
using SoulsFormats;

namespace FbxImporter.Tests;

/// <summary>
/// The label of a mesh already in the FLVER, as the FLVER mesh list shows it. Expected labels are written out from the
/// test's own node and slot names.
/// </summary>
[Collection("Logger")]
public class FlverMeshLabelTests : IDisposable
{
    private readonly IScheduler _mainScheduler = RxApp.MainThreadScheduler;

    public FlverMeshLabelTests() => RxApp.MainThreadScheduler = ImmediateScheduler.Instance;

    public void Dispose() => RxApp.MainThreadScheduler = _mainScheduler;

    // A FLVER with one slot "skin" and one mesh using it on the node at nodeIndex, with nodes of the given names.
    private static string LabelOf(int nodeIndex, params string[] nodeNames)
    {
        var flver = new FLVER2();
        foreach (string name in nodeNames)
        {
            flver.Nodes.Add(new FLVER.Node { Name = name, ParentIndex = -1, FirstChildIndex = -1, NextSiblingIndex = -1, PreviousSiblingIndex = -1 });
        }
        flver.Materials.Add(new FLVER2.Material { Name = "skin" });
        flver.Meshes.Add(new FLVER2.Mesh { MaterialIndex = 0, NodeIndex = nodeIndex });
        var vm = new FlverViewModel(flver, new FLVER2MaterialInfoBank(), new StackHistory(), FlverViewModel.FlverVersion.DS3);
        return Assert.Single(vm.Meshes).Name;
    }

    [Fact]
    public void AMeshOnANodeShowsTheNodeAndTheSlot() => Assert.Equal("body [skin]", LabelOf(1, "root", "body"));

    // The kind the vanilla parts hold in 150 meshes: the node named like the slot.
    [Fact]
    public void ANodeNamedLikeItsSlotShowsBoth() => Assert.Equal("skin [skin]", LabelOf(0, "skin"));

    // Control: passes before the label change, and must keep passing.
    [Fact]
    public void AMeshWithoutANodeShowsTheSlot() => Assert.Equal("skin", LabelOf(-1, "root"));

    // Control: passes before the label change, and must keep passing.
    [Fact]
    public void AMeshWhoseNodeIsPastTheEndShowsTheSlot() => Assert.Equal("skin", LabelOf(1, "root"));

    // Control: passes before the label change, and must keep passing.
    [Fact]
    public void AMeshOnANodeWithoutANameShowsTheSlot() => Assert.Equal("skin", LabelOf(0, ""));
}
