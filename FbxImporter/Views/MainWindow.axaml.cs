using System;
using System.Collections.Generic;
using System.Linq;
using System.Reactive;
using System.Threading.Tasks;
using Avalonia;
using System.Windows.Input;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.ReactiveUI;
using Avalonia.VisualTree;
using FbxImporter.ViewModels;
using MsBox.Avalonia;
using MsBox.Avalonia.Base;
using MsBox.Avalonia.Dto;
using MsBox.Avalonia.Models;
using ReactiveUI;

namespace FbxImporter.Views
{
    public partial class MainWindow : ReactiveWindow<MainWindowViewModel>
    {
        public MainWindow()
        {
            InitializeComponent();
            ViewModel = new MainWindowViewModel();
            DataContext = ViewModel;
            this.WhenActivated(d =>
            {
                d(ViewModel!.GetFilePath.RegisterHandler(GetFilePathAsync));
                d(ViewModel!.GetMeshImportOptions.RegisterHandler(GetMeshImportOptionsAsync));
                d(ViewModel!.GetTargetGame.RegisterHandler(GetTargetGame));
                d(ViewModel!.ConfirmReplaceFlver.RegisterHandler(ConfirmReplaceFlverAsync));
            });
            AddHandler(DragDrop.DragEnterEvent, OnDragOver);
            AddHandler(DragDrop.DragOverEvent, OnDragOver);
            AddHandler(DragDrop.DropEvent, OnDrop);
        }

        private void OnDragOver(object? sender, DragEventArgs e) =>
            e.DragEffects = FileDrop.Effects(e.Data, ViewModel!.Progress.IsActive);

        private void OnDrop(object? sender, DragEventArgs e)
        {
            e.DragEffects = FileDrop.Effects(e.Data, ViewModel!.Progress.IsActive);
            if (e.DragEffects == DragDropEffects.None) return;

            // Through ICommand, as a button runs a command: errors go to the command's own handler.
            ((ICommand)ViewModel.OpenDroppedCommand).Execute(FileDrop.LocalFilePaths(e.Data));
        }

        private async Task ConfirmReplaceFlverAsync(
            IInteractionContext<MainWindowViewModel.ReplaceFlverArgs, bool> interaction)
        {
            const string replace = "Replace";
            MessageBoxCustomParams messageBoxParams = new()
            {
                ButtonDefinitions = new List<ButtonDefinition>
                {
                    new() { Name = replace },
                    new() { Name = "Cancel", IsDefault = true, IsCancel = true }
                },
                CanResize = false,
                ContentHeader = "Replace the open FLVER?",
                ContentMessage = $"{interaction.Input.OpenName} is open. Open {interaction.Input.DroppedName} in its " +
                                 "place? Changes that aren't saved will be lost.",
                WindowStartupLocation = WindowStartupLocation.CenterOwner
            };
            IMsBox<string> messageBox = MessageBoxManager.GetMessageBoxCustom(messageBoxParams);
            string? answer = await messageBox.ShowWindowDialogAsync(this);
            interaction.SetOutput(answer == replace);
        }

        private async Task GetTargetGame(IInteractionContext<Unit, string?> interaction)
        {
            List<ButtonDefinition> buttonDefinitions = new()
            {
                new ButtonDefinition
                {
                    Name = "Elden Ring",
                    IsDefault = true
                },
                new ButtonDefinition
                {
                    Name = "Sekiro"
                }
            };

            MessageBoxCustomParams messageBoxParams = new()
            {
                ButtonDefinitions = buttonDefinitions,
                CanResize = false,
                ContentHeader = "Unable to determine target game",
                ContentMessage = "Could not determine target game, please specify.",
                WindowStartupLocation = WindowStartupLocation.CenterOwner
            };
            IMsBox<string> messageBox = MessageBoxManager.GetMessageBoxCustom(messageBoxParams);

            Window? mainWindow = (Window?)this.GetVisualRoot();
            if (mainWindow is null) throw new Exception("Main Window is null");
            string game = await messageBox.ShowWindowDialogAsync(mainWindow);
            interaction.SetOutput(game);
        }

        private async Task GetFilePathAsync(IInteractionContext<MainWindowViewModel.GetFilePathArgs, string?> interaction)
        {
            string? path;
            switch (interaction.Input.Mode)
            {
                case MainWindowViewModel.GetPathMode.Open:
                {
                    OpenFileDialog openFileDialog = new()
                    {
                        Title = interaction.Input.Title,
                        Filters = interaction.Input.Filters
                            .Select(x => new FileDialogFilter {Name = x.Name, Extensions = x.Extensions}).ToList(),
                        AllowMultiple = false
                    };

                    string[]? result = await openFileDialog.ShowAsync(this);
                    if (result is null || !result.Any())
                    {
                        path = null;
                        break;
                    }

                    path = result.First();
                    break;
                }
                case MainWindowViewModel.GetPathMode.Save:
                    SaveFileDialog saveFileDialog = new()
                    {
                        Title = interaction.Input.Title,
                        Filters = interaction.Input.Filters
                            .Select(x => new FileDialogFilter {Name = x.Name, Extensions = x.Extensions}).ToList()
                    };

                    path = await saveFileDialog.ShowAsync(this);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(interaction));
            }

            interaction.SetOutput(path);
        }

        private async Task GetMeshImportOptionsAsync(
            IInteractionContext<MeshImportOptionsViewModel, MeshImportOptions?> interaction)
        {
            MeshImportOptionsView meshImportView = new()
            {
                DataContext = interaction.Input
            };
            MeshImportOptions? options = await meshImportView.ShowDialog<MeshImportOptions?>(this);
            interaction.SetOutput(options);
        }

        private void Log_OnScrollChanged(object? sender, ScrollChangedEventArgs e)
        {
            if (e.ExtentDelta == Vector.Zero) return;
            
            ScrollViewer? log = sender as ScrollViewer;
            log?.ScrollToEnd();
        }
        
        private void InitializeComponent()
        {
            AvaloniaXamlLoader.Load(this);
        }
    }
}