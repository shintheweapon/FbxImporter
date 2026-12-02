using FbxImporter.Util;

namespace FbxImporter.Tests;

/// <summary>
/// Slot names for the Blender materials of imported FBX files. The paths are never opened; they only have to differ
/// the way two files' full paths do. Expected names and log lines are written out here, from the test's own values.
/// </summary>
[Collection("Logger")]
public class SlotNamesTests
{
    private const string TypeA = "type_a.mtd";
    private const string TypeB = "type_b.mtd";
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "slot_names");
    private static readonly string BodyA = Path.Combine(Root, "a", "body.fbx");

    public SlotNamesTests() => Logger.Instance.Lines.Clear();

    private static List<string> Log => Logger.Instance.Lines.ToList();

    [Fact]
    public void TheSameFileAndMaterialShareOneName()
    {
        var names = new SlotNames(Array.Empty<string>());

        Assert.Equal("body_cloth", names.NameFor(BodyA, "cloth", TypeA));
        Assert.Equal("body_cloth", names.NameFor(BodyA, "cloth", TypeA));
        Assert.Empty(Log);
    }

    [Fact]
    public void TheSameFileInOtherLetterCaseSharesTheName()
    {
        var names = new SlotNames(Array.Empty<string>());

        Assert.Equal("body_cloth", names.NameFor(BodyA, "cloth", TypeA));
        Assert.Equal("body_cloth", names.NameFor(Path.Combine(Root, "A", "BODY.fbx"), "cloth", TypeA));
        Assert.Empty(Log);
    }

    [Fact]
    public void TheSameFileNameInOtherFoldersIsNumbered()
    {
        var names = new SlotNames(Array.Empty<string>());
        string bodyB = Path.Combine(Root, "b", "body.fbx"), bodyC = Path.Combine(Root, "c", "body.fbx");

        Assert.Equal("body_cloth", names.NameFor(BodyA, "cloth", TypeA));
        Assert.Equal("body_cloth_2", names.NameFor(bodyB, "cloth", TypeA));
        Assert.Equal("body_cloth_3", names.NameFor(bodyC, "cloth", TypeA));
        Assert.Equal(new[]
        {
            $"Slot name body_cloth is already in use, so material cloth of {bodyB} gets slot body_cloth_2.",
            $"Slot name body_cloth is already in use, so material cloth of {bodyC} gets slot body_cloth_3.",
        }, Log);
    }

    [Fact]
    public void ANameInTheFlverAtOpenIsNumbered()
    {
        var names = new SlotNames(new[] { "body_cloth", "body_cloth_2" });

        Assert.Equal("body_cloth_3", names.NameFor(BodyA, "cloth", TypeA));
        Assert.Equal(new[] { $"Slot name body_cloth is already in use, so material cloth of {BodyA} gets slot body_cloth_3." }, Log);
    }

    // Control: the save merge compares names exactly, so a name that differs only in case is another slot.
    [Fact]
    public void ANameDifferingOnlyInCaseIsNotTaken()
    {
        var names = new SlotNames(new[] { "Body_Cloth" });

        Assert.Equal("body_cloth", names.NameFor(BodyA, "cloth", TypeA));
        Assert.Empty(Log);
    }

    [Fact]
    public void MaterialsThatWriteTheSameAreNumbered()
    {
        var names = new SlotNames(Array.Empty<string>());

        Assert.Equal("body_a_b", names.NameFor(BodyA, "a|b", TypeA));
        Assert.Equal("body_a_b_2", names.NameFor(BodyA, "a_b", TypeA));
        Assert.Equal("body_a_b", names.NameFor(BodyA, "a|b", TypeA));
    }

    [Fact]
    public void AnEmptyMaterialNameIsUnnamed()
    {
        var names = new SlotNames(Array.Empty<string>());

        Assert.Equal("body_unnamed", names.NameFor(BodyA, "", TypeA));
    }

    [Fact]
    public void ASecondTypeIsWarnedAboutOnce()
    {
        var names = new SlotNames(Array.Empty<string>());

        Assert.Equal("body_cloth", names.NameFor(BodyA, "cloth", TypeA));
        Assert.Equal("body_cloth", names.NameFor(BodyA, "cloth", TypeB));
        Assert.Equal("body_cloth", names.NameFor(BodyA, "cloth", TypeB));
        Assert.Equal(new[]
        {
            $"Warning: Slot body_cloth is used with material types {TypeA} and {TypeB}; the saved FLVER gets one slot body_cloth for each.",
        }, Log);
    }
}
