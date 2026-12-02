using FbxImporter.Util;

namespace FbxImporter.Tests;

/// <summary>
/// The rules for files dropped onto the main window. The paths are never opened. Expected results and refusal texts
/// are written out here.
/// </summary>
public class DroppedFilesTests
{
    private static readonly string A = Path.Combine(Path.GetTempPath(), "folder_a");
    private static readonly string B = Path.Combine(Path.GetTempPath(), "folder_b");

    private static DroppedFiles.Plan Sort(params string[] paths) => DroppedFiles.Sort(paths);

    [Fact]
    public void OneFbxIsImported() =>
        Assert.Equal(new DroppedFiles.Plan(true, null, Path.Combine(A, "m.fbx"), null), Sort(Path.Combine(A, "m.fbx")));

    [Fact]
    public void OneFlverIsOpened() =>
        Assert.Equal(new DroppedFiles.Plan(true, Path.Combine(A, "m.flver"), null, null), Sort(Path.Combine(A, "m.flver")));

    [Fact]
    public void ExtensionsIgnoreLetterCase()
    {
        Assert.Equal(new DroppedFiles.Plan(true, null, Path.Combine(A, "M.FBX"), null), Sort(Path.Combine(A, "M.FBX")));
        Assert.Equal(new DroppedFiles.Plan(true, Path.Combine(A, "M.Flver"), null, null), Sort(Path.Combine(A, "M.Flver")));
    }

    [Fact]
    public void OneOfEachKindInEitherOrder()
    {
        var expected = new DroppedFiles.Plan(true, Path.Combine(A, "m.flver"), Path.Combine(B, "n.fbx"), null);
        Assert.Equal(expected, Sort(Path.Combine(A, "m.flver"), Path.Combine(B, "n.fbx")));
        Assert.Equal(expected, Sort(Path.Combine(B, "n.fbx"), Path.Combine(A, "m.flver")));
    }

    [Fact]
    public void TwoFlversAreRefusedWithTheCount() =>
        Assert.Equal(new DroppedFiles.Plan(true, null, null, "Drop one FLVER at a time: 2 were dropped."),
            Sort(Path.Combine(A, "m.flver"), Path.Combine(A, "n.flver")));

    [Fact]
    public void ThreeFbxsAreRefusedWithTheCount() =>
        Assert.Equal(new DroppedFiles.Plan(true, null, null, "Drop one FBX at a time: 3 were dropped."),
            Sort(Path.Combine(A, "m.fbx"), Path.Combine(A, "n.fbx"), Path.Combine(A, "o.fbx")));

    // Two files that share a name are still two files: their full paths differ.
    [Fact]
    public void TwoFbxsWithOneNameFromTwoFoldersAreRefused() =>
        Assert.Equal(new DroppedFiles.Plan(true, null, null, "Drop one FBX at a time: 2 were dropped."),
            Sort(Path.Combine(A, "same.fbx"), Path.Combine(B, "same.fbx")));

    [Fact]
    public void AFlverAndAnFbxSharingANameAreOneOfEach() =>
        Assert.Equal(new DroppedFiles.Plan(true, Path.Combine(A, "same.flver"), Path.Combine(B, "same.fbx"), null),
            Sort(Path.Combine(A, "same.flver"), Path.Combine(B, "same.fbx")));

    [Theory]
    [InlineData("m.flver.dcx")]
    [InlineData("m.png")]
    [InlineData("m")]
    [InlineData("m.fbx.bak")]
    public void OtherFilesAreNotAccepted(string name) =>
        Assert.Equal(new DroppedFiles.Plan(false, null, null, null), Sort(Path.Combine(A, name)));

    [Fact]
    public void AnEmptyDropIsNotAccepted() =>
        Assert.Equal(new DroppedFiles.Plan(false, null, null, null), Sort());

    [Fact]
    public void AGoodFileWithAnotherKindIsNotAccepted() =>
        Assert.Equal(new DroppedFiles.Plan(false, null, null, null), Sort(Path.Combine(A, "m.fbx"), Path.Combine(A, "m.png")));
}
