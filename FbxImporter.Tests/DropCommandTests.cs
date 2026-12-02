using System.Reactive;
using System.Reactive.Concurrency;
using System.Reactive.Linq;
using FbxImporter.ViewModels;
using ReactiveUI;
using SoulsFormats;

namespace FbxImporter.Tests;

/// <summary>
/// Files dropped onto the window, through MainWindowViewModel's own drop command, answering only the "Replace the open
/// FLVER?" question and the file picker. FLVERs are written to the fixture folder and opened from there, as a drop
/// does; expected log lines are written out here.
/// </summary>
[Collection("Logger")]
public class DropCommandTests : FbxFixture
{
    private readonly IScheduler _mainScheduler = RxApp.MainThreadScheduler;
    private readonly IObserver<Exception> _defaultHandler = RxApp.DefaultExceptionHandler;
    private readonly List<Exception> _unhandled = new();
    private readonly List<MainWindowViewModel.ReplaceFlverArgs> _questions = new();
    private readonly MainWindowViewModel _vm;
    private bool _replace;
    private string? _pickerPath;

    public DropCommandTests()
    {
        Logger.Instance.Lines.Clear();
        RxApp.MainThreadScheduler = ImmediateScheduler.Instance;
        RxApp.DefaultExceptionHandler = Observer.Create<Exception>(e => _unhandled.Add(e));
        _vm = new MainWindowViewModel();
        _vm.ConfirmReplaceFlver.RegisterHandler(ctx =>
        {
            _questions.Add(ctx.Input);
            ctx.SetOutput(_replace);
        });
        _vm.GetFilePath.RegisterHandler(ctx => ctx.SetOutput(_pickerPath));
    }

    public override void Dispose()
    {
        RxApp.DefaultExceptionHandler = _defaultHandler;
        RxApp.MainThreadScheduler = _mainScheduler;
        base.Dispose();
    }

    // The fixture's own folder; WriteFbx always writes fixture.fbx there, so each test writes its FBX last.
    private string Folder => _fixtureFolder ??= Path.GetDirectoryName(WriteFbx(OneQuad("folder")))!;
    private string? _fixtureFolder;

    private static FixtureMesh OneQuad(string name) => new(name, new double[] { 0 }, Array.Empty<string>(), null, Array.Empty<int>());

    // A DS3 FLVER (version 0x20014, so no game question) with one root node, written beside the fixture's FBX files.
    private string WriteFlver(string name)
    {
        var flver = new FLVER2();
        flver.Nodes.Add(new FLVER.Node { Name = "root", ParentIndex = -1, FirstChildIndex = -1, NextSiblingIndex = -1, PreviousSiblingIndex = -1 });
        string path = Path.Combine(Folder, name);
        flver.Write(path);
        return path;
    }

    private async Task Drop(params string[] paths)
    {
        try { await _vm.OpenDroppedCommand.Execute(paths); }
        catch { /* the command's own error path is what the tests look at */ }
    }

    private List<string> Lines(string start) => Logger.Instance.Lines.Where(x => x.StartsWith(start)).ToList();

    private List<string> FbxNames() => _vm.Fbx?.MeshData.Select(x => x.Name).ToList() ?? new List<string>();

    [Fact]
    public async Task ADroppedFbxIsImported()
    {
        string fbx = WriteFbx(OneQuad("dropped"));

        await Drop(fbx);

        Assert.Equal(new[] { "dropped" }, FbxNames());
        Assert.Null(_vm.Flver);
        Assert.Empty(_unhandled);
    }

    [Fact]
    public async Task ADroppedFlverOpensWithoutAQuestionWhenNoneIsOpen()
    {
        string flver = WriteFlver("first.flver");

        await Drop(flver);

        Assert.NotNull(_vm.Flver);
        Assert.Contains("Successfully opened flver", Logger.Instance.Lines);
        Assert.Empty(_questions);
        Assert.Empty(_unhandled);
    }

    [Fact]
    public async Task CancelKeepsTheOpenFlverAndStillImportsTheFbx()
    {
        await Drop(WriteFlver("first.flver"));
        FlverViewModel first = _vm.Flver!;
        _replace = false;

        await Drop(WriteFlver("second.flver"), WriteFbx(OneQuad("dropped")));

        Assert.Same(first, _vm.Flver);
        Assert.Equal(new[] { new MainWindowViewModel.ReplaceFlverArgs("first.flver", "second.flver") }, _questions);
        Assert.Contains("Kept the open FLVER.", Logger.Instance.Lines);
        Assert.Equal(new[] { "dropped" }, FbxNames());
        Assert.Empty(_unhandled);
    }

    [Fact]
    public async Task ReplaceOpensTheDroppedFlver()
    {
        await Drop(WriteFlver("first.flver"));
        FlverViewModel first = _vm.Flver!;
        _replace = true;

        await Drop(WriteFlver("second.flver"));

        Assert.NotNull(_vm.Flver);
        Assert.NotSame(first, _vm.Flver);
        Assert.Single(_questions);
        Assert.Empty(_unhandled);
    }

    [Fact]
    public async Task TwoFlversAreRefusedWithALogLineAndNoQuestion()
    {
        await Drop(WriteFlver("a.flver"), WriteFlver("b.flver"));

        Assert.Null(_vm.Flver);
        Assert.Equal(new[] { "Warning: Drop one FLVER at a time: 2 were dropped." }, Lines("Warning:"));
        Assert.Empty(_questions);
        Assert.Empty(_unhandled);
    }

    [Fact]
    public async Task AFileThatIsNotAFlverIsLoggedAndTheFbxStillImports()
    {
        string notFlver = Path.Combine(Folder, "text.flver");
        File.WriteAllText(notFlver, "not a flver");

        await Drop(notFlver, WriteFbx(OneQuad("dropped")));

        Assert.Null(_vm.Flver);
        Assert.Contains(Lines("Error:"), x => x.Contains("is not a flver file", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(new[] { "dropped" }, FbxNames());
        Assert.Empty(_unhandled);
    }

    [Fact]
    public async Task AFlverThatFailsToOpenIsLoggedAndTheFbxStillImports()
    {
        string missing = Path.Combine(Folder, "missing.flver");

        await Drop(missing, WriteFbx(OneQuad("dropped")));

        Assert.Null(_vm.Flver);
        string error = Assert.Single(Lines("Error:"));
        Assert.StartsWith("Error: File not found: ", error);
        Assert.Contains("missing.flver", error);
        Assert.Equal(new[] { "dropped" }, FbxNames());
        Assert.Empty(_unhandled);
    }

    [Fact]
    public async Task AFileOfAnotherKindDoesNothing()
    {
        string png = Path.Combine(Folder, "picture.png");
        File.WriteAllText(png, "");

        await Drop(png);

        Assert.Null(_vm.Flver);
        Assert.Null(_vm.Fbx);
        Assert.Empty(Logger.Instance.Lines);
        Assert.Empty(_unhandled);
    }

    // Control: passes before the change too. Open (Ctrl+O) replaces the open FLVER without asking, as before.
    [Fact]
    public async Task OpenNeverAsksBeforeReplacing()
    {
        _pickerPath = WriteFlver("first.flver");
        await _vm.OpenFlverCommand.Execute();
        FlverViewModel first = _vm.Flver!;
        _pickerPath = WriteFlver("second.flver");

        await _vm.OpenFlverCommand.Execute();

        Assert.NotSame(first, _vm.Flver);
        Assert.Empty(_questions);
        Assert.Empty(_unhandled);
    }
}
