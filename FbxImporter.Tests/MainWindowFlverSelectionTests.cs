using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FbxImporter.ViewModels;
using FbxImporter.Views;
using ReactiveHistory;
using SoulsFormats;

namespace FbxImporter.Tests;

/// <summary>
/// Selecting several meshes in the FLVER mesh list of the real MainWindow on Avalonia's headless platform (nothing
/// shows), with mouse clicks and key presses sent through the window as a user's would arrive, Shift and Ctrl included.
/// Expected selections are written here by slot letter.
/// </summary>
[Collection("Logger")]
public class MainWindowFlverSelectionTests
{
    private const string TypeA = "type_a.mtd";

    // Runs the test on a shown window and closes it even when the test fails, so the next window test can start.
    private static void InWindow(Action<MainWindow> test)
    {
        Logger.Instance.Lines.Clear();
        var window = new MainWindow();
        try
        {
            window.Show();
            window.ViewModel!.GetFilePath.RegisterHandler(ctx => ctx.SetOutput(null));
            window.ViewModel!.ConfirmReplaceFlver.RegisterHandler(ctx => ctx.SetOutput(false));
            test(window);
        }
        finally
        {
            window.Close();
        }
    }

    // Shows an in-memory FLVER with one mesh per slot letter and returns its view model.
    private static FlverViewModel ShowFlver(MainWindow window, string letters)
    {
        var flver = new FLVER2();
        flver.Nodes.Add(new FLVER.Node { Name = "root", ParentIndex = -1, FirstChildIndex = -1, NextSiblingIndex = -1, PreviousSiblingIndex = -1 });
        for (int i = 0; i < letters.Length; i++)
        {
            flver.Materials.Add(new FLVER2.Material { Name = letters[i].ToString(), MTD = TypeA, GXIndex = -1 });
            flver.Meshes.Add(new FLVER2.Mesh { MaterialIndex = i, NodeIndex = 0 });
        }
        var vm = new FlverViewModel(flver, TestBank.Bank(TypeA), new StackHistory(), FlverViewModel.FlverVersion.DS3);
        window.ViewModel!.Flver = vm;
        Dispatcher.UIThread.RunJobs();
        return vm;
    }

    private static ListBox MeshList(MainWindow window) =>
        window.GetVisualDescendants().OfType<FlverView>().Single().GetVisualDescendants().OfType<ListBox>().Single();

    private static Button DeleteButton(MainWindow window) =>
        window.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Delete Selected");

    // Clicks the list row at the index, with the modifier keys held.
    private static void Click(MainWindow window, int index, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        var item = (Control)MeshList(window).ContainerFromIndex(index)!;
        Point point = item.TranslatePoint(new Point(5, item.Bounds.Height / 2), window)!.Value;
        window.MouseDown(point, MouseButton.Left, modifiers);
        window.MouseUp(point, MouseButton.Left, modifiers);
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void ShiftSelectsARangeCtrlTakesOneOutAndDeleteRemovesTheSelected()
    {
        InWindow(window =>
        {
            FlverViewModel vm = ShowFlver(window, "ABC");
            List<FlverMeshViewModel> abc = vm.Meshes.ToList();
            Assert.Empty(vm.SelectedMeshes);
            Assert.False(DeleteButton(window).IsEffectivelyEnabled);

            Click(window, 0);
            Click(window, 2, RawInputModifiers.Shift);
            Assert.Equal(abc, vm.SelectedMeshes.OrderBy(m => abc.IndexOf(m)));
            Assert.True(DeleteButton(window).IsEffectivelyEnabled);

            Click(window, 1, RawInputModifiers.Control);
            Assert.Equal(new[] { abc[0], abc[2] }, vm.SelectedMeshes.OrderBy(m => abc.IndexOf(m)));

            window.KeyPress(Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(new[] { abc[1] }, vm.Meshes);
            Assert.Equal(new[] { abc[1] }, vm.SelectedMeshes);
        });
    }

    [AvaloniaFact]
    public void TheButtonIsNamedForSeveralMeshes()
    {
        InWindow(window =>
        {
            Button button = DeleteButton(window);
            Assert.Equal("Delete the selected meshes", ToolTip.GetTip(button));
        });
    }

    [AvaloniaFact]
    public void DeleteSelectedIsOrangeAndDeleteAllMeshesRedAtRestUnderTheMouseAndPressed()
    {
        InWindow(window =>
        {
            FlverViewModel vm = ShowFlver(window, "AB");
            Click(window, 0);

            ButtonLook.AssertLook(window, "Delete Selected", hover: "#C46200", rest: "#B35900", pressed: "#9A4D00");
            ButtonLook.AssertLook(window, "Delete All Meshes", hover: "#D32F2F", rest: "#C62828", pressed: "#B71C1C");
            Assert.Equal(2, vm.Meshes.Count);
        });
    }
}
