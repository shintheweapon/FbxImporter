using System.Collections.ObjectModel;
using System.Reactive;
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
    private readonly IObserver<Exception> _defaultHandler = RxApp.DefaultExceptionHandler;
    private readonly List<Exception> _unhandled = new();
    private readonly MainWindowViewModel _vm;
    private MeshImportOptions? _options = TestBank.Options(TestBank.Bank(TypeA), TypeA);
    private int _optionRequests;

    public AddToFlverTests()
    {
        Logger.Instance.Lines.Clear();
        RxApp.MainThreadScheduler = ImmediateScheduler.Instance;
        // An error that no command handles would end the app; here it is collected instead.
        RxApp.DefaultExceptionHandler = Observer.Create<Exception>(e => _unhandled.Add(e));
        _vm = new MainWindowViewModel();
        _vm.GetMeshImportOptions.RegisterHandler(ctx =>
        {
            _optionRequests++;
            ctx.SetOutput(_options);
        });
    }

    public override void Dispose()
    {
        RxApp.DefaultExceptionHandler = _defaultHandler;
        RxApp.MainThreadScheduler = _mainScheduler;
        base.Dispose();
    }

    private static async Task Run<T>(ReactiveCommand<Unit, T> command)
    {
        try { await command.Execute(); }
        catch { /* the command's own error path is what the tests look at */ }
    }

    private static List<string> Errors => Logger.Instance.Lines.Where(x => x.StartsWith("Error:")).ToList();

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

    private static bool CanRun(System.Windows.Input.ICommand command) => command.CanExecute(null);

    // Add (the selected entries) is on only while a FLVER is open AND at least one FBX entry is selected, whatever
    // order those happen in.
    [Fact]
    public void AddIsOnOnlyWithAFlverOpenAndAnEntrySelected()
    {
        Assert.False(CanRun(_vm.AddToFlverCommand));                 // nothing open

        OpenFlver(NewFlver());
        Assert.False(CanRun(_vm.AddToFlverCommand));                 // a FLVER, no FBX

        List<FbxMeshDataViewModel> entries = ShowFbx(WriteSharedFixture());
        Assert.False(CanRun(_vm.AddToFlverCommand));                 // an FBX list, nothing selected

        Select(entries, "obj1");
        Assert.True(CanRun(_vm.AddToFlverCommand));

        _vm.Fbx!.SelectedMeshes.Clear();
        Assert.False(CanRun(_vm.AddToFlverCommand));                 // selection cleared

        Select(entries, "obj1");
        ShowFbx(WriteSharedFixture());
        Assert.False(CanRun(_vm.AddToFlverCommand));                 // a new FBX list replaces the selected one

        _vm.Flver = null;
        Select(_vm.Fbx!.MeshData, "obj1");
        Assert.False(CanRun(_vm.AddToFlverCommand));                 // selected, but no FLVER
    }

    // Add All: every entry of the list, in list order, whatever is selected, with one options dialog.
    [Fact]
    public async Task AddAllAddsEveryEntryInListOrderWithOneOptionsRequest()
    {
        OpenFlver(NewFlver());
        List<FbxMeshDataViewModel> entries = ShowFbx(WriteSharedFixture());
        Select(entries, "obj2_mat_b");

        await _vm.AddAllToFlverCommand.Execute();

        Assert.Empty(_unhandled);
        Assert.Empty(Errors);
        Assert.Equal(1, _optionRequests);
        Assert.Equal(new[] { "obj1", "obj2_mat_a", "obj2_mat_b" }, MeshNodeNames());
    }

    [Fact]
    public async Task AddAllIsOneUndoStepAndRedoAddsTheSameEntries()
    {
        OpenFlver(NewFlver());
        ShowFbx(WriteSharedFixture());
        int nodes = _vm.Flver!.Flver.Nodes.Count;

        await _vm.AddAllToFlverCommand.Execute();
        List<string> slots = _vm.Flver.Meshes.Select(m => m.Material.Name).ToList();
        await _vm.UndoCommand.Execute();
        Assert.Equal((nodes, 0), (_vm.Flver.Flver.Nodes.Count, _vm.Flver.Meshes.Count));

        await _vm.RedoCommand.Execute();
        Assert.Equal(new[] { "obj1", "obj2_mat_a", "obj2_mat_b" }, MeshNodeNames());
        Assert.Equal(slots, _vm.Flver.Meshes.Select(m => m.Material.Name));
        Assert.Equal(new[] { "fixture_mat_a", "fixture_mat_a", "fixture_mat_b" }, slots);
    }

    [Fact]
    public async Task CancellingAddAllAddsNothing()
    {
        OpenFlver(NewFlver());
        ShowFbx(WriteSharedFixture());
        _options = null;

        await _vm.AddAllToFlverCommand.Execute();

        Assert.Equal(1, _optionRequests);
        Assert.Empty(_vm.Flver!.Meshes);
        Assert.False(CanRun(_vm.UndoCommand));
    }

    [Fact]
    public void AddAllIsOnOnlyWithAFlverOpenAndAnFbxListWithEntries()
    {
        Assert.False(CanRun(_vm.AddAllToFlverCommand));              // nothing open

        OpenFlver(NewFlver());
        Assert.False(CanRun(_vm.AddAllToFlverCommand));              // a FLVER, no FBX

        _vm.Fbx = new FbxSceneDataViewModel();
        Assert.False(CanRun(_vm.AddAllToFlverCommand));              // an empty FBX list

        ShowFbx(WriteSharedFixture());
        Assert.True(CanRun(_vm.AddAllToFlverCommand));               // entries, none selected

        _vm.Flver = null;
        Assert.False(CanRun(_vm.AddAllToFlverCommand));              // entries, no FLVER
    }

    [Fact]
    public async Task UndoOnAFlverWithoutNodesRemovesTheMeshAndNode()
    {
        OpenFlver(new FLVER2());
        await Add(ShowFbx(WriteSharedFixture()), "obj1");
        Assert.Equal((1, 1), (_vm.Flver!.Meshes.Count, _vm.Flver.Flver.Nodes.Count));

        await Run(_vm.UndoCommand);

        Assert.Empty(_unhandled);
        Assert.Empty(Errors);
        Assert.Equal((0, 0), (_vm.Flver.Meshes.Count, _vm.Flver.Flver.Nodes.Count));
    }

    // The FLVER's nodes are cleared behind the view model's back, so Undo fails on removing the node it added.
    [Fact]
    public async Task AnUndoThatFailsIsLogged()
    {
        OpenFlver(NewFlver());
        await Add(ShowFbx(WriteSharedFixture()), "obj1");
        _vm.Flver!.Flver.Nodes.Clear();

        await Run(_vm.UndoCommand);

        Assert.Empty(_unhandled);
        Assert.Single(Errors);
    }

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

    // obj1 uses mat_a; obj2 uses mat_a on its first quad and mat_b on its second, so its parts are obj2_mat_a and
    // obj2_mat_b.
    private string WriteSharedFixture() => WriteFbx(
        new FixtureMesh("obj1", new double[] { 0 }, new[] { "mat_a" }, "AllSame", new[] { 0 }),
        new FixtureMesh("obj2", new double[] { 2, 4 }, new[] { "mat_a", "mat_b" }, "ByPolygon", new[] { 0, 1 }));

    // Saves the FLVER through FlverViewModel.Write, as Save does, and reads the file back.
    private FLVER2 SaveAndRead(string fbxPath)
    {
        string flverPath = Path.Combine(Path.GetDirectoryName(fbxPath)!, "saved.flver");
        _vm.Flver!.Write(flverPath);
        return FLVER2.Read(flverPath);
    }

    private static List<string> SlotLines() => Logger.Instance.Lines.Where(x => x.Contains("Slot")).ToList();

    [Fact]
    public async Task PartsOfOneFileThatShareAMaterialShareOneSlot()
    {
        OpenFlver(NewFlver());
        string path = WriteSharedFixture();
        List<FbxMeshDataViewModel> entries = ShowFbx(path);

        await Add(entries, "obj1", "obj2_mat_a", "obj2_mat_b");
        FLVER2 saved = SaveAndRead(path);

        Assert.Equal(3, saved.Meshes.Count);
        Assert.Equal(new[] { "fixture_mat_a", "fixture_mat_b" }, saved.Materials.Select(m => m.Name).Order(StringComparer.Ordinal));
        int MaterialOf(string node) => saved.Meshes.Single(m => saved.Nodes[m.NodeIndex].Name == node).MaterialIndex;
        Assert.Equal(MaterialOf("obj1"), MaterialOf("obj2_mat_a"));
        Assert.NotEqual(MaterialOf("obj1"), MaterialOf("obj2_mat_b"));
        Assert.Empty(SlotLines());
    }

    [Fact]
    public async Task AddedPartsShowTheirNodeAndSlot()
    {
        OpenFlver(NewFlver());
        await Add(ShowFbx(WriteSharedFixture()), "obj1", "obj2_mat_a", "obj2_mat_b");

        Assert.Equal(new[] { "obj1 [fixture_mat_a]", "obj2_mat_a [fixture_mat_a]", "obj2_mat_b [fixture_mat_b]" },
            _vm.Flver!.Meshes.Select(m => m.Name).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task TheSameFileNameFromTwoFoldersIsKeptApart()
    {
        OpenFlver(NewFlver());
        string written = WriteSharedFixture();
        string folder = Path.GetDirectoryName(written)!;
        string a = Path.Combine(folder, "a", "fixture.fbx"), b = Path.Combine(folder, "b", "fixture.fbx");
        foreach (string copy in new[] { a, b })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(written, copy);
        }

        await Add(ShowFbx(a), "obj1");
        await Add(ShowFbx(b), "obj1");
        FLVER2 saved = SaveAndRead(written);

        Assert.Equal(new[] { "fixture_mat_a", "fixture_mat_a_2" }, saved.Materials.Select(m => m.Name).Order(StringComparer.Ordinal));
        Assert.Equal(new[] { $"Slot name fixture_mat_a is already in use, so material mat_a of {Path.GetFullPath(b)} gets slot fixture_mat_a_2." },
            SlotLines());
    }

    [Fact]
    public async Task ASlotThatWasThereAtOpenIsKeptApartEvenFromTheSameFile()
    {
        OpenFlver(NewFlver());
        string path = WriteSharedFixture();
        await Add(ShowFbx(path), "obj1");
        FLVER2 first = SaveAndRead(path);
        Assert.Equal(new[] { "fixture_mat_a" }, first.Materials.Select(m => m.Name));

        OpenFlver(first);   // the next save writes into this object, as the app's reopened FLVER would
        await Add(ShowFbx(path), "obj2_mat_a");
        FLVER2 second = SaveAndRead(path);

        Assert.Equal(new[] { "fixture_mat_a", "fixture_mat_a_2" }, second.Materials.Select(m => m.Name).Order(StringComparer.Ordinal));
    }

    // Control: passes on the code before slot names, and must keep passing.
    [Fact]
    public async Task AnEntryWithoutAMaterialKeepsItsOwnName()
    {
        OpenFlver(NewFlver());
        string path = WriteFbx(new FixtureMesh("bare", new double[] { 0 }, Array.Empty<string>(), null, Array.Empty<int>()));

        await Add(ShowFbx(path), "bare");
        FLVER2 saved = SaveAndRead(path);

        Assert.Equal(new[] { "bare" }, saved.Materials.Select(m => m.Name));
    }

    [Fact]
    public async Task TwoMaterialTypesGiveTwoSlotsWithTheSameName()
    {
        const string typeB = "type_b.mtd";
        OpenFlver(NewFlver(), TypeA, typeB);
        var bank = TestBank.Bank(TypeA, typeB);
        string path = WriteSharedFixture();
        List<FbxMeshDataViewModel> entries = ShowFbx(path);

        _options = TestBank.Options(bank, TypeA);
        await Add(entries, "obj1");
        _options = TestBank.Options(bank, typeB);
        await Add(entries, "obj2_mat_a");
        FLVER2 saved = SaveAndRead(path);

        Assert.Equal(new[] { ("fixture_mat_a", TypeA), ("fixture_mat_a", typeB) },
            saved.Materials.Select(m => (m.Name, m.MTD)).Order());
        Assert.Equal(new[] { $"Warning: Slot fixture_mat_a is used with material types {TypeA} and {typeB}; the saved FLVER gets one slot fixture_mat_a for each." },
            SlotLines());
    }

    [Fact]
    public async Task UndoAndRedoOfSeveralPartsKeepNodesAndSlotNames()
    {
        OpenFlver(NewFlver());
        List<FbxMeshDataViewModel> entries = ShowFbx(WriteSharedFixture());
        int nodes = _vm.Flver!.Flver.Nodes.Count, meshes = _vm.Flver.Meshes.Count;

        await Add(entries, "obj1", "obj2_mat_a", "obj2_mat_b");
        List<string> namesAfterAdd = _vm.Flver.Meshes.Select(m => m.Material.Name).ToList();
        Assert.Equal((nodes + 3, meshes + 3), (_vm.Flver.Flver.Nodes.Count, _vm.Flver.Meshes.Count));
        Assert.Equal(new[] { "fixture_mat_a", "fixture_mat_a", "fixture_mat_b" }, namesAfterAdd.Order(StringComparer.Ordinal));

        await _vm.UndoCommand.Execute();
        Assert.Equal((nodes, meshes), (_vm.Flver.Flver.Nodes.Count, _vm.Flver.Meshes.Count));

        int logLines = Logger.Instance.Lines.Count;
        await _vm.RedoCommand.Execute();
        Assert.Equal((nodes + 3, meshes + 3), (_vm.Flver.Flver.Nodes.Count, _vm.Flver.Meshes.Count));
        Assert.Equal(namesAfterAdd, _vm.Flver.Meshes.Select(m => m.Material.Name));
        Assert.Equal(logLines, Logger.Instance.Lines.Count);
    }
}
