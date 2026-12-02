using System.Collections.ObjectModel;
using System.Reactive.Concurrency;
using System.Reactive.Linq;
using FbxDataExtractor;
using FbxImporter.Util;
using FbxImporter.ViewModels;
using ReactiveHistory;
using ReactiveUI;
using SoulsFormats;

namespace FbxImporter.Tests;

/// <summary>
/// Adding FBX list entries to a FLVER through MainWindowViewModel's own Add, Undo and Redo commands, answering only the
/// options dialog. Expected names come from the fixture text, never from the code under test.
/// </summary>
[Collection("Logger")]
public class AddToFlverTests : FbxFixture
{
    private const string TypeA = "type_a.mtd";
    private readonly IScheduler _mainScheduler = RxApp.MainThreadScheduler;
    private readonly MainWindowViewModel _vm;
    private MeshImportOptions _options = TestBank.Options(TestBank.Bank(TypeA), TypeA);

    public AddToFlverTests()
    {
        Logger.Instance.Lines.Clear();
        RxApp.MainThreadScheduler = ImmediateScheduler.Instance;
        _vm = new MainWindowViewModel();
        _vm.GetMeshImportOptions.RegisterHandler(ctx => ctx.SetOutput(_options));
    }

    public override void Dispose()
    {
        RxApp.MainThreadScheduler = _mainScheduler;
        base.Dispose();
    }

    // A FLVER with one root node, as real FLVERs have.
    private static FLVER2 NewFlver()
    {
        var flver = new FLVER2();
        flver.Nodes.Add(new FLVER.Node { Name = "root", ParentIndex = -1, FirstChildIndex = -1, NextSiblingIndex = -1, PreviousSiblingIndex = -1 });
        return flver;
    }

    private void OpenFlver(FLVER2 flver, params string[] types) =>
        _vm.Flver = new FlverViewModel(flver, TestBank.Bank(types.Length == 0 ? new[] { TypeA } : types), new StackHistory(),
            FlverViewModel.FlverVersion.DS3);

    // Shows the entries of one imported FBX file in the FBX list, as the Import command does.
    private List<FbxMeshDataViewModel> ShowFbx(string path)
    {
        List<FbxMeshDataViewModel> entries = MeshParts.FromImport(FbxMeshData.Import(path), path);
        _vm.Fbx = new FbxSceneDataViewModel { MeshData = new ObservableCollection<FbxMeshDataViewModel>(entries) };
        return entries;
    }

    private void Select(IEnumerable<FbxMeshDataViewModel> entries, params string[] names)
    {
        _vm.Fbx!.SelectedMeshes.Clear();
        foreach (string name in names) _vm.Fbx.SelectedMeshes.Add(entries.Single(e => e.Name == name));
    }

    private async Task Add(IEnumerable<FbxMeshDataViewModel> entries, params string[] names)
    {
        Select(entries, names);
        await _vm.AddToFlverCommand.Execute();
    }

    private IEnumerable<string> MeshNodeNames() =>
        _vm.Flver!.Meshes.Select(m => _vm.Flver.Flver.Nodes[m.Mesh.NodeIndex].Name);

    [Fact]
    public async Task RedoAddsTheEntryThatWasAdded()
    {
        OpenFlver(NewFlver());
        List<FbxMeshDataViewModel> entries = ShowFbx(WriteFbx(
            new FixtureMesh("two_quads", new double[] { 0, 2 }, new[] { "mat_a", "mat_b" }, "ByPolygon", new[] { 0, 1 })));

        await Add(entries, "two_quads_mat_a");
        await _vm.UndoCommand.Execute();
        Select(entries, "two_quads_mat_b");
        await _vm.RedoCommand.Execute();

        Assert.Equal(new[] { "two_quads_mat_a" }, MeshNodeNames());
    }
}
