using System.Reactive.Concurrency;
using System.Reactive.Linq;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FbxImporter.ViewModels;
using FbxImporter.Views;
using ReactiveUI;
using SoulsFormats;

namespace FbxImporter.Tests;

/// <summary>
/// The File and Edit menus' wording and shortcuts, and the file picker titles and progress texts of the FLVER and FBX
/// commands. Every expected text is written out here.
/// </summary>
[Collection("Logger")]
public class FileMenuWordingTests : FbxFixture
{
    // Runs a test on a shown MainWindow and closes the window even when the test fails: a window left open by a
    // failed test made the next window test fail with "Unable to locate IFontManagerImpl" (3 of 3 runs).
    private static void InWindow(Action<MainWindow> test)
    {
        Logger.Instance.Lines.Clear();
        var window = new MainWindow();
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try { test(window); }
        finally { window.Close(); }
    }

    private static MenuItem TopMenu(MainWindow window, string header) =>
        window.GetLogicalDescendants().OfType<MenuItem>().Single(m => m.Header as string == header);

    // In the open File and Edit menus, every item's shortcut text starts at least 24 px after the end of its header,
    // measured in the laid-out template (header presenter and shortcut text are the theme's named parts).
    [AvaloniaFact]
    public void EachShortcutStandsClearOfItsHeader()
    {
        InWindow(window =>
        {
            foreach (string header in new[] { "_File", "_Edit" })
            {
                MenuItem menu = TopMenu(window, header);
                menu.Open();
                Dispatcher.UIThread.RunJobs();
                try
                {
                    foreach (MenuItem item in menu.Items.OfType<MenuItem>())
                    {
                        Visual presenter = item.GetVisualDescendants().OfType<ContentPresenter>()
                            .Single(c => c.Name == "PART_HeaderPresenter");
                        TextBlock gesture = item.GetVisualDescendants().OfType<TextBlock>()
                            .Single(t => t.Name == "PART_InputGestureText");
                        double headerEnd = presenter.TranslatePoint(new Point(presenter.Bounds.Width, 0), item)!.Value.X;
                        double gestureStart = gesture.TranslatePoint(new Point(0, 0), item)!.Value.X;
                        double textStart = gestureStart + gesture.Padding.Left;
                        Assert.True(textStart - headerEnd >= 24,
                            $"{item.Header}: shortcut starts {textStart - headerEnd:0.#} px after the header");
                    }
                }
                finally
                {
                    menu.Close();
                    Dispatcher.UIThread.RunJobs();
                }
            }
        });
    }

    // A menu's children in order: a MenuItem as "header|gesture", a separator as "-".
    private static List<string> Entries(MenuItem menu) =>
        menu.Items.Select(x => x switch
        {
            Separator => "-",
            MenuItem m => $"{m.Header}|{m.InputGesture}",
            _ => x?.GetType().Name ?? "null"
        }).ToList();

    [AvaloniaFact]
    public void TheFileMenuNamesFlverAndFbxAndShowsItsShortcuts()
    {
        InWindow(window =>
        {
            Assert.Equal(new[]
            {
                "_Open FLVER...|Ctrl+O",
                "_Save FLVER|Ctrl+S",
                "Save FLVER _As...|Ctrl+Shift+S",
                "-",
                "_Import FBX...|Ctrl+I"
            }, Entries(TopMenu(window, "_File")));
        });
    }

    [AvaloniaFact]
    public void TheEditMenuShowsItsShortcuts()
    {
        InWindow(window =>
        {
            Assert.Equal(new[] { "_Undo|Ctrl+Z", "_Redo|Ctrl+Y" }, Entries(TopMenu(window, "_Edit")));
        });
    }

    [AvaloniaFact]
    public void EachItemRunsItsCommandAndShowsTheGestureOfThatCommandsKeyBinding()
    {
        InWindow(window =>
        {
            MainWindowViewModel vm = window.ViewModel!;
            List<MenuItem> items = TopMenu(window, "_File").Items.OfType<MenuItem>()
                .Concat(TopMenu(window, "_Edit").Items.OfType<MenuItem>()).ToList();

            Assert.Equal(new ICommand[]
            {
                vm.OpenFlverCommand, vm.SaveFlverCommand, vm.SaveFlverAsCommand, vm.ImportFbxCommand, vm.UndoCommand,
                vm.RedoCommand
            }, items.Select(m => m.Command));
            foreach (MenuItem item in items)
            {
                KeyBinding binding = window.KeyBindings.Single(k => ReferenceEquals(k.Command, item.Command));
                Assert.Equal(binding.Gesture, item.InputGesture);
                Assert.Null(ToolTip.GetTip(item));
            }
        });
    }

    [AvaloniaFact]
    public void ClickingOpenFlverAsksThePickerWithTheNewTitle()
    {
        InWindow(window =>
        {
            var asked = new List<MainWindowViewModel.GetFilePathArgs>();
            window.ViewModel!.GetFilePath.RegisterHandler(ctx =>
            {
                asked.Add(ctx.Input);
                ctx.SetOutput(null);
            });
            MenuItem open = TopMenu(window, "_File").Items.OfType<MenuItem>().First();

            open.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(new[] { "Open FLVER" }, asked.Select(a => a.Title));
        });
    }

    // The view-model side: picker titles, filter names and progress texts. The progress text is set as the command
    // runs, which can be after its picker has opened, so every status set during the run is collected.
    private sealed class Recorder : IDisposable
    {
        private readonly IScheduler _mainScheduler = RxApp.MainThreadScheduler;
        public readonly MainWindowViewModel Vm;
        public readonly List<(string Title, string Filters)> Asked = new();
        public readonly List<string> Statuses = new();
        public string? Answer;

        public Recorder()
        {
            Logger.Instance.Lines.Clear();
            RxApp.MainThreadScheduler = ImmediateScheduler.Instance;
            Vm = new MainWindowViewModel();
            Vm.GetFilePath.RegisterHandler(ctx =>
            {
                Asked.Add((ctx.Input.Title, string.Join(" | ", ctx.Input.Filters.Select(f => f.Name))));
                ctx.SetOutput(Answer);
            });
            Vm.Progress.WhenAnyValue(p => p.Status).Subscribe(s => Statuses.Add(s));
        }

        public void Dispose() => RxApp.MainThreadScheduler = _mainScheduler;
    }

    private static async Task Run<T>(ReactiveCommand<System.Reactive.Unit, T> command)
    {
        try { await command.Execute(); }
        catch { /* the command's own error path is what the tests look at */ }
    }

    // A DS3 FLVER (version 0x20014, so no game question) with one root node, written to the fixture's folder.
    private string WriteFlver()
    {
        var flver = new FLVER2();
        flver.Nodes.Add(new FLVER.Node { Name = "root", ParentIndex = -1, FirstChildIndex = -1, NextSiblingIndex = -1, PreviousSiblingIndex = -1 });
        string folder = Path.GetDirectoryName(WriteFbx(new FixtureMesh("m", new double[] { 0 }, Array.Empty<string>(), null, Array.Empty<int>())))!;
        string path = Path.Combine(folder, "open.flver");
        flver.Write(path);
        return path;
    }

    [Fact]
    public async Task OpenFlverAsksWithItsTitleAndFiltersAndShowsItsProgress()
    {
        using var r = new Recorder();

        await Run(r.Vm.OpenFlverCommand);

        Assert.Equal(("Open FLVER", "FLVER Files | All Files"), Single(r));
        Assert.Contains("Opening FLVER...", r.Statuses);
    }

    [Fact]
    public async Task ImportFbxAsksWithItsTitleAndFiltersAndShowsItsProgress()
    {
        using var r = new Recorder();

        await Run(r.Vm.ImportFbxCommand);

        Assert.Equal(("Import FBX", "Autodesk FBX Files | All Files"), Single(r));
        Assert.Contains("Importing FBX...", r.Statuses);
    }

    [Fact]
    public async Task SaveFlverAsAsksWithItsTitleAndFiltersAndShowsItsProgress()
    {
        using var r = new Recorder();
        r.Answer = WriteFlver();
        await Run(r.Vm.OpenFlverCommand);
        r.Asked.Clear();
        r.Statuses.Clear();
        r.Answer = null;

        await Run(r.Vm.SaveFlverAsCommand);

        Assert.Equal(("Save FLVER As...", "FLVER Files | All Files"), Single(r));
        Assert.Contains("Saving FLVER...", r.Statuses);
    }

    [Fact]
    public async Task SaveFlverShowsItsProgress()
    {
        using var r = new Recorder();
        r.Answer = WriteFlver();
        await Run(r.Vm.OpenFlverCommand);
        r.Statuses.Clear();

        await Run(r.Vm.SaveFlverCommand);

        Assert.Contains("Saving FLVER...", r.Statuses);
        Assert.Contains(Logger.Instance.Lines, l => l.StartsWith("Saved flver to "));
    }

    private static (string, string) Single(Recorder r)
    {
        Assert.Single(r.Asked);
        return r.Asked[0];
    }
}
