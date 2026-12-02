using System.Reactive.Concurrency;
using FbxDataExtractor;
using FbxImporter.Util;
using FbxImporter.ViewModels;
using ReactiveUI;
using SoulsAssetPipeline.FLVERImporting;
using SoulsFormats;

namespace FbxImporter.Tests;

/// <summary>
/// Splitting imported meshes into one FBX list entry per material ("parts") and turning entries into FLVER meshes.
/// Expected values come from the fixture text and from where each quad lies, never from the code under test.
/// </summary>
[Collection("Logger")]
public class MeshPartsTests : FbxFixture
{
    private const string Mtd = "test_material.mtd";
    private readonly IScheduler _mainScheduler = RxApp.MainThreadScheduler;

    public MeshPartsTests()
    {
        RxApp.MainThreadScheduler = ImmediateScheduler.Instance;
    }

    public override void Dispose()
    {
        RxApp.MainThreadScheduler = _mainScheduler;
        base.Dispose();
    }

    // A material bank with one type whose single vertex buffer holds positions and normals only, and no GX items.
    private static MeshImportOptions Options()
    {
        var layout = new FLVER2.BufferLayout
        {
            new FLVER.LayoutMember(FLVER.LayoutType.Float3, FLVER.LayoutSemantic.Position),
            new FLVER.LayoutMember(FLVER.LayoutType.Float3, FLVER.LayoutSemantic.Normal),
        };
        var bank = new FLVER2MaterialInfoBank();
        var def = new FLVER2MaterialInfoBank.MaterialDef { MTD = Mtd };
        def.AcceptableVertexBufferDeclarations.Add(new FLVER2MaterialInfoBank.VertexBufferDeclaration { Buffers = { layout } });
        bank.MaterialDefs[Mtd] = def;
        bank.DefaultGXItemDataExamples[Mtd] = new List<byte[]>();
        return new MeshImportOptions { MTD = Mtd, MaterialInfoBank = bank, ErTangents = false, Weighting = WeightingMode.Static };
    }

    private static FLVER2 NewFlver() => new() { Header = { Version = 0x2001A } };

    // Control: passes on the code before parts exist, and must keep passing. Two quads at x 0 and 2 are 8 distinct
    // corners and 4 triangles (12 indices), counted from the fixture.
    [Fact]
    public void ToFlverMeshOfAOneMaterialObjectKeepsItsGeometry()
    {
        string path = WriteFbx(new FixtureMesh("one_mat", new double[] { 0, 2 }, new[] { "mat_a" }, "AllSame", new[] { 0 }));
        FbxMeshData mesh = Assert.Single(FbxMeshData.Import(path));
        FbxMeshDataViewModel entry = new(mesh.Name, mesh.VertexData, mesh.VertexIndices, null, path);

        FlverMeshViewModel result = entry.ToFlverMesh(NewFlver(), Options());

        Assert.Equal(8, result.Mesh.Vertices.Count);
        Assert.Equal(12, result.Mesh.FaceSets[0].Indices.Count);
        var expectedCorners = new[] { (0f, 0f), (1f, 0f), (1f, 1f), (0f, 1f), (2f, 0f), (3f, 0f), (3f, 1f), (2f, 1f) };
        Assert.Equal(expectedCorners.Order(), result.Mesh.Vertices.Select(v => (v.Position.X, v.Position.Y)).Order());
    }

    // Imports the fixture and builds the list from the meshes in the order of `order` (names), or by name.
    private (List<FbxMeshDataViewModel> Entries, List<FbxMeshData> Meshes, string Path) Load(string[]? order, params FixtureMesh[] meshes)
    {
        string path = WriteFbx(meshes);
        List<FbxMeshData> imported = FbxMeshData.Import(path);
        List<FbxMeshData> ordered = order is null
            ? imported.OrderBy(m => m.Name, StringComparer.Ordinal).ToList()
            : order.Select(n => imported.Single(m => m.Name == n)).ToList();
        return (MeshParts.FromImport(ordered, path), imported, path);
    }

    private static void AssertInsideQuad(FbxMeshDataViewModel entry, double quadX)
    {
        Assert.All(entry.Indices, i => Assert.InRange(entry.Vertices[i].Position.X, quadX - 1e-4, quadX + 1 + 1e-4));
    }

    private static FbxMeshDataViewModel Entry(List<FbxMeshDataViewModel> entries, string name) =>
        Assert.Single(entries, e => e.Name == name);

    private static IEnumerable<string> Names(List<FbxMeshDataViewModel> entries) => entries.Select(e => e.Name).Order(StringComparer.Ordinal);

    [Fact]
    public void TwoMaterialsGiveTwoEntriesWithTheirOwnTrianglesAndVertices()
    {
        var (entries, meshes, path) = Load(null,
            new FixtureMesh("two_quads", new double[] { 0, 2 }, new[] { "mat_a", "mat_b" }, "ByPolygon", new[] { 0, 1 }));
        var original = new HashSet<FbxVertexData>(Assert.Single(meshes).VertexData, ReferenceEqualityComparer.Instance);

        Assert.Equal(new[] { "two_quads_mat_a", "two_quads_mat_b" }, Names(entries));
        foreach ((string name, string material, double quadX) in new[] { ("two_quads_mat_a", "mat_a", 0.0), ("two_quads_mat_b", "mat_b", 2.0) })
        {
            FbxMeshDataViewModel entry = Entry(entries, name);
            Assert.Equal(material, entry.MaterialName);
            Assert.Equal(6, entry.Indices.Count);
            Assert.All(entry.Indices, i => Assert.InRange(i, 0, entry.Vertices.Count - 1));
            Assert.Equal(entry.Vertices.Count, entry.Indices.Distinct().Count());
            Assert.All(entry.Vertices, v => Assert.Contains(v, original));
            AssertInsideQuad(entry, quadX);
            Assert.Equal(Path.GetFullPath(path), entry.SourcePath);
        }
    }

    [Fact]
    public void OneMaterialKeepsTheObjectAsOneEntry()
    {
        var (entries, meshes, _) = Load(null, new FixtureMesh("one_mat", new double[] { 0, 2 }, new[] { "mat_a" }, "AllSame", new[] { 0 }));

        FbxMeshDataViewModel entry = Assert.Single(entries);
        Assert.Equal("one_mat", entry.Name);
        Assert.Equal("mat_a", entry.MaterialName);
        FbxMeshData mesh = Assert.Single(meshes);
        Assert.Equal(mesh.VertexData, entry.Vertices);   // same vertex objects in the same order
        Assert.Equal(mesh.VertexIndices, entry.Indices);
    }

    [Fact]
    public void ObjectsWithoutANameAreUnknownAndNumbered()
    {
        var (entries, _, _) = Load(null,
            new FixtureMesh("", new double[] { 0 }, new[] { "mat_a" }, "AllSame", new[] { 0 }),
            new FixtureMesh("", new double[] { 2 }, new[] { "mat_a" }, "AllSame", new[] { 0 }));

        Assert.Equal(new[] { "Unknown", "Unknown_2" }, Names(entries));
    }

    [Fact]
    public void NoMaterialKeepsTheObjectAsOneEntryWithoutAMaterial()
    {
        var (entries, _, _) = Load(null, new FixtureMesh("bare", new double[] { 0 }, Array.Empty<string>(), null, Array.Empty<int>()));

        FbxMeshDataViewModel entry = Assert.Single(entries);
        Assert.Equal("bare", entry.Name);
        Assert.Null(entry.MaterialName);
    }

    [Fact]
    public void FacesWithoutAMaterialBecomeANoMaterialEntry()
    {
        var (entries, _, _) = Load(null, new FixtureMesh("obj", new double[] { 0, 2 }, new[] { "mat_a" }, "ByPolygon", new[] { 0, -1 }));

        Assert.Equal(new[] { "obj_mat_a", "obj_no_material" }, Names(entries));
        Assert.Null(Entry(entries, "obj_no_material").MaterialName);
        AssertInsideQuad(Entry(entries, "obj_no_material"), 2);
        AssertInsideQuad(Entry(entries, "obj_mat_a"), 0);
    }

    [Fact]
    public void OneMaterialInTwoSlotsIsOneEntry()
    {
        var (entries, _, _) = Load(null, new FixtureMesh("dup", new double[] { 0, 2 }, new[] { "mat_a", "mat_a" }, "ByPolygon", new[] { 0, 1 }));

        FbxMeshDataViewModel entry = Assert.Single(entries);
        Assert.Equal("dup", entry.Name);
        Assert.Equal("mat_a", entry.MaterialName);
        Assert.Equal(12, entry.Indices.Count);
    }

    // The meshes are handed to MeshParts in the order of their leftmost corner, which the fixture sets, so the
    // expected numbering follows from the test alone (Import's own order is not guaranteed, and names repeat here).
    private List<FbxMeshDataViewModel> LoadOrderedByPosition(params FixtureMesh[] meshes)
    {
        string path = WriteFbx(meshes);
        List<FbxMeshData> ordered = FbxMeshData.Import(path).OrderBy(m => m.VertexData.Min(v => v.Position.X)).ToList();
        return MeshParts.FromImport(ordered, path);
    }

    [Fact]
    public void NamesThatAreTakenGetTheFirstFreeNumber()
    {
        List<FbxMeshDataViewModel> entries = LoadOrderedByPosition(
            new FixtureMesh("a_b", new double[] { 0, 2 }, new[] { "c", "d" }, "ByPolygon", new[] { 0, 1 }),
            new FixtureMesh("a", new double[] { 4, 6 }, new[] { "b_c", "e" }, "ByPolygon", new[] { 0, 1 }),
            new FixtureMesh("a_b_c", new double[] { 8 }, new[] { "f" }, "AllSame", new[] { 0 }),
            new FixtureMesh("x", new double[] { 10 }, new[] { "g" }, "AllSame", new[] { 0 }),
            new FixtureMesh("x_2", new double[] { 12 }, new[] { "g" }, "AllSame", new[] { 0 }),
            new FixtureMesh("x", new double[] { 14 }, new[] { "g" }, "AllSame", new[] { 0 }),
            new FixtureMesh("z_2", new double[] { 16 }, new[] { "g" }, "AllSame", new[] { 0 }),
            new FixtureMesh("z", new double[] { 18, 20 }, new[] { "2", "h" }, "ByPolygon", new[] { 0, 1 }));

        // In list order: a_b's parts, a's parts (a_b_c taken), a_b_c (taken twice), x, x_2, the second x (x and x_2
        // taken), z_2, then z's part for material "2" (z_2 taken, so z_2_2) and for "h".
        // Compared as sorted names: no expected name here depends on the order of parts within one mesh.
        Assert.Equal(new[] { "a_b_c", "a_b_c_2", "a_b_c_3", "a_b_d", "a_e", "x", "x_2", "x_3", "z_2", "z_2_2", "z_h" },
            Names(entries));
        Assert.Equal("b_c", Entry(entries, "a_b_c_2").MaterialName);
        Assert.Equal("f", Entry(entries, "a_b_c_3").MaterialName);
        Assert.Equal("2", Entry(entries, "z_2_2").MaterialName);
    }

    [Fact]
    public void ATypeSuffixStaysOnEveryPart()
    {
        var (entries, _, _) = Load(null,
            new FixtureMesh("cape|c[amsn]_e.matxml", new double[] { 0, 2 }, new[] { "mat_a", "mat_b" }, "ByPolygon", new[] { 0, 1 }));

        Assert.Equal(new[] { "cape_mat_a", "cape_mat_b" }, Names(entries));
        Assert.All(entries, e => Assert.Equal("c[amsn]_e.matxml", e.MTD));
    }

    [Fact]
    public void AMaterialWithAnEmptyNameIsCalledUnnamed()
    {
        var (entries, _, _) = Load(null, new FixtureMesh("obj", new double[] { 0, 2 }, new[] { "", "mat_b" }, "ByPolygon", new[] { 0, 1 }));

        Assert.Equal(new[] { "obj_mat_b", "obj_unnamed" }, Names(entries));
        Assert.Equal("", Entry(entries, "obj_unnamed").MaterialName);
    }

    [Fact]
    public void MaterialNamesThatCleanUpAlikeAreNumbered()
    {
        var (entries, _, _) = Load(null, new FixtureMesh("obj", new double[] { 0, 2 }, new[] { "a|b", "a_b" }, "ByPolygon", new[] { 0, 1 }));

        Assert.Equal(new[] { "obj_a_b", "obj_a_b_2" }, Names(entries));
        Assert.Equal(new[] { "a_b", "a|b" }, entries.Select(e => e.MaterialName!).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void ToFlverMeshOfEachPartKeepsOnlyThatPart()
    {
        var (entries, _, _) = Load(null,
            new FixtureMesh("two_quads", new double[] { 0, 2 }, new[] { "mat_a", "mat_b" }, "ByPolygon", new[] { 0, 1 }));

        foreach ((string name, double quadX) in new[] { ("two_quads_mat_a", 0.0), ("two_quads_mat_b", 2.0) })
        {
            FlverMeshViewModel result = Entry(entries, name).ToFlverMesh(NewFlver(), Options());
            Assert.Equal(4, result.Mesh.Vertices.Count);
            Assert.Equal(6, result.Mesh.FaceSets[0].Indices.Count);
            Assert.All(result.Mesh.Vertices, v => Assert.InRange(v.Position.X, quadX - 1e-4, quadX + 1 + 1e-4));
        }
    }
}
