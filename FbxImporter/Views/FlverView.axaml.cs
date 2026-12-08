using System.Collections.Generic;
using System.Reactive;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.ReactiveUI;
using Avalonia.VisualTree;
using FbxImporter.ViewModels;
using JetBrains.Annotations;
using MsBox.Avalonia;
using MsBox.Avalonia.Base;
using MsBox.Avalonia.Dto;
using MsBox.Avalonia.Enums;
using MsBox.Avalonia.Models;
using ReactiveUI;

namespace FbxImporter.Views;

[UsedImplicitly]
public partial class FlverView : ReactiveUserControl<FlverViewModel>
{
    public FlverView()
    {
        InitializeComponent();
        this.WhenActivated(d =>
        {
            d(ViewModel!.ShowMessage.RegisterHandler(HandleShowMessageInteraction));
            d(ViewModel!.ConfirmDeleteAll.RegisterHandler(ConfirmDeleteAllAsync));
        });
    }

    private async Task ConfirmDeleteAllAsync(IInteractionContext<int, bool> interaction)
    {
        const string delete = "Delete";
        MessageBoxCustomParams messageBoxParams = new()
        {
            ButtonDefinitions = new List<ButtonDefinition>
            {
                new() { Name = delete },
                new() { Name = "Cancel", IsDefault = true, IsCancel = true }
            },
            CanResize = false,
            ContentHeader = "Delete all meshes?",
            ContentMessage = $"Delete all {interaction.Input} meshes from the FLVER? Nodes are kept. You can undo this.",
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        IMsBox<string> messageBox = MessageBoxManager.GetMessageBoxCustom(messageBoxParams);
        string? answer = await messageBox.ShowWindowDialogAsync((Window)this.GetVisualRoot()!);
        interaction.SetOutput(answer == delete);
    }

    private async Task HandleShowMessageInteraction(IInteractionContext<(string, string), Unit> interaction)
    {
        (string title, string text) = interaction.Input;
        await ShowMessage(title, text);
        interaction.SetOutput(Unit.Default);
    }

    private async Task ShowMessage(string title, string text)
    {
        Window mainWindow = (Window) this.GetVisualRoot()!;
        IMsBox<ButtonResult>? messageBoxError = MessageBoxManager.GetMessageBoxStandard(title, text);
        await messageBoxError.ShowWindowAsync();
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }
}