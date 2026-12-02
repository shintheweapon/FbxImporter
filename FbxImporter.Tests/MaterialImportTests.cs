using FbxDataExtractor;

namespace FbxImporter.Tests;

/// <summary>
/// The FBX reader's material data: each mesh's material names in slot order and each triangle's material index, read
/// from the fixtures of <see cref="FbxFixture"/>.
/// </summary>
public class MaterialImportTests : FbxFixture
{
    [Fact]
    public void TwoMaterialsByPolygonOnQuadsSurviveTriangulation()
    {
        double[] quadX = { 0, 2 };
        FbxMeshData mesh = Assert.Single(FbxMeshData.Import(WriteFbx(
            new FixtureMesh("two_quads", quadX, new[] { "mat_a", "mat_b" }, "ByPolygon", new[] { 0, 1 }))));

        Assert.Equal(new[] { "mat_a", "mat_b" }, mesh.MaterialNames);
        Assert.Equal(4, mesh.VertexIndices.Count / 3);
        Assert.Equal(ExpectedByQuad(mesh, quadX, new[] { 0, 1 }), mesh.TriangleMaterials);
    }

    [Fact]
    public void OneMaterialForTheWholeMeshWithAUnicodeName()
    {
        FbxMeshData mesh = Assert.Single(FbxMeshData.Import(WriteFbx(
            new FixtureMesh("one_mat", new double[] { 0, 2 }, new[] { "材质_ü" }, "AllSame", new[] { 0 }))));

        Assert.Equal(new[] { "材质_ü" }, mesh.MaterialNames);
        Assert.Equal(new[] { 0, 0, 0, 0 }, mesh.TriangleMaterials);
    }

    [Fact]
    public void AMeshWithoutMaterialsGetsNoNamesAndMinusOneForEveryTriangle()
    {
        FbxMeshData mesh = Assert.Single(FbxMeshData.Import(WriteFbx(
            new FixtureMesh("bare", new double[] { 0 }, Array.Empty<string>(), null, Array.Empty<int>()))));

        Assert.Empty(mesh.MaterialNames);
        Assert.Equal(new[] { -1, -1 }, mesh.TriangleMaterials);
    }

    [Fact]
    public void TwoObjectsSharingOneMaterialBothListIt()
    {
        List<FbxMeshData> meshes = FbxMeshData.Import(WriteFbx(
            new FixtureMesh("share_one", new double[] { 0 }, new[] { "mat_a" }, "AllSame", new[] { 0 }),
            new FixtureMesh("share_two", new double[] { 4 }, new[] { "mat_a" }, "AllSame", new[] { 0 })));

        Assert.Equal(new[] { "share_one", "share_two" }, meshes.Select(m => m.Name).Order());
        Assert.All(meshes, m =>
        {
            Assert.Equal(new[] { "mat_a" }, m.MaterialNames);
            Assert.Equal(new[] { 0, 0 }, m.TriangleMaterials);
        });
    }

    [Fact]
    public void AnIndexPastTheMaterialListGivesMinusOne()
    {
        double[] quadX = { 0, 2 };
        FbxMeshData mesh = Assert.Single(FbxMeshData.Import(WriteFbx(
            new FixtureMesh("bad_index", quadX, new[] { "mat_a" }, "ByPolygon", new[] { 0, 1 }))));

        Assert.Equal(new[] { "mat_a" }, mesh.MaterialNames);
        Assert.Equal(ExpectedByQuad(mesh, quadX, new[] { 0, -1 }), mesh.TriangleMaterials);
    }

    // Blender's exporter folds a material used in two slots into one (it writes AllSame), so this case comes from other
    // tools or hand-made files; the reader reports both slots as they are.
    [Fact]
    public void OneMaterialInTwoSlotsIsReportedTwice()
    {
        double[] quadX = { 0, 2 };
        FbxMeshData mesh = Assert.Single(FbxMeshData.Import(WriteFbx(
            new FixtureMesh("dup_slots", quadX, new[] { "mat_a", "mat_a" }, "ByPolygon", new[] { 0, 1 }))));

        Assert.Equal(new[] { "mat_a", "mat_a" }, mesh.MaterialNames);
        Assert.Equal(ExpectedByQuad(mesh, quadX, new[] { 0, 1 }), mesh.TriangleMaterials);
    }
}
