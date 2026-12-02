using Avalonia.Input;
using FbxImporter.Views;

namespace FbxImporter.Tests;

/// <summary>
/// Reading dragged items into paths, and the drag effect the window shows. Items are Avalonia's own file and folder
/// items in a real DataObject (<see cref="DropData"/>); expected paths are the ones each test builds. An item with
/// no local path can't be built outside Avalonia, so that case is not tested here.
/// </summary>
public class FileDropTests : IDisposable
{
    // A real folder: Avalonia's folder item needs it to exist. The files in it never need to.
    private readonly string Folder = Directory.CreateDirectory(
        Path.Combine(Path.GetTempPath(), "drop_folder_" + Guid.NewGuid().ToString("N"))).FullName;

    private string Flver => Path.Combine(Folder, "m.flver");
    private string Fbx => Path.Combine(Folder, "n.fbx");

    public void Dispose() => Directory.Delete(Folder, true);

    [Fact]
    public void FilesGiveTheirFullPathsInOrder() =>
        Assert.Equal(new[] { Fbx, Flver },
            FileDrop.LocalFilePaths(DropData.Data(DropData.File(Fbx), DropData.File(Flver))));

    [Fact]
    public void AFolderGivesNull() =>
        Assert.Null(FileDrop.LocalFilePaths(DropData.Data(DropData.File(Fbx), DropData.Folder(Folder))));

    [Fact]
    public void NoItemsGiveNull() => Assert.Null(FileDrop.LocalFilePaths(DropData.Data()));

    [Fact]
    public void DataWithoutFilesGivesNull() => Assert.Null(FileDrop.LocalFilePaths(new DataObject()));

    [Fact]
    public void AnAcceptedDropCopies() =>
        Assert.Equal(DragDropEffects.Copy, FileDrop.Effects(DropData.Data(DropData.File(Fbx)), busy: false));

    [Fact]
    public void ABusyAppTakesNothing() =>
        Assert.Equal(DragDropEffects.None, FileDrop.Effects(DropData.Data(DropData.File(Fbx)), busy: true));

    [Fact]
    public void AnotherKindOfFileIsNotTaken() =>
        Assert.Equal(DragDropEffects.None,
            FileDrop.Effects(DropData.Data(DropData.File(Path.Combine(Folder, "m.png"))), busy: false));

    [Fact]
    public void AFolderIsNotTaken() =>
        Assert.Equal(DragDropEffects.None, FileDrop.Effects(DropData.Data(DropData.Folder(Folder)), busy: false));

    // Refused with a log line on drop (two of a kind), so the drop is still taken.
    [Fact]
    public void TwoFlversAreTakenSoTheRefusalCanBeLogged() =>
        Assert.Equal(DragDropEffects.Copy,
            FileDrop.Effects(DropData.Data(DropData.File(Flver), DropData.File(Path.Combine(Folder, "o.flver"))),
                busy: false));
}
