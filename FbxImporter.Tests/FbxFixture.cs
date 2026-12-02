using System.Globalization;
using System.Text;
using FbxDataExtractor;

namespace FbxImporter.Tests;

/// <summary>
/// Hand-written ASCII FBX 7.4 fixtures for tests: meshes made of unit quads at chosen x offsets, with materials
/// connected in slot order and an optional material layer. A triangle's expected material follows from where it lies
/// (<see cref="ExpectedByQuad"/>), not from the order in which the FBX SDK writes triangles.
/// </summary>
public abstract class FbxFixture : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "fbx_fixture_" + Guid.NewGuid().ToString("N"));

    protected FbxFixture() => Directory.CreateDirectory(_folder);

    public virtual void Dispose() => Directory.Delete(_folder, true);

    /// <summary>One mesh: quads at x offsets, the materials connected to its node in slot order, and its material layer
    /// (null for none; "ByPolygon" with one index per quad, or "AllSame" with one index).</summary>
    protected sealed record FixtureMesh(string Name, double[] QuadX, string[] Materials, string? Mapping, int[] Indices);

    protected string WriteFbx(params FixtureMesh[] meshes)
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
    protected static List<int> ExpectedByQuad(FbxMeshData mesh, double[] quadX, int[] quadMaterial)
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
}
