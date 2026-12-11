using System.Collections.ObjectModel;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FbxDataExtractor;
using FbxImporter.Util;
using FbxImporter.ViewModels;
using FbxImporter.Views;
using ReactiveHistory;
using SoulsFormats;

namespace FbxImporter.Tests;

/// <summary>
/// The two Add buttons under the FBX list in the real MainWindow on Avalonia's headless platform (nothing shows). Every
/// expected text is written out here. The options dialog is answered by a handler registered after the window's own.
/// Whether the texts fit is not tested here: the headless platform draws every glyph at a fixed stand-in width, so it was
/// checked on a capture of the real window instead.
/// </summary>
[Collection("Logger")]
public class MainWindowAddButtonsTests : FbxFixture
{
    private const string TypeA = "type_a.mtd";
    private const string AddSelected = "Add Selected to FLVER";
    private const string AddAll = "Add All to FLVER";

    // Runs a test on a shown MainWindow and closes it even when the test fails (a window left open breaks the next
    // window test with "Unable to locate IFontManagerImpl").
    private static void InWindow(Action<MainWindow> test)
    {
        Logger.Instance.Lines.Clear();
        var window = new MainWindow();
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try { test(window); }
        finally { window.Close(); }
    }

    private static List<Button> Buttons(MainWindow window) => window.GetVisualDescendants().OfType<Button>().ToList();

    private static Button ButtonNamed(MainWindow window, string text) =>
        Buttons(window).Single(b => b.Content as string == text);

    [AvaloniaFact]
    public void TheTwoButtonsReadAddSelectedAndAddAllWithTheirTooltips()
    {
        InWindow(window =>
        {
            Assert.Equal("Add the selected FBX meshes to the open FLVER", ToolTip.GetTip(ButtonNamed(window, AddSelected)));
            Assert.Equal("Add every mesh in the FBX list to the open FLVER, with one set of options",
                ToolTip.GetTip(ButtonNamed(window, AddAll)));
            Assert.DoesNotContain(Buttons(window), b => b.Content as string == "Add To Flver");
        });
    }

    [AvaloniaFact]
    public void EachButtonRunsItsCommandAndEnterStaysOnAddSelected()
    {
        InWindow(window =>
        {
            MainWindowViewModel vm = window.ViewModel!;
            Assert.Same(vm.AddToFlverCommand, ButtonNamed(window, AddSelected).Command);
            Assert.Same(vm.AddAllToFlverCommand, ButtonNamed(window, AddAll).Command);
            KeyBinding enter = window.KeyBindings.Single(k => k.Gesture == new KeyGesture(Key.Enter));
            Assert.Same(vm.AddToFlverCommand, enter.Command);
        });
    }

    [AvaloniaFact]
    public void PressingAddAllAddsEveryEntryOfTheList()
    {
        string fbx = WriteFbx(
            new FixtureMesh("obj1", new double[] { 0 }, new[] { "mat_a" }, "AllSame", new[] { 0 }),
            new FixtureMesh("obj2", new double[] { 2 }, new[] { "mat_b" }, "AllSame", new[] { 0 }));
        InWindow(window =>
        {
            MainWindowViewModel vm = window.ViewModel!;
            var flver = new FLVER2();
            flver.Nodes.Add(new FLVER.Node { Name = "root", ParentIndex = -1, FirstChildIndex = -1, NextSiblingIndex = -1, PreviousSiblingIndex = -1 });
            vm.Flver = new FlverViewModel(flver, TestBank.Bank(TypeA), new StackHistory(), FlverViewModel.FlverVersion.DS3);
            vm.Fbx = new FbxSceneDataViewModel
            {
                MeshData = new ObservableCollection<FbxMeshDataViewModel>(MeshParts.FromImport(FbxMeshData.Import(fbx), fbx))
            };
            vm.GetMeshImportOptions.RegisterHandler(ctx => ctx.SetOutput(TestBank.Options(TestBank.Bank(TypeA), TypeA)));
            Dispatcher.UIThread.RunJobs();

            var invoke = (IInvokeProvider)ControlAutomationPeer.CreatePeerForElement(ButtonNamed(window, AddAll));
            invoke.Invoke();
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(new[] { "obj1", "obj2" }, vm.Flver.Meshes.Select(m => flver.Nodes[m.Mesh.NodeIndex].Name));
        });
    }

    [AvaloniaFact]
    public void AddSelectedIsBlueAndAddAllGreenAtRestUnderTheMouseAndPressed()
    {
        string fbx = WriteFbx(
            new FixtureMesh("obj1", new double[] { 0 }, new[] { "mat_a" }, "AllSame", new[] { 0 }),
            new FixtureMesh("obj2", new double[] { 2 }, new[] { "mat_b" }, "AllSame", new[] { 0 }));
        InWindow(window =>
        {
            MainWindowViewModel vm = window.ViewModel!;
            var flver = new FLVER2();
            flver.Nodes.Add(new FLVER.Node { Name = "root", ParentIndex = -1, FirstChildIndex = -1, NextSiblingIndex = -1, PreviousSiblingIndex = -1 });
            vm.Flver = new FlverViewModel(flver, TestBank.Bank(TypeA), new StackHistory(), FlverViewModel.FlverVersion.DS3);
            vm.Fbx = new FbxSceneDataViewModel
            {
                MeshData = new ObservableCollection<FbxMeshDataViewModel>(MeshParts.FromImport(FbxMeshData.Import(fbx), fbx))
            };
            vm.Fbx.SelectedMeshes.Add(vm.Fbx.MeshData[0]);
            Dispatcher.UIThread.RunJobs();

            ButtonLook.AssertLook(window, AddSelected, hover: "#1976D2", rest: "#1565C0", pressed: "#0D47A1");
            ButtonLook.AssertLook(window, AddAll, hover: "#388E3C", rest: "#2E7D32", pressed: "#1B5E20");
            Assert.Empty(vm.Flver.Meshes);
        });
    }

    [AvaloniaFact]
    public void TheFourListButtonsRestOnFourDifferentColours()
    {
        InWindow(window =>
        {
            string[] texts = { "Delete Selected", "Delete All Meshes", AddSelected, AddAll };
            Assert.Equal(4, texts.Select(t => ButtonLook.Background(ButtonLook.Named(window, t))).Distinct().Count());
        });
    }

    // A control: the theme already fades a disabled button to half opacity, before and after the colours.
    [AvaloniaFact]
    public void WithNoFlverOpenTheFourListButtonsAreDisabledAndFaded()
    {
        InWindow(window =>
        {
            foreach (string text in new[] { "Delete Selected", "Delete All Meshes", AddSelected, AddAll })
            {
                Button button = ButtonLook.Named(window, text);
                Assert.False(button.IsEffectivelyEnabled, text);
                Assert.Equal(0.5, button.Opacity);
            }
        });
    }
}
