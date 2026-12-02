using System.Globalization;
using System.Text;
using FbxDataExtractor;

namespace FbxImporter.Tests;

/// <summary>
/// The FBX reader's material data: each mesh's material names in slot order and each triangle's material index.
/// Fixtures are hand-written ASCII FBX 7.4 files. Each mesh is made of unit quads placed at chosen x offsets, so a
/// triangle's expected material follows from where it lies (all its corners inside one quad's x range), not from the
/// order in which the FBX SDK writes the triangles.
/// </summary>
public class MaterialImportTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "material_import_" + Guid.NewGuid().ToString("N"));

    public MaterialImportTests() => Directory.CreateDirectory(_folder);

    public void Dispose() => Directory.Delete(_folder, true);

    /// <summary>One mesh: quads at x offsets, the materials connected to its node in slot order, and its material layer
    /// (null for none; "ByPolygon" with one index per quad, or "AllSame" with one index).</summary>
    private sealed record FixtureMesh(string Name, double[] QuadX, string[] Materials, string? Mapping, int[] Indices);

    private string WriteFbx(params FixtureMesh[] meshes)
    {
        var materialIds = new Dictionary<string, long>();
        foreach (string m in meshes.SelectMany(x => x.Materials).Distinct())
        {
            materialIds[m] = 9000 + materialIds.Count;
        }

        var objects = new StringBuilder();
        var connections = new StringBuilder();
        for (int i = 0; i < meshes.Length; i++)
        {
            FixtureMesh mesh = meshes[i];
            long geometryId = 1000 + i, modelId = 2000 + i;
            var vertices = new List<string>();
            var indices = new List<string>();
            var normals = new List<string>();
            for (int q = 0; q < mesh.QuadX.Length; q++)
            {
                double x = mesh.QuadX[q];
                foreach ((double vx, double vy) in new[] { (x, 0.0), (x + 1, 0.0), (x + 1, 1.0), (x, 1.0) })
                {
                    vertices.Add(string.Create(CultureInfo.InvariantCulture, $"{vx},{vy},0"));
                    normals.Add("0,0,1");
                }
                int b = q * 4;
                indices.Add($"{b},{b + 1},{b + 2},{-(b + 3) - 1}");
            }

            string materialLayer = "", materialLayerRef = "";
            if (mesh.Mapping is not null)
            {
                materialLayer = $$"""
                            LayerElementMaterial: 0 {
                                Version: 101
                                Name: ""
                                MappingInformationType: "{{mesh.Mapping}}"
                                ReferenceInformationType: "IndexToDirect"
                                Materials: *{{mesh.Indices.Length}} {
                                    a: {{string.Join(",", mesh.Indices)}}
                                }
                            }
                    """;
                materialLayerRef = """
                                LayerElement:  {
                                    Type: "LayerElementMaterial"
                                    TypedIndex: 0
                                }
                    """;
            }

            objects.Append($$"""
                    Geometry: {{geometryId}}, "Geometry::{{mesh.Name}}", "Mesh" {
                        Vertices: *{{vertices.Count * 3}} {
                            a: {{string.Join(",", vertices)}}
                        }
                        PolygonVertexIndex: *{{mesh.QuadX.Length * 4}} {
                            a: {{string.Join(",", indices)}}
                        }
                        GeometryVersion: 124
                        LayerElementNormal: 0 {
                            Version: 101
                            Name: ""
                            MappingInformationType: "ByPolygonVertex"
                            ReferenceInformationType: "Direct"
                            Normals: *{{normals.Count * 3}} {
                                a: {{string.Join(",", normals)}}
                            }
                        }
                {{materialLayer}}
                        Layer: 0 {
                            Version: 100
                            LayerElement:  {
                                Type: "LayerElementNormal"
                                TypedIndex: 0
                            }
                {{materialLayerRef}}
                        }
                    }
                    Model: {{modelId}}, "Model::{{mesh.Name}}", "Mesh" {
                        Version: 232
                    }

                """);
            connections.AppendLine($"    C: \"OO\",{modelId},0");
            connections.AppendLine($"    C: \"OO\",{geometryId},{modelId}");
            foreach (string m in mesh.Materials)
            {
                connections.AppendLine($"    C: \"OO\",{materialIds[m]},{modelId}");
            }
        }

        foreach ((string name, long id) in materialIds)
        {
            objects.Append($$"""
                    Material: {{id}}, "Material::{{name}}", "" {
                        Version: 102
                        ShadingModel: "phong"
                        MultiLayer: 0
                    }

                """);
        }

        string text = $$"""
            ; FBX 7.4.0 project file
            FBXHeaderExtension:  {
                FBXHeaderVersion: 1003
                FBXVersion: 7400
            }
            GlobalSettings:  {
                Version: 1000
            }
            Definitions:  {
                Version: 100
                Count: {{2 * meshes.Length + materialIds.Count}}
                ObjectType: "Model" {
                    Count: {{meshes.Length}}
                }
                ObjectType: "Geometry" {
                    Count: {{meshes.Length}}
                }
                ObjectType: "Material" {
                    Count: {{materialIds.Count}}
                }
            }
            Objects:  {
            {{objects}}
            }
            Connections:  {
            {{connections}}
            }
            """;
        string path = Path.Combine(_folder, "fixture.fbx");
        File.WriteAllText(path, text, new UTF8Encoding(false));
        return path;
    }

    /// <summary>The expected material index of each triangle, from geometry: the quad whose x range holds all three
    /// corners, mapped through the material index the fixture gave that quad.</summary>
    private static List<int> ExpectedByQuad(FbxMeshData mesh, double[] quadX, int[] quadMaterial)
    {
        var expected = new List<int>();
        for (int t = 0; t < mesh.VertexIndices.Count / 3; t++)
        {
            float[] xs = Enumerable.Range(0, 3).Select(k => mesh.VertexData[mesh.VertexIndices[3 * t + k]].Position.X).ToArray();
            int quad = Array.FindIndex(quadX, x => xs.All(v => v >= x - 1e-4 && v <= x + 1 + 1e-4));
            Assert.True(quad >= 0, $"triangle {t} lies in no single quad: x = {string.Join(", ", xs)}");
            expected.Add(quadMaterial[quad]);
        }
        return expected;
    }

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
