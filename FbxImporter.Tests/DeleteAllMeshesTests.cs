using System.Reactive;
using System.Reactive.Concurrency;
using System.Reactive.Linq;
using FbxImporter.ViewModels;
using ReactiveHistory;
using ReactiveUI;
using SoulsFormats;

namespace FbxImporter.Tests;

/// <summary>
/// The FLVER mesh list's delete commands (Delete All Meshes, and how Delete Selected Meshes reports a failure), through the view
/// models' own commands, answering only the "Delete all meshes?" box, the file picker and the options dialog. Expected meshes, nodes and names are the ones each test
/// builds; nothing is taken from the code under test.
/// </summary>
[Collection("Logger")]
public class DeleteAllMeshesTests : FbxFixture
{
    private const string TypeA = "type_a.mtd";
    private readonly IScheduler _mainScheduler = RxApp.MainThreadScheduler;
    private readonly IObserver<Exception> _defaultHandler = RxApp.DefaultExceptionHandler;
    private readonly List<Exception> _unhandled = new();
    private readonly List<int> _asked = new();
    private bool _answer = true;
    private Exception? _boxThrows;

    public DeleteAllMeshesTests()
    {
        Logger.Instance.Lines.Clear();
        RxApp.MainThreadScheduler = ImmediateScheduler.Instance;
        // An error that no command handles would end the app; here it is collected instead.
        RxApp.DefaultExceptionHandler = Observer.Create<Exception>(e => _unhandled.Add(e));
    }

    public override void Dispose()
    {
        RxApp.DefaultExceptionHandler = _defaultHandler;
        RxApp.MainThreadScheduler = _mainScheduler;
        base.Dispose();
    }

    private void AnswerBox(FlverViewModel flver) =>
        flver.ConfirmDeleteAll.RegisterHandler(ctx =>
        {
            _asked.Add(ctx.Input);
            if (_boxThrows is not null) throw _boxThrows;
            ctx.SetOutput(_answer);
        });

    private static async Task Run<T>(ReactiveCommand<Unit, T> command)
    {
        try { await command.Execute(); }
        catch { /* the command's own error path is what the tests look at */ }
    }

    private static List<string> Errors => Logger.Instance.Lines.Where(x => x.StartsWith("Error:")).ToList();

    // An in-memory FLVER: a root node, then one material and one mesh (on the root node) per slot name given.
    private static FLVER2 FlverWithSlots(params string[] slots)
    {
        var flver = new FLVER2();
        flver.Nodes.Add(new FLVER.Node { Name = "root", ParentIndex = -1, FirstChildIndex = -1, NextSiblingIndex = -1, PreviousSiblingIndex = -1 });
        for (int i = 0; i < slots.Length; i++)
        {
            flver.Materials.Add(new FLVER2.Material { Name = slots[i], MTD = TypeA, GXIndex = -1 });
            flver.Meshes.Add(new FLVER2.Mesh { MaterialIndex = i, NodeIndex = 0 });
        }
        return flver;
    }

    private (FlverViewModel Flver, StackHistory History) Open(FLVER2 flver)
    {
        var history = new StackHistory();
        var vm = new FlverViewModel(flver, TestBank.Bank(TypeA), history, FlverViewModel.FlverVersion.DS3);
        AnswerBox(vm);
        return (vm, history);
    }

    private static bool CanRun(FlverViewModel flver) =>
        ((System.Windows.Input.ICommand)flver.DeleteAllMeshesCommand).CanExecute(null);

    [Fact]
    public async Task YesDeletesEveryMeshAndKeepsTheNodes()
    {
        FLVER2 flver = FlverWithSlots("a", "b", "c");
        List<FLVER.Node> nodes = flver.Nodes.ToList();
        (FlverViewModel vm, _) = Open(flver);
        vm.SelectedMeshes.Add(vm.Meshes[1]);

        await Run(vm.DeleteAllMeshesCommand);

        Assert.Empty(_unhandled);
        Assert.Equal(new[] { 3 }, _asked);
        Assert.Empty(vm.Meshes);
        Assert.Empty(vm.SelectedMeshes);
        Assert.Equal(nodes, flver.Nodes);
        Assert.Equal(new[] { "root" }, flver.Nodes.Select(n => n.Name));
        Assert.Contains("Deleted 3 meshes.", Logger.Instance.Lines);
    }

    [Fact]
    public async Task NoChangesNothingAndAddsNoUndoStep()
    {
        (FlverViewModel vm, StackHistory history) = Open(FlverWithSlots("a", "b"));
        List<FlverMeshViewModel> before = vm.Meshes.ToList();
        _answer = false;

        await Run(vm.DeleteAllMeshesCommand);

        Assert.Equal(new[] { 2 }, _asked);
        Assert.Equal(before, vm.Meshes);
        Assert.Empty(history.Undos);
        Assert.DoesNotContain(Logger.Instance.Lines, l => l.StartsWith("Deleted"));
    }

    [Fact]
    public async Task UndoBringsBackTheSameMeshesInOrderInOneStepAndRedoDeletesThemAgain()
    {
        (FlverViewModel vm, StackHistory history) = Open(FlverWithSlots("a", "b", "c"));
        List<FlverMeshViewModel> before = vm.Meshes.ToList();

        await Run(vm.DeleteAllMeshesCommand);
        history.Undo();

        Assert.Equal(before, vm.Meshes);
        Assert.Empty(vm.SelectedMeshes);
        // One step: nothing is left to undo once it is undone.
        Assert.Empty(history.Undos);

        history.Redo();
        Assert.Empty(vm.Meshes);
        Assert.Empty(_unhandled);
    }

    [Fact]
    public async Task FortyMeshesAreAllDeletedAndAllRestored()
    {
        string[] slots = Enumerable.Range(0, 40).Select(i => $"slot_{i:00}").ToArray();
        (FlverViewModel vm, StackHistory history) = Open(FlverWithSlots(slots));
        List<FlverMeshViewModel> before = vm.Meshes.ToList();

        await Run(vm.DeleteAllMeshesCommand);
        Assert.Empty(vm.Meshes);

        history.Undo();
        Assert.Equal(before, vm.Meshes);
        Assert.Equal(slots.Select(s => $"root [{s}]"), vm.Meshes.Select(m => m.Name));
    }

    [Fact]
    public async Task TwoMeshesWithTheSameLabelAreBothDeletedAndBothRestored()
    {
        (FlverViewModel vm, StackHistory history) = Open(FlverWithSlots("same", "same"));
        List<FlverMeshViewModel> before = vm.Meshes.ToList();
        Assert.Equal(new[] { "root [same]", "root [same]" }, before.Select(m => m.Name));

        await Run(vm.DeleteAllMeshesCommand);
        Assert.Empty(vm.Meshes);

        history.Undo();
        Assert.Same(before[0], vm.Meshes[0]);
        Assert.Same(before[1], vm.Meshes[1]);
    }

    [Fact]
    public async Task ItCanRunOnlyWhileTheListHasMeshes()
    {
        (FlverViewModel vm, StackHistory history) = Open(FlverWithSlots("a"));
        Assert.True(CanRun(vm));

        await Run(vm.DeleteAllMeshesCommand);
        Assert.False(CanRun(vm));

        history.Undo();
        Assert.True(CanRun(vm));

        vm.SelectedMeshes.Add(vm.Meshes[0]);
        await Run(vm.DeleteSelectedMeshesCommand);
        Assert.Empty(vm.Meshes);
        Assert.False(CanRun(vm));

        (FlverViewModel empty, _) = Open(FlverWithSlots());
        Assert.False(CanRun(empty));
    }

    [Fact]
    public async Task AnErrorInTheStepIsLoggedAndTheViewModelStaysUsable()
    {
        (FlverViewModel vm, _) = Open(FlverWithSlots("a", "b"));
        _boxThrows = new InvalidOperationException("box failed");

        await Run(vm.DeleteAllMeshesCommand);

        Assert.Empty(_unhandled);
        Assert.Single(Errors);
        Assert.Equal(2, vm.Meshes.Count);

        _boxThrows = null;
        await Run(vm.DeleteAllMeshesCommand);
        Assert.Empty(vm.Meshes);
    }

    // A history whose Snapshot fails. Delete Selected Meshes takes the snapshot before it removes anything, so it fails
    // with the list unchanged.
    private sealed class FailingHistory : IHistory
    {
        public bool IsPaused { get; set; }
        public IObservable<bool> CanUndo => Observable.Return(false);
        public IObservable<bool> CanRedo => Observable.Return(false);
        public IObservable<bool> CanClear => Observable.Return(false);
        public void Snapshot(Action undo, Action redo) => throw new InvalidOperationException("snapshot failed");
        public bool Undo() => false;
        public bool Redo() => false;
        public void Clear() { }
    }

    [Fact]
    public async Task ADeleteMeshThatFailsIsLoggedAndTheViewModelStaysUsable()
    {
        var vm = new FlverViewModel(FlverWithSlots("a", "b"), TestBank.Bank(TypeA), new FailingHistory(),
            FlverViewModel.FlverVersion.DS3);
        AnswerBox(vm);
        List<FlverMeshViewModel> before = vm.Meshes.ToList();
        vm.SelectedMeshes.Add(vm.Meshes[0]);

        await Run(vm.DeleteSelectedMeshesCommand);

        Assert.Empty(_unhandled);
        Assert.Single(Errors);
        Assert.Equal(before, vm.Meshes);

        // The command still runs afterwards: a second try fails the same way and is logged again.
        await Run(vm.DeleteSelectedMeshesCommand);
        Assert.Empty(_unhandled);
        Assert.Equal(2, Errors.Count);
    }

    // Through the main window's view model: the FLVER is opened by the picker, its meshes come from the real Add
    // command, and Undo is the window's own, so Delete All shares the history with Add.
    private MainWindowViewModel _main = null!;
    private string? _pickerPath;

    private async Task<FlverViewModel> OpenEmptyFlverInMain()
    {
        // A DS3 FLVER (version 0x20014, so no game question) with one root node.
        var flver = new FLVER2();
        flver.Nodes.Add(new FLVER.Node { Name = "root", ParentIndex = -1, FirstChildIndex = -1, NextSiblingIndex = -1, PreviousSiblingIndex = -1 });
        string fbx = WriteFbx(new FixtureMesh("obj1", new double[] { 0 }, new[] { "mat_a" }, "AllSame", new[] { 0 }),
            new FixtureMesh("obj2", new double[] { 2 }, new[] { "mat_b" }, "AllSame", new[] { 0 }));
        string flverPath = Path.Combine(Path.GetDirectoryName(fbx)!, "open.flver");
        flver.Write(flverPath);

        _main = new MainWindowViewModel();
        MeshImportOptions options = TestBank.Options(TestBank.Bank(TypeA), TypeA);
        _main.GetMeshImportOptions.RegisterHandler(ctx => ctx.SetOutput(options));
        _main.GetFilePath.RegisterHandler(ctx => ctx.SetOutput(_pickerPath));
        _pickerPath = flverPath;
        await _main.OpenFlverCommand.Execute();
        // The test bank stands in for the DS3 bank, so the options above fit.
        _main.Flver!.MaterialInfoBank = TestBank.Bank(TypeA);
        AnswerBox(_main.Flver);

        _pickerPath = fbx;
        await _main.ImportFbxCommand.Execute();
        _main.Fbx!.SelectedMeshes.Clear();
        foreach (FbxMeshDataViewModel entry in _main.Fbx.MeshData) _main.Fbx.SelectedMeshes.Add(entry);
        await _main.AddToFlverCommand.Execute();
        return _main.Flver;
    }

    [Fact]
    public async Task AddThenDeleteAllThenUndoTwiceGivesTheFlverBeforeTheAdd()
    {
        FlverViewModel flver = await OpenEmptyFlverInMain();
        Assert.Equal(2, flver.Meshes.Count);
        int nodesAfterAdd = flver.Flver.Nodes.Count;

        await Run(flver.DeleteAllMeshesCommand);
        Assert.Empty(flver.Meshes);
        Assert.Equal(nodesAfterAdd, flver.Flver.Nodes.Count);

        await _main.UndoCommand.Execute();
        Assert.Equal(2, flver.Meshes.Count);
        await _main.UndoCommand.Execute();
        Assert.Empty(flver.Meshes);
        Assert.Equal(new[] { "root" }, flver.Flver.Nodes.Select(n => n.Name));
        Assert.Empty(_unhandled);
        Assert.Empty(Errors);
    }

    [Fact]
    public async Task AnAddIntoTheEmptiedFlverLetsItRunAgain()
    {
        FlverViewModel flver = await OpenEmptyFlverInMain();
        await Run(flver.DeleteAllMeshesCommand);
        Assert.False(CanRun(flver));

        await _main.AddToFlverCommand.Execute();

        Assert.Equal(2, flver.Meshes.Count);
        Assert.True(CanRun(flver));
    }

    [Fact]
    public async Task ASaveAfterDeleteAllWritesNoMeshesAndKeepsTheNodes()
    {
        FlverViewModel flver = await OpenEmptyFlverInMain();
        List<string> nodeNames = flver.Flver.Nodes.Select(n => n.Name).ToList();
        Assert.Equal(new[] { "root", "obj1", "obj2" }, nodeNames);

        await Run(flver.DeleteAllMeshesCommand);
        string saved = Path.Combine(Path.GetDirectoryName(_pickerPath!)!, "saved.flver");
        flver.Write(saved);
        FLVER2 read = FLVER2.Read(saved);

        Assert.Empty(read.Meshes);
        Assert.Empty(read.Materials);
        Assert.Empty(read.GXLists);
        Assert.Equal(nodeNames, read.Nodes.Select(n => n.Name));
    }
}
