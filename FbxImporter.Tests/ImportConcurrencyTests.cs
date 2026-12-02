using System.Text;
using FbxDataExtractor;

namespace FbxImporter.Tests;

/// <summary>
/// FBX imports that overlap in time. The FBX SDK's setup is not safe to run on two threads at once; before
/// FbxMeshData.Import serialised its SDK work, overlapping imports killed the test process with an access violation
/// (0xC0000005 in FbxIOSettings.Create or FbxScene.Create), which happened when two test classes imported in parallel.
/// </summary>
public class ImportConcurrencyTests : IDisposable
{
    // One triangle, no materials or bones. ASCII FBX 7.4.
    private const string Fbx = """
        ; FBX 7.4.0 project file
        FBXHeaderExtension:  {
            FBXHeaderVersion: 1003
            FBXVersion: 7400
        }
        Definitions:  {
            Version: 100
            Count: 2
            ObjectType: "Model" {
                Count: 1
            }
            ObjectType: "Geometry" {
                Count: 1
            }
        }
        Objects:  {
            Geometry: 1000, "Geometry::tri", "Mesh" {
                Vertices: *9 {
                    a: 0,0,0,1,0,0,0,1,0
                }
                PolygonVertexIndex: *3 {
                    a: 0,1,-3
                }
                GeometryVersion: 124
                LayerElementNormal: 0 {
                    Version: 101
                    Name: ""
                    MappingInformationType: "ByPolygonVertex"
                    ReferenceInformationType: "Direct"
                    Normals: *9 {
                        a: 0,0,1,0,0,1,0,0,1
                    }
                }
                Layer: 0 {
                    Version: 100
                    LayerElement:  {
                        Type: "LayerElementNormal"
                        TypedIndex: 0
                    }
                }
            }
            Model: 2000, "Model::tri", "Mesh" {
                Version: 232
            }
        }
        Connections:  {
            C: "OO",2000,0
            C: "OO",1000,2000
        }
        """;

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "import_concurrency_" + Guid.NewGuid().ToString("N"));

    public ImportConcurrencyTests() => Directory.CreateDirectory(_folder);

    public void Dispose() => Directory.Delete(_folder, true);

    [Fact]
    public void OverlappingImportsAllSucceed()
    {
        string path = Path.Combine(_folder, "tri.fbx");
        File.WriteAllText(path, Fbx, new UTF8Encoding(false));
        const int threads = 8, rounds = 25;

        // A barrier lines the threads up before every round, so their imports start together.
        using var barrier = new Barrier(threads);
        var counts = new int[threads];
        Parallel.For(0, threads, new ParallelOptions { MaxDegreeOfParallelism = threads }, t =>
        {
            for (int r = 0; r < rounds; r++)
            {
                barrier.SignalAndWait();
                counts[t] += Assert.Single(FbxMeshData.Import(path)).VertexIndices.Count;
            }
        });

        Assert.All(counts, c => Assert.Equal(3 * rounds, c));
    }
}
