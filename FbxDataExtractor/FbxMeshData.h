#pragma once

using namespace System;
using namespace System::Collections::Generic;
using namespace System::Numerics;

namespace FbxDataExtractor
{
	public ref class FbxVertexData
	{
	internal:
		FbxVertexData() {}
	public:
		Vector3 Position;

		Vector3 Normal;

		Vector4 Bitangent;

		List<Vector4>^ Tangents;

		List<Vector2>^ UVs;

		List<Vector4>^ Colors;

		array<String^>^ BoneNames;

		array<float>^ BoneWeights;
	};

	public ref class FbxMeshData
	{
	public:
		String^ Name;

		List<int>^ VertexIndices;

		List<FbxVertexData^>^ VertexData;

		// The mesh node's materials in slot order. Empty when the node has none; a name can appear twice.
		List<String^>^ MaterialNames;

		// One entry per triangle, in VertexIndices order: an index into MaterialNames, or -1 for no material.
		List<int>^ TriangleMaterials;

		static List<FbxMeshData^>^ Import(String^ path);
	internal:
		FbxMeshData(const char* name);
	private:
		// Import holds this while it uses the FBX SDK, so imports on different threads take turns.
		static Object^ ImportLock = gcnew Object();
	};
}
