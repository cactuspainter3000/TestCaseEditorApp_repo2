using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TestCaseEditorApp.Services;

namespace TestCaseEditorApp.MVVM.Domains.Workshop.ViewModels;

public partial class WorkshopReproViewModel
{
    public ObservableCollection<JamaDraftOption> DraftContainerParents { get; } = new();
    public ObservableCollection<JamaContainerKind> DraftContainerKinds { get; } = new();
    public ObservableCollection<JamaDraftOption> DraftContainerLookupOptions { get; } = new();
    [ObservableProperty] private JamaDraftOption? selectedDraftContainerParent;
    [ObservableProperty] private JamaContainerKind? selectedDraftContainerKind;
    [ObservableProperty] private JamaDraftOption? selectedDraftContainerLookup;
    [ObservableProperty] private string draftContainerName = string.Empty;
    [ObservableProperty] private string draftContainerSetKey = string.Empty;
    [ObservableProperty] private string draftContainerCreationPreview = string.Empty;
    public string DraftContainerLookupLabel => SelectedDraftContainerKind?.RequiredLookupField is { } field
        ? $"Required field: {SelectedDraftContainerKind.RequiredLookupLabel ?? field} (choose explicitly)" : "No additional required lookup";
    private DraftWorkspaceIdentity? _containerOptionsIdentity;
    private JamaCreateContainerRequest? _containerCreationPlan;
    private bool _containerOutcomeUnconfirmed;

    partial void OnSelectedDraftContainerKindChanged(JamaContainerKind? value)
    {
        DraftContainerLookupOptions.Clear();
        SelectedDraftContainerLookup = null;
        if (value != null)
            foreach (var option in value.RequiredLookupOptions) DraftContainerLookupOptions.Add(option);
        OnPropertyChanged(nameof(DraftContainerLookupLabel));
        InvalidateContainerCreationPreview();
    }

    partial void OnSelectedDraftContainerParentChanged(JamaDraftOption? value) => InvalidateContainerCreationPreview();
    partial void OnSelectedDraftContainerLookupChanged(JamaDraftOption? value) => InvalidateContainerCreationPreview();
    partial void OnDraftContainerNameChanged(string value) => InvalidateContainerCreationPreview();
    partial void OnDraftContainerSetKeyChanged(string value) => InvalidateContainerCreationPreview();

    private void InvalidateContainerCreationPreview()
    {
        _containerCreationPlan = null;
        DraftContainerCreationPreview = string.Empty;
    }

    [RelayCommand(CanExecute = nameof(CanRunDraftWorkflow))]
    private async Task LoadDraftContainerCreationOptionsAsync()
    {
        InvalidateContainerCreationPreview();
        DraftContainerParents.Clear();
        DraftContainerKinds.Clear();
        SelectedDraftContainerParent = null;
        SelectedDraftContainerKind = null;
        _containerOptionsIdentity = null;
        IsDraftWorkflowBusy = true;
        try
        {
            var workspace = RequireDraftWorkspace();
            var project = GetPublishProjectId(workspace) ?? throw new InvalidOperationException("No Jama project ID is saved.");
            var options = await _jamaConnectService.GetDraftContainerCreationOptionsAsync(project);
            EnsureDraftWorkspace(workspace);
            foreach (var parent in options.Parents) DraftContainerParents.Add(parent);
            foreach (var kind in options.Kinds) DraftContainerKinds.Add(kind);
            _containerOptionsIdentity = _draftSelectionIdentity;
            DraftWorkflowStatus = "Choose a parent, folder or set, name, and any required field. Preview before creating.";
        }
        catch (Exception ex)
        {
            DraftWorkflowStatus = $"Could not load folder/set creation options: {ex.Message}";
            TestCaseEditorApp.Services.Logging.Log.Error(ex, "Jama container options failed");
        }
        finally { IsDraftWorkflowBusy = false; }
    }

    [RelayCommand(CanExecute = nameof(CanRunDraftWorkflow))]
    private void PreviewDraftContainerCreation()
    {
        InvalidateContainerCreationPreview();
        try
        {
            if (_containerOutcomeUnconfirmed)
                throw new InvalidOperationException("A previous creation outcome is unconfirmed. Inspect Jama before trying again.");
            var workspace = RequireDraftWorkspace();
            if (_containerOptionsIdentity == null || _containerOptionsIdentity != _draftSelectionIdentity)
                throw new InvalidOperationException("Load folder/set creation options for this project first.");
            var project = GetPublishProjectId(workspace) ?? throw new InvalidOperationException("No Jama project ID is saved.");
            var parent = SelectedDraftContainerParent ?? throw new InvalidOperationException("Choose a parent location explicitly.");
            var kind = SelectedDraftContainerKind ?? throw new InvalidOperationException("Choose a folder or set type.");
            var testType = SelectedDraftItemType ?? throw new InvalidOperationException("Choose a Test Case item type.");
            if (string.IsNullOrWhiteSpace(DraftContainerName)) throw new InvalidOperationException("Enter a folder or set name.");
            if (kind.Category == "SET" && string.IsNullOrWhiteSpace(DraftContainerSetKey))
                throw new InvalidOperationException("Enter a set key.");
            if (parent.ChildItemType != null && parent.ChildItemType != testType.Id)
                throw new InvalidOperationException("The selected parent accepts a different item type.");
            if (kind.RequiredLookupField != null && SelectedDraftContainerLookup == null)
                throw new InvalidOperationException("Choose the required lookup value.");
            _containerCreationPlan = new JamaCreateContainerRequest(project, parent.Id, kind.Id, testType.Id,
                DraftContainerName.Trim(), kind.Category == "SET" ? DraftContainerSetKey.Trim() : null,
                kind.RequiredLookupField, SelectedDraftContainerLookup?.Id);
            DraftContainerCreationPreview = $"Project {project}; parent: {parent}; create {kind.Name}: {DraftContainerName.Trim()}\n" +
                $"Test Case type: {testType}; set key: {_containerCreationPlan.SetKey ?? "(not applicable)"}\n" +
                $"Required lookup: {kind.RequiredLookupLabel ?? kind.RequiredLookupField ?? "(none)"} = {SelectedDraftContainerLookup?.ToString() ?? "(none)"}\n" +
                "Creating changes Jama. Inspect the selected parent before retrying an unconfirmed outcome.";
            DraftWorkflowStatus = "Review the folder/set preview. Creation is a separate action.";
        }
        catch (Exception ex)
        {
            DraftWorkflowStatus = $"Folder/set preview unavailable: {ex.Message}";
            TestCaseEditorApp.Services.Logging.Log.Error(ex, "Jama container preview failed");
        }
    }

    [RelayCommand(CanExecute = nameof(CanRunDraftWorkflow))]
    private async Task ConfirmDraftContainerCreationAsync()
    {
        var plan = _containerCreationPlan;
        if (plan == null)
        {
            DraftWorkflowStatus = "Preview the folder or set before creating it.";
            return;
        }
        InvalidateContainerCreationPreview();
        IsDraftWorkflowBusy = true;
        try
        {
            var workspace = RequireDraftWorkspace();
            if (GetPublishProjectId(workspace) != plan.ProjectId ||
                _containerOptionsIdentity != _draftSelectionIdentity ||
                SelectedDraftItemType?.Id != plan.TestCaseTypeId)
                throw new InvalidOperationException("The project or Test Case type changed; create a new preview.");
            EnsureDraftWorkspace(workspace);
            _containerOutcomeUnconfirmed = true;
            var id = await _jamaConnectService.CreateDraftContainerAsync(plan);
            _containerOutcomeUnconfirmed = false;
            DraftWorkflowStatus = $"Created Jama folder/set ID {id}. Choose Load Jama Destinations again to select it.";
        }
        catch (Exception ex)
        {
            DraftWorkflowStatus = $"Folder/set creation stopped: {ex.Message} Inspect the chosen parent in Jama before retrying; the outcome may be unknown.";
            TestCaseEditorApp.Services.Logging.Log.Error(ex, "Jama container creation stopped");
        }
        finally { IsDraftWorkflowBusy = false; }
    }
}
