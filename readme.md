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

Every failed open, import, add, delete or save writes one line to the log, and the app stays open:
- a missing file: "File not found: " and its path;
- a file that cannot be read or written (an FBX the FBX SDK rejects, a FLVER of the wrong kind, a read-only or
  locked file): the file and the reason;
- anything else is a bug, and its line carries the full technical detail for a report.

A Save FLVER As that fails leaves Save FLVER writing to the file opened or saved before.

## Shared material slots (this fork)

An FBX object whose faces use several materials is split when the FBX is imported: the FBX list shows one entry per
material, so each entry can be added with its own material type. The entries are named after the object and the
material:
- `<object>_<material>` for each material, for example `cape_silk` and `cape_gold` for an object `cape`;
- `<object>_no_material` for faces without a material;
- `<object>_unnamed` for a material whose name is empty.

An object whose faces all use one material, or none, stays one entry with its own name and its vertices unchanged. A
material type written after `|` in the object's name, such as `cape|c[amsn]_e.matxml`, stays on every entry. When a
name is already in the list, the later entry gets the first free `_2`, `_3`, and so on.

An entry with a material gets a material slot named `<fbx file name>_<material>`, for example `body_cloth` for the
material `cloth` in `body.fbx`. Entries from the same file that use the same material share one slot when they are
added with the same material type:
- A slot name that was already in the FLVER when it was opened is not shared: the new slot gets the first free `_2`,
  `_3`, and so on, and the log says so. This also applies to slots saved from the same FBX file before the FLVER was
  opened again.
- A file with the same name in another folder is not shared either: its slot gets the next free number in the same way.
- The same material added with two material types gives two slots with the same name, and the log warns.
- An entry without a material keeps a slot named after the entry, as before.

The FLVER mesh list shows each mesh as `<node name> [<slot name>]`, for example `shirt [body_cloth]` and
`sleeve [body_cloth]`, for meshes added from an FBX and for meshes already in the FLVER. A mesh whose node is missing
or has no name shows its slot name alone.

## Drag and drop (this fork)

Files dragged from Explorer onto any part of the window open as the menu opens them:
- a `.flver` file opens as File > Open FLVER... does;
- a `.fbx` file imports as File > Import FBX... does.

The end of the name decides, in any letter case. One FLVER and one FBX can be dropped together: the FLVER opens
first, then the FBX imports, even if the FLVER could not be opened. Two FLVERs or two FBXs in one drop open nothing,
and the log says why. Any other file, a folder, or a drop while the app is busy shows the no-drop cursor and does
nothing. A compressed `.flver.dcx` can't be dropped; open it with File > Open FLVER...

When a FLVER is already open, a dropped FLVER first asks "Replace the open FLVER?". Cancel keeps the open one. The app
doesn't track unsaved changes, so it asks every time. File > Open FLVER... still replaces the open FLVER without
asking.

Windows doesn't let files from Explorer be dropped into a program running as administrator, so dropping works only
when FbxImporter runs normally.

## Delete Selected (this fork)

The FLVER mesh list selects several meshes: Shift+click selects a range, and Ctrl+click adds or removes one mesh.
**Delete Selected** (before: Delete Mesh), or the Delete key, deletes every selected mesh, and Undo (Ctrl+Z) brings
them all back in one step. Afterwards the mesh now where the first deleted one was is selected, or the last mesh when
nothing follows, so pressing Delete again goes on down the list. The nodes are kept. The button is disabled (shown
faded) while nothing is selected.

## Delete All Meshes (this fork)

**Delete All Meshes**, next to **Delete Selected** under the FLVER mesh list, removes every mesh from the open FLVER,
for example to put new meshes onto a template FLVER's skeleton. It first asks "Delete all meshes?" with the number of
meshes; Cancel changes nothing. The nodes are kept, as Delete Selected keeps them, and a saved FLVER with no meshes has
no materials either. Undo (Ctrl+Z) brings all the meshes back in one step. The button is disabled (shown faded) while
the list is empty.

## Add All to FLVER (this fork)

Under the FBX mesh list, **Add Selected to FLVER** (before: Add To Flver) adds the selected entries, and **Add All to
FLVER** adds every entry in the list, in list order, whatever is selected. Both ask for the import options once and use
them for every mesh they add; the material type starts from the first mesh's material. Cancel adds nothing. Undo
(Ctrl+Z) removes everything one press added in one step. Enter still runs Add Selected.

Add Selected is disabled (shown faded) until a FLVER is open and at least one entry is selected, and Add All until a
FLVER is open and the list has entries. (Before, opening a FLVER turned Add on even with nothing selected.)

## Button colours (this fork)

The four buttons under the mesh lists each have their own colour: **Add Selected to FLVER** blue, **Add All to FLVER**
green, **Delete Selected** orange and **Delete All Meshes** red, all with white text. A disabled button keeps its
colour, shown faded.

## Building a release zip (this fork)

The app's version is `FbxImporterVersion` in `Directory.Build.props` at the repository root, for example
`1.11.0-er.2`. The build writes it into `FbxImporter.dll`, and the window title shows it. Change it before a
release.

`tools\make-dist.ps1` makes a zip of the app in `dist\`, which git ignores:

```powershell
powershell -ExecutionPolicy Bypass -File tools\make-dist.ps1
```

It rebuilds the solution (Release, x64) with Visual Studio's MSBuild and flags that keep local paths out of the
binaries, checks that the built `FbxImporter.dll` carries the version from `Directory.Build.props`, then writes:
- `dist\FbxImporter.v<version>\win-x64\`: the app's files without `.pdb` files;
- `dist\FbxImporter.v<version>.zip`: the same files under one top folder `win-x64/`;
- `dist\FbxImporter.v<version>.txt`: the commit, the file count, and the zip's size and SHA-256.

It stops without a zip when any file contains the repository's path or the user profile path. It refuses to run
when tracked files have uncommitted changes, or when that version's folder or zip already exists.
