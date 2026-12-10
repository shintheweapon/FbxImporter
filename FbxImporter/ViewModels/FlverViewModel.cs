using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Reactive;
using System.Reactive.Linq;
using System.Threading.Tasks;
using DynamicData;
using DynamicData.Binding;
using FbxImporter.Util;
using ReactiveHistory;
using ReactiveUI;
using ReactiveUI.Fody.Helpers;
using SoulsAssetPipeline.FLVERImporting;
using SoulsFormats;
using ReactiveCommand = ReactiveUI.ReactiveCommand;

namespace FbxImporter.ViewModels;

public class FlverViewModel : ViewModelBase
{
    private readonly IHistory _history;

    private readonly SlotNames _slotNames;

    private static readonly Dictionary<FlverVersion, FLVER2MaterialInfoBank> MaterialInfoBanks = new();

    public static async Task<FLVER2MaterialInfoBank> LoadMaterialInfoBankAsync(FlverVersion version)
    {
        if (MaterialInfoBanks.TryGetValue(version, out FLVER2MaterialInfoBank? materialInfoBank))
            return materialInfoBank;
        string basePath = Path.Join(AppDomain.CurrentDomain.BaseDirectory, "SapResources", "FLVER2MaterialInfoBank");
        string xmlPath = Path.Join(basePath, $"Bank{version}.xml");
        materialInfoBank = await Task.Run(() => FLVER2MaterialInfoBank.ReadFromXML(xmlPath));
        MaterialInfoBanks.Add(version, materialInfoBank);
        return materialInfoBank;
    }

    public enum FlverVersion
    {
        DS3,
        SDT,
        ER,
        AC6,
        NR
    }

    public FlverViewModel(FLVER2 flver, FLVER2MaterialInfoBank materialInfoBank,  IHistory history,
        FlverVersion version)
    {
        Flver = flver;
        Version = version;
        _history = history;
        MaterialInfoBank = materialInfoBank;
        _slotNames = new SlotNames(flver.Materials.Select(x => x.Name));

        Meshes = new ObservableCollection<FlverMeshViewModel>(flver.Meshes.Select(x => new FlverMeshViewModel(flver, x)));
        
        IObservable<bool> isMeshSelected = SelectedMeshes.ToObservableChangeSet().ToCollection().Select(x => x.Count > 0);
        DeleteSelectedMeshesCommand = ReactiveCommand.Create(DeleteSelectedMeshesWithHistory, isMeshSelected);
        IObservable<bool> hasMeshes = this.WhenAnyValue(x => x.Meshes.Count).Select(x => x > 0);
        DeleteAllMeshesCommand = ReactiveCommand.CreateFromTask(DeleteAllMeshesAsync, hasMeshes);

        // These commands log their failure, so none reaches ReactiveUI's default handler, which ends the app.
        foreach (IHandleObservableErrors command in new IHandleObservableErrors[] { DeleteSelectedMeshesCommand, DeleteAllMeshesCommand })
        {
            command.ThrownExceptions.Subscribe(e => Logger.LogError(ErrorMessages.Describe(e)));
        }
    }

    public FLVER2 Flver { get; }

    /// <summary>
    /// The game the FLVER belongs to, as decided when it was opened.
    /// </summary>
    public FlverVersion Version { get; }

    public FLVER2MaterialInfoBank MaterialInfoBank { get; set; }

    public ObservableCollection<FlverMeshViewModel> Meshes { get; set; }

    /// <summary>
    /// The meshes selected in the FLVER mesh list (Shift and Ctrl select several), in the order they were selected.
    /// </summary>
    [Reactive] public ObservableCollection<FlverMeshViewModel> SelectedMeshes { get; set; } = new();

    /// <summary>
    /// Delete Selected Meshes: deletes every selected mesh in one undo step, then selects the mesh now where the first
    /// deleted one was (the last mesh when nothing follows). On while at least one mesh is selected.
    /// </summary>
    public ReactiveCommand<Unit, Unit> DeleteSelectedMeshesCommand { get; }

    public ReactiveCommand<Unit, Unit> DeleteAllMeshesCommand { get; }

    public Interaction<(string, string), Unit> ShowMessage { get; } = new();

    /// <summary>
    /// The "Delete all meshes?" question; its input is the number of meshes, its output true to delete them.
    /// </summary>
    public Interaction<int, bool> ConfirmDeleteAll { get; } = new();

    // One undo step for all meshes; the nodes stay, as with Delete Selected Meshes.
    private async Task DeleteAllMeshesAsync()
    {
        int count = Meshes.Count;
        if (!await ConfirmDeleteAll.Handle(count)) return;
        Meshes.ClearWithHistory(_history);
        SelectedMeshes.Clear();
        Logger.Log($"Deleted {count} meshes.");
    }

    private void DeleteSelectedMeshesWithHistory()
    {
        // In list order, whatever order they were selected in; a selected mesh no longer in the list (taken out by
        // Undo of an Add) is left out.
        List<(int Index, FlverMeshViewModel Mesh)> deleted = SelectedMeshes
            .Select(mesh => (Index: Meshes.IndexOf(mesh), Mesh: mesh))
            .Where(x => x.Index >= 0)
            .Distinct()
            .OrderBy(x => x.Index)
            .ToList();
        if (deleted.Count == 0) return;

        // Snapshot first: when it fails, the list is left as it was.
        _history.Snapshot(Undo, Redo);
        Redo();

        SelectedMeshes.Clear();
        if (Meshes.Count > 0)
        {
            SelectedMeshes.Add(Meshes[Math.Min(deleted[0].Index, Meshes.Count - 1)]);
        }
        return;

        void Redo()
        {
            for (int i = deleted.Count - 1; i >= 0; i--)
            {
                Meshes.RemoveAt(deleted[i].Index);
                SelectedMeshes.Remove(deleted[i].Mesh);
            }
        }

        // Back at their old places, lowest first, so each lands where it was.
        void Undo()
        {
            foreach ((int index, FlverMeshViewModel mesh) in deleted)
            {
                Meshes.Insert(index, mesh);
            }
        }
    }

    /// <summary>
    /// The FLVER mesh for an FBX list entry. An entry with a Blender material gets its slot name from
    /// <see cref="SlotNames"/>; an entry without one keeps the slot named after the entry.
    /// </summary>
    public FlverMeshViewModel MeshFrom(FbxMeshDataViewModel entry, MeshImportOptions options)
    {
        FlverMeshViewModel mesh = entry.ToFlverMesh(Flver, options);
        if (entry.MaterialName is not null)
        {
            string name = _slotNames.NameFor(entry.SourcePath, entry.MaterialName, options.MTD);
            mesh.Material.Name = name;
        }
        return mesh;
    }

    public void Write(string path)
    {
        Flver.Meshes = new List<FLVER2.Mesh>(Meshes.Select(x => x.Mesh));
        Flver.Materials = new List<FLVER2.Material>();
        Flver.GXLists = new List<FLVER2.GXList>();
        foreach (FlverMeshViewModel mesh in Meshes)
        {
            FLVER2.Material material = mesh.Material;
            int materialIndex = Flver.Materials.FindIndex(x => x.Name == material.Name && x.MTD == material.MTD);
            if (materialIndex == -1)
            {
                materialIndex = Flver.Materials.Count;
                Flver.Materials.Add(material);
                if (Flver.Header.Version >= 131098) material.Index = materialIndex;

                if (mesh.GxList is not null)
                {
                    int gxListIndex = Flver.GXLists.Count;
                    Flver.GXLists.Add(mesh.GxList);
                    material.GXIndex = gxListIndex;
                }
            }
            mesh.Mesh.MaterialIndex = materialIndex;
        }
        
        Flver.FixAllBoundingBoxes();
        if (Flver.Header.Version >= 131098)
        {
            Flver.AddNodesToSkeletons();
            Flver.SetNodeFlags();
        }

        // Soulsformats will corrupt the file if there is an exception on write so back up the file first and write it back to disk if the write fails.
        FLVER2? backupFlver;
        try
        {
            backupFlver = FLVER2.Read(path);
        }
        catch
        {
            backupFlver = null;
        }

        try
        {
            Flver.Write(path);
        }
        catch
        {
            backupFlver?.Write(path);
            throw;
        }
    }
}