# FbxImporter

Tool for importing fbx meshes into flver model files. Works with Dark Souls 3, Sekiro and Elden Ring.
Ensures the correct vertex buffer layouts are used for all materials and supports multiple UV layers.

Special thanks to TKGP for Soulsformats and Meowmaritus for SoulsAssetPipeline as well as Amir for his help with testing.

## ER Tangents (this fork)

The mesh import options have an **ER Tangents** check box. It starts ticked for Elden Ring FLVERs and unticked for
the other games, and keeps the last choice made for each game.

Elden Ring's own models store each tangent along +V of their UVs, with W = +1 or -1 so that W * (normal x tangent)
points along +U. Normal maps are made for that frame. The FBX SDK's tangents point along +U, so with them a normal
map is read turned or with its channels swapped, depending on the Transform.

When ticked, the importer ignores the tangents in the FBX file and builds them from the mesh after the Transform:
for each vertex it adds up the +V and +U directions of the triangles around it, weighted by area, and makes the
+V sum perpendicular to the normal. The frame follows the mesh as it is after the Transform, and the file's tangents
are used only at vertices with no usable UV area, so every Transform preset gives the game's frame, with or without
tangents in the file. The unit tests check it under None, Mirror Z (the same matrix as Houdini), Blender/3ds Max and
Maya; Mirror X, Mirror Y and Custom have no test. Real imports were checked under None and Mirror Z, with a file that
carries no tangents. Unticked, the tangents are as in the upstream FbxImporter.

The convention was measured and checked in game on Elden Ring only; Dark Souls 3 and Sekiro were not checked.

## Cloth W (this fork)

Under ER Tangents, the **Cloth W (cloth materials only)** check box sets W, the bitangent sign, to -1 on every tangent
ER Tangents builds. Almost all of Elden Ring's own cloth meshes (meshes whose material has "cloth" in its name, used
for Havok cloth simulation) store W = -1 whatever the orientation of their UVs, unlike every other mesh. Use it only
with a cloth material: on other meshes, mirrored UV islands shade wrongly, and the log warns when the chosen material
has no "cloth" in its name. It needs ER Tangents and starts unticked for every import. The cloth frame was measured on
the game's files, not tested in game.

## Unicode text and error messages (this fork)

FBX files open from any folder and file name, in any language. Mesh and bone names are read as the UTF-8 text the
FBX SDK returns, so they keep their characters and match FLVER bone names written in the same characters.

Every failed open, import, add or save writes one line to the log, and the app stays open:
- a missing file: "File not found: " and its path;
- a file that cannot be read or written (an FBX the FBX SDK rejects, a FLVER of the wrong kind, a read-only or
  locked file): the file and the reason;
- anything else is a bug, and its line carries the full technical detail for a report.

A Save As that fails leaves Save writing to the file opened or saved before.

## Building a release zip (this fork)

`tools\make-dist.ps1` makes a zip of the app in `dist\`, which git ignores:

```powershell
powershell -ExecutionPolicy Bypass -File tools\make-dist.ps1 -Version 1.2.3-er.1
```

It rebuilds the solution (Release, x64) with Visual Studio's MSBuild and flags that keep local paths out of the
binaries, then writes:
- `dist\FbxImporter.v<version>\win-x64\`: the app's files without `.pdb` files;
- `dist\FbxImporter.v<version>.zip`: the same files under one top folder `win-x64/`;
- `dist\FbxImporter.v<version>.txt`: the commit, the file count, and the zip's size and SHA-256.

It stops without a zip when any file contains the repository's path or the user profile path. It refuses to run
when tracked files have uncommitted changes, or when that version's folder or zip already exists.
