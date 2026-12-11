using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace FbxImporter.Tests;

/// <summary>
/// Reads the colours a button of the real MainWindow shows at rest, with the mouse over it and with the mouse button
/// held, through the headless window's mouse. The background is read from the theme's PART_ContentPresenter, the part
/// the theme's own hover and pressed styles change. Expected colours are passed in by each test.
/// </summary>
internal static class ButtonLook
{
    public static Button Named(Window window, string text) =>
        window.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == text);

    public static Color Background(Button button) =>
        ((ISolidColorBrush)button.GetVisualDescendants().OfType<ContentPresenter>()
            .Single(p => p.Name == "PART_ContentPresenter").Background!).Color;

    public static Color Foreground(Button button) => ((ISolidColorBrush)button.Foreground!).Color;

    /// <summary>
    /// Checks an enabled button's text colour and its background at rest, under the mouse and while pressed. The mouse
    /// is moved off the button before it is released, so the button's command does not run.
    /// </summary>
    public static void AssertLook(Window window, string text, string hover, string rest, string pressed)
    {
        Button button = Named(window, text);
        Assert.True(button.IsEffectivelyEnabled, text + " should be enabled for this check");
        Point outside = new(window.Bounds.Width - 2, window.Bounds.Height - 2);
        Point centre = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;

        window.MouseMove(outside, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(Colors.White, Foreground(button));
        Assert.Equal(Color.Parse(rest), Background(button));

        window.MouseMove(centre, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(Color.Parse(hover), Background(button));

        window.MouseDown(centre, MouseButton.Left, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(Color.Parse(pressed), Background(button));

        window.MouseMove(outside, RawInputModifiers.LeftMouseButton);
        window.MouseUp(outside, MouseButton.Left, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
    }
}
