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
/// Delete Selected Meshes on the FLVER mesh list, through FlverViewModel's own command and history. Each test names its
/// meshes by slot letter; the expected lists and selections are written here, never taken from the code under test.
/// Meshes are compared as objects, so a mesh brought back by Undo must be the same one that was deleted.
/// </summary>
[Collection("Logger")]
public class DeleteSelectedMeshesTests : FbxFixture
{
    private const string TypeA = "type_a.mtd";
    private readonly IScheduler _mainScheduler = RxApp.MainThreadScheduler;
    private readonly IObserver<Exception> _defaultHandler = RxApp.DefaultExceptionHandler;
    private readonly List<Exception> _unhandled = new();

    public DeleteSelectedMeshesTests()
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

    private static async Task Run<T>(ReactiveCommand<Unit, T> command)
    {
        try { await command.Execute(); }
        catch { /* the command's own error path is what the tests look at */ }
    }

    // An in-memory FLVER: a root node, then one material and one mesh (on the root node) per slot letter given.
    private static FLVER2 FlverWithSlots(string letters)
    {
        var flver = new FLVER2();
        flver.Nodes.Add(new FLVER.Node { Name = "root", ParentIndex = -1, FirstChildIndex = -1, NextSiblingIndex = -1, PreviousSiblingIndex = -1 });
        for (int i = 0; i < letters.Length; i++)
        {
            flver.Materials.Add(new FLVER2.Material { Name = letters[i].ToString(), MTD = TypeA, GXIndex = -1 });
            flver.Meshes.Add(new FLVER2.Mesh { MaterialIndex = i, NodeIndex = 0 });
        }
        return flver;
    }

    // Opens the FLVER and returns the view model, its history and each mesh by its slot letter, as opened.
    private static (FlverViewModel Vm, StackHistory History, Dictionary<char, FlverMeshViewModel> Mesh) Open(string letters)
    {
        var history = new StackHistory();
        var vm = new FlverViewModel(FlverWithSlots(letters), TestBank.Bank(TypeA), history, FlverViewModel.FlverVersion.DS3);
        Dictionary<char, FlverMeshViewModel> mesh = letters.Select((c, i) => (c, vm.Meshes[i])).ToDictionary(x => x.c, x => x.Item2);
        return (vm, history, mesh);
    }

    // Selects the meshes one at a time in the order given, as clicks would.
    private static void Select(FlverViewModel vm, Dictionary<char, FlverMeshViewModel> mesh, string letters)
    {
        vm.SelectedMeshes.Clear();
        foreach (char c in letters) vm.SelectedMeshes.Add(mesh[c]);
    }

    private static List<FlverMeshViewModel> Expected(Dictionary<char, FlverMeshViewModel> mesh, string letters) =>
        letters.Select(c => mesh[c]).ToList();

    private static bool CanRun(FlverViewModel vm) =>
        ((System.Windows.Input.ICommand)vm.DeleteSelectedMeshesCommand).CanExecute(null);

    [Fact]
    public async Task SeveralAreDeletedInOneStepAndTheMeshWhereTheFirstWasIsSelected()
    {
        (FlverViewModel vm, StackHistory history, var mesh) = Open("ABCDEF");
        Select(vm, mesh, "BCE");

        await Run(vm.DeleteSelectedMeshesCommand);

        Assert.Empty(_unhandled);
        Assert.Equal(Expected(mesh, "ADF"), vm.Meshes);
        Assert.Equal(Expected(mesh, "D"), vm.SelectedMeshes);
        Assert.Single(history.Undos);

        history.Undo();
        Assert.Equal(Expected(mesh, "ABCDEF"), vm.Meshes);
        Assert.Empty(history.Undos);

        history.Redo();
        Assert.Equal(Expected(mesh, "ADF"), vm.Meshes);
    }

    [Fact]
    public async Task TheOrderOfTheClicksDoesNotMatter()
    {
        (FlverViewModel vm, _, var mesh) = Open("ABCDEF");
        Select(vm, mesh, "EB");

        await Run(vm.DeleteSelectedMeshesCommand);

        Assert.Equal(Expected(mesh, "ACDF"), vm.Meshes);
        Assert.Equal(Expected(mesh, "C"), vm.SelectedMeshes);
    }

    [Fact]
    public async Task WhenNothingFollowsTheLastMeshIsSelected()
    {
        (FlverViewModel vm, _, var mesh) = Open("ABCDEF");
        Select(vm, mesh, "EF");

        await Run(vm.DeleteSelectedMeshesCommand);

        Assert.Equal(Expected(mesh, "ABCD"), vm.Meshes);
        Assert.Equal(Expected(mesh, "D"), vm.SelectedMeshes);
    }

    [Fact]
    public async Task AllSelectedEmptiesTheListAndUndoBringsAllBack()
    {
        (FlverViewModel vm, StackHistory history, var mesh) = Open("ABCDEF");
        Select(vm, mesh, "ABCDEF");

        await Run(vm.DeleteSelectedMeshesCommand);

        Assert.Empty(vm.Meshes);
        Assert.Empty(vm.SelectedMeshes);

        history.Undo();
        Assert.Equal(Expected(mesh, "ABCDEF"), vm.Meshes);
    }

    [Theory]
    [InlineData('B', "AC", 'C')]
    [InlineData('C', "AB", 'B')]
    public async Task OneSelectedWorksAsBefore(char deleted, string left, char selected)
    {
        (FlverViewModel vm, _, var mesh) = Open("ABC");
        Select(vm, mesh, deleted.ToString());

        await Run(vm.DeleteSelectedMeshesCommand);

        Assert.Equal(Expected(mesh, left), vm.Meshes);
        Assert.Equal(Expected(mesh, selected.ToString()), vm.SelectedMeshes);
    }

    [Fact]
    public void TheCommandIsOnOnlyWithAMeshSelected()
    {
        (FlverViewModel vm, _, var mesh) = Open("ABC");
        Assert.False(CanRun(vm));

        Select(vm, mesh, "B");
        Assert.True(CanRun(vm));

        Select(vm, mesh, "AC");
        Assert.True(CanRun(vm));

        vm.SelectedMeshes.Clear();
        Assert.False(CanRun(vm));
    }

    // A selected mesh can leave the list without being deleted here: Undo of an Add while an added mesh is selected.
    // The test opens the FLVER with its own history, so Undo of the Add (the main view model's history) and Undo of the
    // delete (the FLVER's) are told apart; the app shares one history between them.
    [Fact]
    public async Task ASelectedMeshThatLeftTheListIsIgnored()
    {
        var main = new MainWindowViewModel();
        main.GetMeshImportOptions.RegisterHandler(ctx => ctx.SetOutput(TestBank.Options(TestBank.Bank(TypeA), TypeA)));
        var history = new StackHistory();
        main.Flver = new FlverViewModel(FlverWithSlots("ABC"), TestBank.Bank(TypeA), history, FlverViewModel.FlverVersion.DS3);
        FlverViewModel vm = main.Flver;
        List<FlverMeshViewModel> abc = vm.Meshes.ToList();

        string fbx = WriteFbx(new FixtureMesh("obj1", new double[] { 0 }, new[] { "mat_a" }, "AllSame", new[] { 0 }));
        List<FbxMeshDataViewModel> entries = MeshParts.FromImport(FbxMeshData.Import(fbx), fbx);
        main.Fbx = new FbxSceneDataViewModel { MeshData = new ObservableCollection<FbxMeshDataViewModel>(entries) };
        main.Fbx.SelectedMeshes.Add(entries[0]);
        await main.AddToFlverCommand.Execute();
        FlverMeshViewModel added = vm.Meshes[3];

        vm.SelectedMeshes.Add(abc[2]);
        vm.SelectedMeshes.Add(added);
        await main.UndoCommand.Execute();
        Assert.Equal(abc, vm.Meshes);

        await Run(vm.DeleteSelectedMeshesCommand);

        Assert.Empty(_unhandled);
        Assert.Equal(new[] { abc[0], abc[1] }, vm.Meshes);
        Assert.Equal(new[] { abc[1] }, vm.SelectedMeshes);

        history.Undo();
        Assert.Equal(abc, vm.Meshes);
    }
}
