using System.Reactive.Linq;
using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using FbxImporter.Views;

namespace FbxImporter.Tests;

/// <summary>
/// The real MainWindow on Avalonia's headless platform (nothing shows), sent DragEnter, DragOver and Drop as a drag
/// from Explorer sends them, with stand-in storage items. The window's own handlers for the file picker and the
/// "Replace the open FLVER?" box are answered by handlers registered after them, as the screenshot harness does, so
/// no dialog opens.
/// </summary>
[Collection("Logger")]
public class MainWindowDropTests : FbxFixture
{
    private MainWindow ShownWindow()
    {
        Logger.Instance.Lines.Clear();
        var window = new MainWindow();
        window.Show();
        window.ViewModel!.GetFilePath.RegisterHandler(ctx => ctx.SetOutput(null));
        window.ViewModel!.ConfirmReplaceFlver.RegisterHandler(ctx => ctx.SetOutput(false));
        return window;
    }

    private static DragEventArgs Raise(MainWindow window, RoutedEvent<DragEventArgs> routedEvent, IDataObject data)
    {
        // A drag source offers Copy; the window's handler decides what it takes.
        var args = new DragEventArgs(routedEvent, data, window, new Point(20, 20), KeyModifiers.None)
        {
            DragEffects = DragDropEffects.Copy
        };
        window.RaiseEvent(args);
        return args;
    }

    // Raises Drop and waits until the drop command, if it ran, has finished.
    private static async Task Drop(MainWindow window, IDataObject data)
    {
        Raise(window, DragDrop.DropEvent, data);
        await window.ViewModel!.OpenDroppedCommand.IsExecuting.Where(x => !x).FirstAsync().Timeout(TimeSpan.FromSeconds(60));
    }

    private static FixtureMesh OneQuad(string name) => new(name, new double[] { 0 }, Array.Empty<string>(), null, Array.Empty<int>());

    [AvaloniaFact]
    public void DraggingAnFbxShowsCopyOnEnterAndOver()
    {
        MainWindow window = ShownWindow();
        IDataObject data = DropData.Data(DropData.File(Path.Combine(Path.GetTempPath(), "m.fbx")));

        Assert.Equal(DragDropEffects.Copy, Raise(window, DragDrop.DragEnterEvent, data).DragEffects);
        Assert.Equal(DragDropEffects.Copy, Raise(window, DragDrop.DragOverEvent, data).DragEffects);
        window.Close();
    }

    [AvaloniaFact]
    public void DraggingAPngShowsNoDropOnEnterAndOver()
    {
        MainWindow window = ShownWindow();
        IDataObject data = DropData.Data(DropData.File(Path.Combine(Path.GetTempPath(), "m.png")));

        Assert.Equal(DragDropEffects.None, Raise(window, DragDrop.DragEnterEvent, data).DragEffects);
        Assert.Equal(DragDropEffects.None, Raise(window, DragDrop.DragOverEvent, data).DragEffects);
        window.Close();
    }

    [AvaloniaFact]
    public async Task DroppingAnFbxFillsTheFbxList()
    {
        MainWindow window = ShownWindow();
        string fbx = WriteFbx(OneQuad("dropped"));

        await Drop(window, DropData.Data(DropData.File(fbx)));

        Assert.Equal(new[] { "dropped" }, window.ViewModel!.Fbx!.MeshData.Select(x => x.Name));
        window.Close();
    }

    [AvaloniaFact]
    public async Task DroppingAPngChangesNothing()
    {
        MainWindow window = ShownWindow();
        string png = Path.Combine(Path.GetDirectoryName(WriteFbx(OneQuad("unused")))!, "m.png");
        File.WriteAllText(png, "");

        await Drop(window, DropData.Data(DropData.File(png)));

        Assert.Null(window.ViewModel!.Fbx);
        Assert.Null(window.ViewModel!.Flver);
        Assert.Empty(Logger.Instance.Lines);
        window.Close();
    }

    [AvaloniaFact]
    public async Task DroppingWhileBusyChangesNothing()
    {
        MainWindow window = ShownWindow();
        string fbx = WriteFbx(OneQuad("dropped"));
        window.ViewModel!.Progress.IsActive = true;

        Assert.Equal(DragDropEffects.None,
            Raise(window, DragDrop.DragOverEvent, DropData.Data(DropData.File(fbx))).DragEffects);
        await Drop(window, DropData.Data(DropData.File(fbx)));

        Assert.Null(window.ViewModel!.Fbx);
        Assert.Empty(Logger.Instance.Lines);
        window.Close();
    }
}
