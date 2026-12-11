using System.Runtime.InteropServices;

namespace FbxImporter.Tests;

/// <summary>
/// The built FbxImporter.exe carries the app's icon, so Explorer and the taskbar show it. The expected count is that of
/// upstream's v1.12.0 exe, which sets ApplicationIcon: Windows finds one icon in it.
/// </summary>
public class AppIconTests
{
    // With index -1 and no output arrays, ExtractIconEx returns the number of icons in the file.
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern uint ExtractIconEx(string file, int index, IntPtr[]? large, IntPtr[]? small, uint count);

    [Fact]
    public void TheBuiltExeCarriesTheAppIcon()
    {
        string exe = Path.Combine(AppContext.BaseDirectory, "FbxImporter.exe");
        Assert.True(File.Exists(exe), exe + " is missing");
        Assert.Equal(1u, ExtractIconEx(exe, -1, null, null, 0));
    }
}
