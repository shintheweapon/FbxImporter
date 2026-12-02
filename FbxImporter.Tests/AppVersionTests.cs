using System.Reactive.Concurrency;
using System.Reflection;
using System.Xml.Linq;
using FbxImporter.Util;
using FbxImporter.ViewModels;
using ReactiveUI;

namespace FbxImporter.Tests;

/// <summary>
/// The app's version: written once as FbxImporterVersion in Directory.Build.props, carried by the built app, shown in
/// the window title. The expected version is read from that file, never from the code under test.
/// </summary>
[Collection("Logger")]
public class AppVersionTests : IDisposable
{
    private readonly IScheduler _mainScheduler = RxApp.MainThreadScheduler;

    public AppVersionTests() => RxApp.MainThreadScheduler = ImmediateScheduler.Instance;

    public void Dispose() => RxApp.MainThreadScheduler = _mainScheduler;

    // FbxImporterVersion from the repository's Directory.Build.props, found by walking up to FbxImporter.sln.
    private static string PropsVersion()
    {
        DirectoryInfo? folder = new(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "FbxImporter.sln"))) folder = folder.Parent;
        Assert.NotNull(folder);
        XDocument props = XDocument.Load(Path.Combine(folder!.FullName, "Directory.Build.props"));
        string? version = props.Descendants("FbxImporterVersion").SingleOrDefault()?.Value.Trim();
        Assert.False(string.IsNullOrEmpty(version), "Directory.Build.props has no FbxImporterVersion");
        return version!;
    }

    [Fact]
    public void TheAppCarriesTheVersionFromDirectoryBuildProps()
    {
        string? informational = typeof(MainWindowViewModel).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;

        Assert.NotNull(informational);
        Assert.Equal(PropsVersion(), informational!.Split('+')[0]);
    }

    [Fact]
    public void DisplayDropsTheCommit() => Assert.Equal("1.11.0-er.2", AppVersion.Display("1.11.0-er.2+abc123"));

    [Fact]
    public void DisplayKeepsAVersionWithoutACommit() => Assert.Equal("1.11.0-er.2", AppVersion.Display("1.11.0-er.2"));

    [Fact]
    public void DisplayOfNothingIsEmpty()
    {
        Assert.Equal("", AppVersion.Display(null));
        Assert.Equal("", AppVersion.Display(""));
    }

    [Fact]
    public void TheTitleShowsTheVersion() => Assert.Equal("FbxImporter " + PropsVersion(), new MainWindowViewModel().Title);
}
