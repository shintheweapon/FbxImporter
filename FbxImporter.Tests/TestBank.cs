using FbxImporter.ViewModels;
using SoulsAssetPipeline.FLVERImporting;
using SoulsFormats;

namespace FbxImporter.Tests;

/// <summary>
/// Minimal material banks for tests that turn FBX entries into FLVER meshes: each type has one vertex buffer holding
/// positions and normals only, and no GX items.
/// </summary>
internal static class TestBank
{
    public static FLVER2MaterialInfoBank Bank(params string[] types)
    {
        var bank = new FLVER2MaterialInfoBank();
        foreach (string type in types)
        {
            var layout = new FLVER2.BufferLayout
            {
                new FLVER.LayoutMember(FLVER.LayoutType.Float3, FLVER.LayoutSemantic.Position),
                new FLVER.LayoutMember(FLVER.LayoutType.Float3, FLVER.LayoutSemantic.Normal),
            };
            var def = new FLVER2MaterialInfoBank.MaterialDef { MTD = type };
            def.AcceptableVertexBufferDeclarations.Add(new FLVER2MaterialInfoBank.VertexBufferDeclaration { Buffers = { layout } });
            bank.MaterialDefs[type] = def;
            bank.DefaultGXItemDataExamples[type] = new List<byte[]>();
        }
        return bank;
    }

    public static MeshImportOptions Options(FLVER2MaterialInfoBank bank, string type) =>
        new() { MTD = type, MaterialInfoBank = bank, ErTangents = false, Weighting = WeightingMode.Static };
}
