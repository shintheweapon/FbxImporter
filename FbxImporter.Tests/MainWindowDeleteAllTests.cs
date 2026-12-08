using System.Reactive.Linq;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FbxImporter.ViewModels;
using FbxImporter.Views;
using ReactiveHistory;
using SoulsFormats;

namespace FbxImporter.Tests;

/// <summary>
/// The Delete All Meshes button in the real MainWindow on Avalonia's headless platform (nothing shows), pressed through
/// its automation peer as assistive tools press it. The "Delete all meshes?" box is answered by a handler registered
/// after the view's own, so no dialog opens.
/// </summary>
[Collection("Logger")]
public class MainWindowDeleteAllTests
{
    private const string TypeA = "type_a.mtd";

    private static MainWindow ShownWindow()
    {
        Logger.Instance.Lines.Clear();
        var window = new MainWindow();
        window.Show();
        window.ViewModel!.GetFilePath.RegisterHandler(ctx => ctx.SetOutput(null));
        window.ViewModel!.ConfirmReplaceFlver.RegisterHandler(ctx => ctx.SetOutput(false));
        return window;
    }

    private static Button DeleteAllButton(MainWindow window) =>
        window.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Delete All Meshes");

    // Shows an in-memory FLVER with one mesh per slot name, lays the window out so the FLVER view is activated and has
    // registered its own box handler, then registers the test's answer after it.
    private static FlverViewModel ShowFlver(MainWindow window, bool answer, params string[] slots)
    {
        var flver = new FLVER2();
        flver.Nodes.Add(new FLVER.Node { Name = "root", ParentIndex = -1, FirstChildIndex = -1, NextSiblingIndex = -1, PreviousSiblingIndex = -1 });
        for (int i = 0; i < slots.Length; i++)
        {
            flver.Materials.Add(new FLVER2.Material { Name = slots[i], MTD = TypeA, GXIndex = -1 });
            flver.Meshes.Add(new FLVER2.Mesh { MaterialIndex = i, NodeIndex = 0 });
        }
        var vm = new FlverViewModel(flver, TestBank.Bank(TypeA), new StackHistory(), FlverViewModel.FlverVersion.DS3);
        window.ViewModel!.Flver = vm;
        Dispatcher.UIThread.RunJobs();
        Assert.Single(window.GetVisualDescendants().OfType<FlverView>());
        vm.ConfirmDeleteAll.RegisterHandler(ctx => ctx.SetOutput(answer));
        return vm;
    }

    private static void Press(Button button)
    {
        var invoke = (IInvokeProvider)ControlAutomationPeer.CreatePeerForElement(button);
        invoke.Invoke();
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void TheButtonIsOffWithNoFlverAndWithAnEmptyOneAndOnWithMeshes()
    {
        MainWindow window = ShownWindow();
        Dispatcher.UIThread.RunJobs();
        Assert.False(DeleteAllButton(window).IsEffectivelyEnabled);

        ShowFlver(window, true);
        Assert.False(DeleteAllButton(window).IsEffectivelyEnabled);

        ShowFlver(window, true, "a", "b");
        Assert.True(DeleteAllButton(window).IsEffectivelyEnabled);
        window.Close();
    }

    [AvaloniaFact]
    public void PressingItAndAnsweringDeleteEmptiesTheList()
    {
        MainWindow window = ShownWindow();
        FlverViewModel vm = ShowFlver(window, true, "a", "b", "c");

        Press(DeleteAllButton(window));

        Assert.Empty(vm.Meshes);
        Assert.False(DeleteAllButton(window).IsEffectivelyEnabled);
        window.Close();
    }

    [AvaloniaFact]
    public void PressingItAndAnsweringCancelChangesNothing()
    {
        MainWindow window = ShownWindow();
        FlverViewModel vm = ShowFlver(window, false, "a", "b", "c");
        List<FlverMeshViewModel> before = vm.Meshes.ToList();

        Press(DeleteAllButton(window));

        Assert.Equal(before, vm.Meshes);
        window.Close();
    }
}
