using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Reactive;
using System.Reactive.Linq;
using System.Threading.Tasks;
using ReactiveHistory;
using ReactiveUI;
using ReactiveUI.Fody.Helpers;
using SoulsFormats;
using FbxDataExtractor;
using FbxImporter.Util;
using SoulsAssetPipeline.FLVERImporting;

namespace FbxImporter.ViewModels
{
    public class MainWindowViewModel : ViewModelBase
    {
        public enum GetPathMode
        {
            Open,
            Save
        }

        private readonly IHistory _history;

        private MeshImportOptions? _meshImportOptionsCache;

        public MainWindowViewModel()
        {
            _history = new StackHistory();

            IObservable<bool> isFlverLoaded = this.WhenAnyValue(x => x.Flver).Select(x => x is not null);
            // On only while a FLVER is open and the current FBX list has a selection. Following the current list with
            // Switch keeps a missing list (null) at false, and a new list replaces the old one's selection.
            IObservable<bool> isFbxMeshSelected = this.WhenAnyValue(x => x.Fbx)
                .Select(fbx => fbx is null ? Observable.Return(false) : fbx.WhenAnyValue(y => y.IsMeshSelected))
                .Switch();
            IObservable<bool> canAddToFlver = isFbxMeshSelected
                .CombineLatest(isFlverLoaded, (selected, open) => selected && open);
            OpenFlverCommand = ReactiveCommand.CreateFromTask(OpenFlverAsync);
            SaveFlverCommand = ReactiveCommand.CreateFromTask(() => Task.Run(() => SaveFlver(FlverPath!)), isFlverLoaded);
            SaveFlverAsCommand = ReactiveCommand.CreateFromTask(SaveFlverAsAsync, isFlverLoaded);
            ImportFbxCommand = ReactiveCommand.CreateFromTask(ImportFbxAsync);
            OpenDroppedCommand = ReactiveCommand.CreateFromTask<IReadOnlyList<string>>(OpenDroppedAsync);
            IObservable<bool> canAddAllToFlver = this.WhenAnyValue(x => x.Fbx)
                .Select(fbx => fbx is not null && fbx.MeshData.Count > 0)
                .CombineLatest(isFlverLoaded, (entries, open) => entries && open);
            AddToFlverCommand = ReactiveCommand.CreateFromTask(
                () => AddToFlverAsync(Fbx!.SelectedMeshes.ToList()), canAddToFlver);
            AddAllToFlverCommand = ReactiveCommand.CreateFromTask(
                () => AddToFlverAsync(Fbx!.MeshData.ToList()), canAddAllToFlver);
            UndoCommand = ReactiveCommand.Create(_history.Undo, _history.CanUndo);
            RedoCommand = ReactiveCommand.Create(_history.Redo, _history.CanRedo);

            OpenFlverCommand.IsExecuting.Subscribe(x => ObserveProgress(x, "Opening FLVER..."));
            SaveFlverCommand.IsExecuting.Subscribe(x => ObserveProgress(x, "Saving FLVER..."));
            SaveFlverAsCommand.IsExecuting.Subscribe(x => ObserveProgress(x, "Saving FLVER..."));
            ImportFbxCommand.IsExecuting.Subscribe(x => ObserveProgress(x, "Importing FBX..."));
            OpenDroppedCommand.IsExecuting.Subscribe(x => ObserveProgress(x, "Opening dropped files..."));

            // Every command logs its failure, so none reaches ReactiveUI's default handler, which ends the app.
            foreach (IHandleObservableErrors command in new IHandleObservableErrors[]
                         { OpenFlverCommand, SaveFlverCommand, SaveFlverAsCommand, ImportFbxCommand, OpenDroppedCommand,
                           AddToFlverCommand, AddAllToFlverCommand, UndoCommand, RedoCommand })
            {
                command.ThrownExceptions.Subscribe(e => Logger.LogError(ErrorMessages.Describe(e)));
            }
        }

        [Reactive] public FlverViewModel? Flver { get; set; }

        [Reactive] public FbxSceneDataViewModel? Fbx { get; set; }

        /// <summary>The window title: the app's name and its version.</summary>
        public string Title => AppVersion.Current.Length == 0 ? "FbxImporter" : "FbxImporter " + AppVersion.Current;

        public ProgressViewModel Progress { get; } = new();

        private string? FlverPath { get; set; }

        public ObservableCollection<string> Log => Logger.Instance.Lines;

        public Interaction<GetFilePathArgs, string?> GetFilePath { get; } = new();

        public Interaction<Unit, string?> GetTargetGame { get; } = new();

        public Interaction<MeshImportOptionsViewModel, MeshImportOptions?> GetMeshImportOptions { get; } = new();

        /// <summary>Asked before a dropped FLVER replaces the open one; true to replace it.</summary>
        public Interaction<ReplaceFlverArgs, bool> ConfirmReplaceFlver { get; } = new();

        /// <summary>Opens the files dropped onto the window (their full paths), by the rules in
        /// <see cref="DroppedFiles"/>.</summary>
        public ReactiveCommand<IReadOnlyList<string>, Unit> OpenDroppedCommand { get; }

        public ReactiveCommand<Unit, Unit> SaveFlverCommand { get; }

        public ReactiveCommand<Unit, Unit> OpenFlverCommand { get; }

        public ReactiveCommand<Unit, Unit> SaveFlverAsCommand { get; }

        public ReactiveCommand<Unit, Unit> ImportFbxCommand { get; }

        public ReactiveCommand<Unit, Unit> AddToFlverCommand { get; }

        /// <summary>Adds every entry of the FBX list, in list order, with one options dialog and one Undo step.</summary>
        public ReactiveCommand<Unit, Unit> AddAllToFlverCommand { get; }

        public ReactiveCommand<Unit, bool> RedoCommand { get; }

        public ReactiveCommand<Unit, bool> UndoCommand { get; }

        private void ObserveProgress(bool isActive, string status)
        {
            Progress.IsActive = isActive;
            Progress.Status = status;
        }

        // Adds the given FBX list entries (the selection, or the whole list) with one options dialog, whose material
        // starts from the first entry's.
        private async Task AddToFlverAsync(List<FbxMeshDataViewModel> entries)
        {
            MeshImportOptionsViewModel optionsViewModel =
                new(entries[0].MTD, Flver!.MaterialInfoBank, _meshImportOptionsCache, Flver.Version);
            MeshImportOptions? options = await GetMeshImportOptions.Handle(optionsViewModel);
            if (options is null) return;

            _meshImportOptionsCache = options;

            AddToFlverWithHistory(options, entries);
        }

        private void AddToFlverWithHistory(MeshImportOptions options, List<FbxMeshDataViewModel> added)
        {
            // added: the entries added now; Redo adds these again, whatever the FBX list shows by then.
            int meshIndex = Flver!.Meshes.Count;
            int meshCount = added.Count;
            int nodeIndex = Flver.Flver.Nodes.FindLastIndex(x => !x.Flags.HasFlag(FLVER.Node.NodeFlags.Disabled)) + 1;
            int numAddedNodes = added.Count(x => Flver.Flver.Nodes.All(y => x.Name != y.Name));

            _history.Snapshot(Undo, Redo);
            Redo();
            return;

            void Undo()
            {
                for (int i = 0; i < meshCount; i++)
                {
                    Flver.Meshes.RemoveAt(meshIndex);
                }

                if (numAddedNodes == 0) return;
                
                FLVER.Node firstNode = Flver.Flver.Nodes[nodeIndex];
                // The first added node has no previous sibling when the FLVER had no enabled top-level node.
                if (firstNode.PreviousSiblingIndex >= 0)
                {
                    Flver.Flver.Nodes[firstNode.PreviousSiblingIndex].NextSiblingIndex = -1;
                }
                for (int i = 0; i < numAddedNodes; i++)
                {
                    Flver.Flver.Nodes.RemoveAt(nodeIndex);
                }
            }

            void Redo()
            {
                for (int i = 0; i < meshCount; i++)
                {
                    Flver.Meshes.Insert(meshIndex + i, Flver.MeshFrom(added[i], options));
                }
            }
        }

        // The path becomes the file's path only once the write succeeds, so a failed Save As leaves Save as it was.
        private void SaveFlver(string path)
        {
            Flver!.Write(path);
            FlverPath = path;
            Logger.Log($"Saved flver to {path}");
        }

        private async Task ImportFbxAsync()
        {
            List<FileTypeFilter> filters = new()
            {
                new FileTypeFilter("Autodesk FBX Files", new List<string> { "fbx" }),
                new FileTypeFilter("All Files", new List<string> { "*" })
            };
            GetFilePathArgs args = new("Import FBX", filters, GetPathMode.Open);
            string? fbxPath = await GetFilePath.Handle(args);
            if (fbxPath is null) return;

            await ImportFbxFromAsync(fbxPath);
        }

        private async Task ImportFbxFromAsync(string fbxPath)
        {
            Logger.Log($"Importing {Path.GetFileName(fbxPath)}...");
            List<FbxMeshDataViewModel> meshes = await Task.Run(() =>
                MeshParts.FromImport(FbxMeshData.Import(fbxPath), fbxPath));

            FbxSceneDataViewModel scene = new()
            {
                MeshData = new ObservableCollection<FbxMeshDataViewModel>(meshes)
            };

            Logger.Log("Import successful.");

            Fbx = scene;
        }

        private async Task OpenFlverAsync()
        {
            List<FileTypeFilter> filters = new()
            {
                new FileTypeFilter("FLVER Files", new List<string> { "flver" }),
                new FileTypeFilter("All Files", new List<string> { "*" })
            };
            GetFilePathArgs args = new("Open FLVER", filters, GetPathMode.Open);
            string? flverPath = await GetFilePath.Handle(args);
            if (flverPath is null) return;

            await OpenFlverFromAsync(flverPath);
        }

        private async Task OpenFlverFromAsync(string flverPath)
        {
            Logger.Log($"Opening {Path.GetFileName(flverPath)}...");
            FLVER2? flver;
            try
            {
                flver = await Task.Run(() => ReadFlver(flverPath));
                if (flver is null) return;
            }
            catch (InvalidDataException e)
            {
                Logger.LogWarning($"Strict read failed ({e.Message}); trying flexible mode. Data might be invalid.");

                BinaryReaderEx.IsFlexible = true;
                try
                {
                    flver = await Task.Run(() => ReadFlver(flverPath));
                    if (flver is null) return;
                }
                finally
                {
                    BinaryReaderEx.IsFlexible = false;
                }
            }

            FlverViewModel.FlverVersion? optionalVersion = flver.Header.Version switch
            {
                131092 => FlverViewModel.FlverVersion.DS3,
                131098 when flver.Materials.Any(x => x.MTD.Contains(".matxml")) => FlverViewModel.FlverVersion.ER,
                131098 => await GetTargetGame.Handle(Unit.Default) switch
                {
                    "Elden Ring" => FlverViewModel.FlverVersion.ER,
                    "Sekiro" => FlverViewModel.FlverVersion.SDT,
                    null => null,
                    _ => throw new ArgumentOutOfRangeException()
                },
                131099 => FlverViewModel.FlverVersion.AC6,
                131105 => FlverViewModel.FlverVersion.NR,
                _ => throw new InvalidDataException("Invalid Flver Version")
            };

            if (optionalVersion is not { } version) return;
            FLVER2MaterialInfoBank materialInfoBank = await FlverViewModel.LoadMaterialInfoBankAsync(version);

            _history.Clear();
            Flver = new FlverViewModel(flver, materialInfoBank, _history, version);
            FlverPath = flverPath;
            Logger.Log("Successfully opened flver");
        }

        private static FLVER2? ReadFlver(string? flverPath)
        {
            if (FLVER2.IsRead(flverPath, out FLVER2 flver)) return flver;
            Logger.LogError($"{flverPath} is not a flver file");
            return null;
        }

        private async Task SaveFlverAsAsync()
        {
            List<FileTypeFilter> filters = new()
            {
                new FileTypeFilter("FLVER Files", new List<string> { "flver" }),
                new FileTypeFilter("All Files", new List<string> { "*" })
            };
            GetFilePathArgs args = new("Save FLVER As...", filters, GetPathMode.Save);
            string? flverPath = await GetFilePath.Handle(args);
            if (flverPath is null) return;
            SaveFlver(flverPath);
        }

        // A dropped FBX imports whatever happened to the FLVER dropped with it: opened, kept, not a FLVER, the game
        // question cancelled, or an error, which is logged here as the commands log theirs.
        private async Task OpenDroppedAsync(IReadOnlyList<string> paths)
        {
            DroppedFiles.Plan plan = DroppedFiles.Sort(paths);
            if (!plan.Accepted) return;
            if (plan.Refusal is not null)
            {
                Logger.LogWarning(plan.Refusal);
                return;
            }

            if (plan.FlverPath is not null)
            {
                bool open = Flver is null || await ConfirmReplaceFlver.Handle(new ReplaceFlverArgs(
                    FlverPath is null ? "the open FLVER" : Path.GetFileName(FlverPath), Path.GetFileName(plan.FlverPath)));
                if (!open)
                {
                    Logger.Log("Kept the open FLVER.");
                }
                else
                {
                    try
                    {
                        await OpenFlverFromAsync(plan.FlverPath);
                    }
                    catch (Exception e)
                    {
                        Logger.LogError(ErrorMessages.Describe(e));
                    }
                }
            }

            if (plan.FbxPath is not null) await ImportFbxFromAsync(plan.FbxPath);
        }

        /// <param name="OpenName">The open FLVER's file name.</param>
        /// <param name="DroppedName">The dropped FLVER's file name.</param>
        public record ReplaceFlverArgs(string OpenName, string DroppedName);

        public record GetFilePathArgs(string Title, List<FileTypeFilter> Filters, GetPathMode Mode);

        public record FileTypeFilter(string Name, List<string> Extensions);
    }
}