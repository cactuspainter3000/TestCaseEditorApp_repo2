using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TestCaseEditorApp.MVVM.Domains.TestCaseCreation.Services;
using TestCaseEditorApp.MVVM.Models;
using TestCaseEditorApp.Services;

namespace TestCaseEditorApp.MVVM.Domains.Workshop.ViewModels;

public partial class DraftRequirementSelection : ObservableObject
{
    public DraftRequirementSelection(Requirement requirement) => Requirement = requirement;
    public Requirement Requirement { get; }
    [ObservableProperty] private bool isSelected;
    [ObservableProperty] private string result = string.Empty;
}

public sealed class DraftRequirementTreeNode : ObservableObject
{
    private readonly DraftRequirementSelection? _row;
    private DraftRequirementTreeNode? _parent;

    public DraftRequirementTreeNode(string label, DraftRequirementSelection? row = null)
    {
        Label = label;
        _row = row;
        if (row != null)
            row.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(DraftRequirementSelection.IsSelected)) NotifySelectionChanged();
                if (e.PropertyName == nameof(DraftRequirementSelection.Result)) OnPropertyChanged(nameof(Result));
            };
    }

    public string Label { get; }
    public string Result => _row?.Result ?? string.Empty;
    public ObservableCollection<DraftRequirementTreeNode> Children { get; } = new();
    public bool? IsSelected
    {
        get
        {
            if (_row != null) return _row.IsSelected;
            if (Children.All(child => child.IsSelected == true)) return true;
            if (Children.All(child => child.IsSelected == false)) return false;
            return null;
        }
        set
        {
            if (!value.HasValue) return;
            if (_row != null) _row.IsSelected = value.Value;
            else foreach (var child in Children) child.IsSelected = value.Value;
        }
    }

    public void Add(DraftRequirementTreeNode child)
    {
        child._parent = this;
        Children.Add(child);
    }

    private void NotifySelectionChanged()
    {
        OnPropertyChanged(nameof(IsSelected));
        _parent?.NotifySelectionChanged();
    }
}

public partial class WorkshopReproViewModel
{
    public ObservableCollection<DraftRequirementSelection> DraftRequirements { get; } = new();
    public ObservableCollection<DraftRequirementTreeNode> DraftRequirementTree { get; } = new();
    public ObservableCollection<JamaDraftOption> DraftItemTypes { get; } = new();
    public ObservableCollection<JamaDraftOption> DraftContainers { get; } = new();
    public ObservableCollection<JamaDraftOption> DraftRelationshipTypes { get; } = new();
    [ObservableProperty] private JamaDraftOption? selectedDraftItemType;
    [ObservableProperty] private JamaDraftOption? selectedDraftContainer;
    [ObservableProperty] private JamaDraftOption? selectedDraftRelationshipType;
    [ObservableProperty] private string draftWorkflowStatus = "Load requirements, check the subset to cover, then generate local drafts.";
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEditDraftSelection))]
    private bool isDraftWorkflowBusy;
    public bool CanEditDraftSelection => !IsDraftWorkflowBusy && !IsGeneratingTestCases;
    public string DraftSelectionSummary => $"Checked requirements: {DraftRequirements.Count(row => row.IsSelected)} / {DraftRequirements.Count}";
    [ObservableProperty] private string draftPublicationPreview = string.Empty;
    private DraftWorkspaceIdentity? _draftSelectionIdentity;
    private DraftWorkspaceIdentity? _draftOptionsIdentity;
    private DraftPublishPlan? _draftPublishPlan;
    private const string DraftPending = "AI Draft - creation outcome unconfirmed";
    private const string DraftCreated = "AI Draft - created, link pending";
    private const string DraftPublished = "AI Draft - published and linked";
    private sealed record DraftPublishEntry(Requirement Requirement, TestCase TestCase, string RequirementApiId,
        string ExistingCaseApiId, string PublicationStatus, string Name, string Description, string StepsJson);
    private sealed record DraftPublishPlan(Workspace Workspace, int ProjectId, JamaDraftOption Container,
        JamaDraftOption ItemType, JamaDraftOption RelationshipType, List<DraftPublishEntry> Entries);
    private sealed record DraftWorkspaceIdentity(string Path, int? JamaProjectId, string? LlmWorkspace);

    private DraftWorkspaceIdentity? GetDraftWorkspaceIdentity(Workspace? workspace)
    {
        var path = _workspaceContext.CurrentWorkspaceInfo?.Path;
        return workspace == null || string.IsNullOrWhiteSpace(path) ? null :
            new(Path.GetFullPath(path).ToUpperInvariant(), GetPublishProjectId(workspace),
                workspace.AnythingLLMWorkspaceSlug ?? workspace.AnythingLLMWorkspaceName);
    }

    private bool IsCurrentDraftWorkspace(Workspace? workspace) =>
        _draftSelectionIdentity != null &&
        GetDraftWorkspaceIdentity(workspace) == _draftSelectionIdentity &&
        GetDraftWorkspaceIdentity(_workspaceContext.CurrentWorkspace) == _draftSelectionIdentity;

    private bool CanRunDraftWorkflow() => !IsDraftWorkflowBusy && !IsGeneratingTestCases;

    partial void OnIsDraftWorkflowBusyChanged(bool value)
    {
        NotifyPlanningCommands();
        NotifyEngineeringReviewCommands();
        GenerateTestCasesCommand.NotifyCanExecuteChanged();
        LoadDraftRequirementsCommand.NotifyCanExecuteChanged();
        ExportJamaSchemaIndexCommand.NotifyCanExecuteChanged();
        ExportReviewPackageCommand.NotifyCanExecuteChanged();
        SelectAllDraftRequirementsCommand.NotifyCanExecuteChanged();
        ClearDraftRequirementSelectionCommand.NotifyCanExecuteChanged();
        GenerateSelectedDraftsCommand.NotifyCanExecuteChanged();
        LoadDraftDestinationsCommand.NotifyCanExecuteChanged();
        LoadDraftContainerCreationOptionsCommand.NotifyCanExecuteChanged();
        PreviewDraftContainerCreationCommand.NotifyCanExecuteChanged();
        ConfirmDraftContainerCreationCommand.NotifyCanExecuteChanged();
        PreviewDraftPublicationCommand.NotifyCanExecuteChanged();
        PublishDraftsCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanRunDraftWorkflow))]
    private async Task LoadDraftRequirementsAsync()
    {
        InvalidateDraftPreview();
        DraftRequirements.Clear();
        DraftRequirementTree.Clear();
        _draftSelectionIdentity = GetDraftWorkspaceIdentity(_workspaceContext.CurrentWorkspace);
        foreach (var requirement in _mediator.Requirements)
        {
            var row = new DraftRequirementSelection(requirement)
            {
                Result = $"Existing local cases: {requirement.GeneratedTestCases.Count}"
            };
            row.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(DraftRequirementSelection.IsSelected))
                {
                    InvalidateDraftPreview();
                    OnPropertyChanged(nameof(DraftSelectionSummary));
                }
            };
            DraftRequirements.Add(row);
        }
        OnPropertyChanged(nameof(DraftSelectionSummary));
        var workspace = _workspaceContext.CurrentWorkspace;
        var identity = _draftSelectionIdentity;
        IReadOnlyList<JamaRequirementTreeItem> items = [];
        string? hierarchyIssue = null;
        if (workspace != null && GetPublishProjectId(workspace) is { } projectId && _jamaConnectService.IsConfigured)
        {
            IsDraftWorkflowBusy = true;
            DraftWorkflowStatus = "Loading requirements and Jama project hierarchy...";
            try { items = await _jamaConnectService.GetRequirementTreeItemsAsync(projectId); }
            catch (Exception ex)
            {
                hierarchyIssue = $"Could not load Jama hierarchy: {ex.Message}";
                TestCaseEditorApp.Services.Logging.Log.Error(ex, "Failed to load Jama requirement hierarchy");
            }
            finally { IsDraftWorkflowBusy = false; }
        }
        else hierarchyIssue = "Jama hierarchy unavailable for this project.";

        if (identity != GetDraftWorkspaceIdentity(_workspaceContext.CurrentWorkspace))
        {
            DraftRequirements.Clear();
            OnPropertyChanged(nameof(DraftSelectionSummary));
            DraftWorkflowStatus = "Project changed while loading the hierarchy. Load requirements again.";
            return;
        }
        var unlocated = BuildDraftRequirementTree(items);
        DraftWorkflowStatus = $"Loaded {DraftRequirements.Count} requirements. Check folders or individual requirements. " +
            (hierarchyIssue != null ? $"{hierarchyIssue} Requirements are listed under Unlocated requirements." :
                unlocated > 0 ? $"{unlocated} requirement(s) could not be located in the Jama hierarchy." : "");
    }

    private int BuildDraftRequirementTree(IReadOnlyList<JamaRequirementTreeItem> items)
    {
        var byId = items.ToDictionary(item => item.Id);
        var containers = new Dictionary<int, DraftRequirementTreeNode>();
        DraftRequirementTreeNode? unlocated = null;
        var unlocatedCount = 0;
        foreach (var row in DraftRequirements)
        {
            var leaf = new DraftRequirementTreeNode($"{row.Requirement.Item} - {row.Requirement.Name}", row);
            var ancestors = new List<JamaRequirementTreeItem>();
            var seen = new HashSet<int>();
            var found = int.TryParse(row.Requirement.ApiId, out var id) && byId.ContainsKey(id);
            if (found)
            {
                var current = byId[id];
                seen.Add(id);
                while (current.ParentId is { } parentId)
                {
                    if (!seen.Add(parentId) || !byId.TryGetValue(parentId, out var parent))
                    {
                        found = false;
                        break;
                    }
                    ancestors.Add(parent);
                    current = parent;
                }
            }
            if (!found)
            {
                if (unlocated == null)
                {
                    unlocated = new DraftRequirementTreeNode("Unlocated requirements");
                    DraftRequirementTree.Add(unlocated);
                }
                unlocated.Add(leaf);
                unlocatedCount++;
                continue;
            }
            ancestors.Reverse();
            DraftRequirementTreeNode? parentNode = null;
            foreach (var ancestor in ancestors)
            {
                if (!containers.TryGetValue(ancestor.Id, out var node))
                {
                    node = new DraftRequirementTreeNode(ancestor.Name);
                    containers.Add(ancestor.Id, node);
                    if (parentNode == null) DraftRequirementTree.Add(node);
                    else parentNode.Add(node);
                }
                parentNode = node;
            }
            if (parentNode == null) DraftRequirementTree.Add(leaf);
            else parentNode.Add(leaf);
        }
        return unlocatedCount;
    }

    [RelayCommand(CanExecute = nameof(CanRunDraftWorkflow))]
    private void SelectAllDraftRequirements()
    {
        foreach (var row in DraftRequirements) row.IsSelected = true;
    }

    [RelayCommand(CanExecute = nameof(CanRunDraftWorkflow))]
    private void ClearDraftRequirementSelection()
    {
        foreach (var row in DraftRequirements) row.IsSelected = false;
    }

    [RelayCommand(IncludeCancelCommand = true, CanExecute = nameof(CanRunDraftWorkflow))]
    private async Task GenerateSelectedDraftsAsync(CancellationToken ct)
    {
        InvalidateDraftPreview();
        IsDraftWorkflowBusy = true;
        var currentProgress = "Preparing draft generation...";
        var started = DateTime.UtcNow;
        var heartbeat = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        heartbeat.Tick += (_, _) =>
            DraftWorkflowStatus = $"{currentProgress} Elapsed: {DateTime.UtcNow - started:hh\\:mm\\:ss}. Completed requirements are checkpointed.";
        try
        {
            var workspace = RequireDraftWorkspace();
            var selected = DraftRequirements.Where(row => row.IsSelected).ToList();
            if (selected.Count == 0) throw new InvalidOperationException("Check at least one requirement.");
            var workspaceName = workspace.AnythingLLMWorkspaceSlug ?? workspace.AnythingLLMWorkspaceName;
            if (string.IsNullOrWhiteSpace(workspaceName))
                throw new InvalidOperationException("This project has no AnythingLLM workspace association.");
            CheckpointDrafts(workspace);
            _testCaseGenerationService.SetWorkspaceContext(workspaceName);
            heartbeat.Start();
            var completed = 0;
            var skipped = 0;
            var failed = 0;
            foreach (var row in selected)
            {
                ct.ThrowIfCancellationRequested();
                EnsureDraftWorkspace(workspace);
                var requirement = row.Requirement;
                if (requirement.GeneratedTestCases.Count > 0)
                {
                    row.Result = "Skipped: already has local cases (resume does not regenerate).";
                    skipped++;
                    continue;
                }
                var ordinal = ++completed;
                var progress = new Progress<string>(message =>
                {
                    currentProgress = $"{ordinal}/{selected.Count}: {message}";
                });
                currentProgress = $"{ordinal}/{selected.Count}: generating {requirement.Item}. This may take several minutes.";
                DraftWorkflowStatus = currentProgress;
                List<TestCase> additions;
                try
                {
                    var input = (requirement.ApiId, Source: TestCaseGenerationService.CaptureGenerationSource(requirement));
                    var lastGenerationMessage = string.Empty;
                    var generated = await _testCaseGenerationService.GenerateTestCasesForSingleRequirementAsync(
                        requirement, (message, _, _) =>
                        {
                            lastGenerationMessage = message;
                            ((IProgress<string>)progress).Report(message);
                        }, ct);
                    ct.ThrowIfCancellationRequested();
                    EnsureDraftWorkspace(workspace);
                    if (input != (requirement.ApiId, TestCaseGenerationService.CaptureGenerationSource(requirement)))
                        throw new InvalidOperationException("The requirement changed during generation; results were not attached.");
                    if (generated.Count == 0)
                        throw new InvalidDataException(string.IsNullOrWhiteSpace(lastGenerationMessage)
                            ? "No valid cases returned. Check AnythingLLM and generation logs."
                            : $"No valid cases returned. {lastGenerationMessage}");
                    additions = AddGeneratedDrafts(requirement, generated);
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) when (IsCurrentDraftWorkspace(workspace))
                {
                    row.Result = $"Failed: {ex.Message}";
                    TestCaseEditorApp.Services.Logging.Log.Error(ex, "Selected draft generation failed");
                    failed++;
                    continue;
                }
                _mediator.UpdateRequirement(requirement, new[] { nameof(Requirement.GeneratedTestCases) });
                // A failed checkpoint stops the run, rather than losing a whole batch.
                CheckpointDrafts(workspace);
                row.Result = $"Saved {additions.Count} draft case(s).";
            }
            DraftWorkflowStatus = $"Generation finished: {completed - failed} processed successfully, {skipped} skipped, {failed} failed. " +
                "Successful cases were saved locally. Review each case and any generation review warnings in Requirement Record > Test Case before publication.";
        }
        catch (OperationCanceledException)
        {
            DraftWorkflowStatus = "Generation canceled. Previously completed requirements remain saved; resume skips requirements with local cases.";
        }
        catch (Exception ex)
        {
            DraftWorkflowStatus = $"Generation stopped: {ex.Message}";
            TestCaseEditorApp.Services.Logging.Log.Error(ex, "Draft generation stopped");
        }
        finally
        {
            heartbeat.Stop();
            IsDraftWorkflowBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanRunDraftWorkflow), IncludeCancelCommand = true)]
    private async Task ExportJamaSchemaIndexAsync(CancellationToken cancellationToken)
    {
        var workspace = _workspaceContext.CurrentWorkspace;
        var identity = GetDraftWorkspaceIdentity(workspace);
        var projectId = workspace == null ? null : GetPublishProjectId(workspace);
        if (identity == null || projectId == null)
        {
            DraftWorkflowStatus = "Open a saved Jama project before exporting its schema index.";
            return;
        }
        var path = _fileDialogService.ShowSaveFile("Export Jama project schema index",
            $"jama-project-{projectId}-schema.json", "JSON files (*.json)|*.json", ".json");
        if (string.IsNullOrWhiteSpace(path))
        {
            DraftWorkflowStatus = "Schema export canceled; no remote changes were made.";
            return;
        }
        if (string.Equals(Path.GetFullPath(path), identity.Path, StringComparison.OrdinalIgnoreCase))
        {
            DraftWorkflowStatus = "Schema export cannot overwrite the open project file. Choose a different path.";
            return;
        }
        IsDraftWorkflowBusy = true;
        DraftWorkflowStatus = "Reading Jama schema, plans, groups, cycles, and runs. Large histories can take time; export can be canceled. No Jama changes will be made.";
        try
        {
            var index = await _jamaConnectService.GetProjectSchemaIndexAsync(projectId.Value, cancellationToken);
            if (GetDraftWorkspaceIdentity(_workspaceContext.CurrentWorkspace) != identity)
                throw new InvalidOperationException("The project changed during schema discovery; no index was saved.");
            cancellationToken.ThrowIfCancellationRequested();
            await File.WriteAllTextAsync(path, JsonSerializer.Serialize(index, new JsonSerializerOptions { WriteIndented = true }));
            DraftWorkflowStatus = $"Schema index saved to {path}. {index.ItemTypes.Count} item types, {index.Structure.Count} items; " +
                $"{index.Testing?.Nodes.Count ?? 0} testing inventory entries; " +
                $"{index.Issues.Count} limitations or errors recorded. Review before sharing; no Jama changes were made.";
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            DraftWorkflowStatus = "Schema export canceled; no index was saved and no Jama changes were made.";
        }
        catch (Exception ex)
        {
            DraftWorkflowStatus = $"Schema export failed: {ex.Message}";
            TestCaseEditorApp.Services.Logging.Log.Error(ex, "Jama schema export failed");
        }
        finally { IsDraftWorkflowBusy = false; }
    }

    [RelayCommand(CanExecute = nameof(CanRunDraftWorkflow))]
    private async Task LoadDraftDestinationsAsync()
    {
        InvalidateDraftPreview();
        IsDraftWorkflowBusy = true;
        DraftItemTypes.Clear();
        DraftContainers.Clear();
        DraftRelationshipTypes.Clear();
        SelectedDraftItemType = SelectedDraftContainer = SelectedDraftRelationshipType = null;
        _draftOptionsIdentity = null;
        DraftWorkflowStatus = "Reading Jama Test Case types and destination paths...";
        try
        {
            var workspace = RequireDraftWorkspace();
            var projectId = GetPublishProjectId(workspace)
                ?? throw new InvalidOperationException("No unambiguous Jama project ID is saved.");
            var options = await _jamaConnectService.GetDraftPublicationOptionsAsync(projectId);
            EnsureDraftWorkspace(workspace);
            foreach (var type in options.ItemTypes) DraftItemTypes.Add(type);
            foreach (var container in options.Containers) DraftContainers.Add(container);
            foreach (var type in options.RelationshipTypes) DraftRelationshipTypes.Add(type);
            _draftOptionsIdentity = _draftSelectionIdentity;
            DraftWorkflowStatus = options.ItemTypes.Count == 0
                ? $"Jama project {projectId} returned no item types with category TEST_CASE. " +
                  "Verify that this is the intended Jama project and that a Test Case type is enabled and accessible. " +
                  "Verification Cases are not substituted. No remote changes were made."
                : options.Containers.Count == 0
                    ? $"Read Jama project {projectId}: {options.ItemTypes.Count} Test Case types, but no compatible existing destinations. " +
                      "Choose a Test Case type, then load folder/set creation options below. No remote changes were made."
                    : $"Read Jama project {projectId}: {options.ItemTypes.Count} Test Case types and {options.Containers.Count} existing compatible destinations. " +
                      "Choose the Test Case type, destination path, and relationship type. No remote changes were made.";
        }
        catch (Exception ex)
        {
            DraftWorkflowStatus = $"Could not load destinations: {ex.Message}";
            TestCaseEditorApp.Services.Logging.Log.Error(ex, "Draft destination discovery failed");
        }
        finally { IsDraftWorkflowBusy = false; }
    }

    [RelayCommand(CanExecute = nameof(CanRunDraftWorkflow))]
    private void PreviewDraftPublication()
    {
        InvalidateDraftPreview();
        try
        {
            var workspace = RequireDraftWorkspace();
            if (_draftOptionsIdentity == null || _draftOptionsIdentity != _draftSelectionIdentity)
                throw new InvalidOperationException("Load destinations from the current Jama project first.");
            var projectId = GetPublishProjectId(workspace)
                ?? throw new InvalidOperationException("No unambiguous Jama project ID is saved.");
            var container = SelectedDraftContainer ?? throw new InvalidOperationException("Choose an existing destination.");
            var itemType = SelectedDraftItemType ?? throw new InvalidOperationException("Choose the test-case item type.");
            var relationship = SelectedDraftRelationshipType ?? throw new InvalidOperationException("Choose the relationship type.");
            if (container.ChildItemType != itemType.Id)
                throw new InvalidOperationException("The selected destination does not accept the selected case item type.");
            var entries = DraftRequirements.Where(row => row.IsSelected).SelectMany(row =>
                row.Requirement.GeneratedTestCases.Where(test => test.Status.StartsWith("AI Draft", StringComparison.Ordinal) &&
                    test.Status != DraftPublished).Select(test => BuildDraftEntry(row.Requirement, test))).ToList();
            if (entries.Count == 0) throw new InvalidOperationException("No unpublished AI draft cases belong to the checked requirements.");
            if (entries.Any(entry => entry.TestCase.Status == DraftPending && string.IsNullOrWhiteSpace(entry.TestCase.ApiId)))
                throw new InvalidOperationException("A previous creation has an unknown outcome. Inspect Jama and reconcile that case before retrying; it will not be automatically recreated.");
            if (entries.Any(entry => !int.TryParse(entry.Requirement.ApiId, out var id) || id <= 0))
                throw new InvalidOperationException("Every selected requirement must have a numeric Jama item ID.");
            if (entries.Any(entry => !string.IsNullOrWhiteSpace(entry.TestCase.ApiId) &&
                (!int.TryParse(entry.TestCase.ApiId, out var id) || id <= 0)))
                throw new InvalidOperationException("A previously created draft has an invalid Jama item ID. Reconcile it before publication.");
            if (entries.Any(entry => entry.TestCase.Steps == null || entry.TestCase.Steps.Count == 0 ||
                entry.TestCase.Steps.Any(step => string.IsNullOrWhiteSpace(step.StepAction) || string.IsNullOrWhiteSpace(step.StepExpectedResult))))
                throw new InvalidOperationException("Every Test Case needs structured steps with an action and expected result.");
            if (entries.Select(entry => entry.TestCase).Distinct().Count() != entries.Count)
                throw new InvalidOperationException("The same case is attached more than once. Resolve duplicate requirement records before publishing.");
            CheckpointDrafts(workspace);
            _draftPublishPlan = new(workspace, projectId, container, itemType, relationship, entries);
            DraftPublicationPreview = $"Project: {workspace.JamaProjectName} (ID {projectId})\n" +
                $"Existing destination: {container}\nItem type: {itemType}\n" +
                $"Relationship: {relationship}; direction: requirement -> draft test case\n" +
                $"{entries.Count} case(s). Steps will be sent to Jama's structured Steps field. Jama workflow status is NOT automatically changed.\n" +
                "No folder creation, root fallback, or automatic creation retry. Inspect content before confirming.\n\n" +
                string.Join("\n\n", entries.Select(entry => $"{entry.Requirement.Item} -> {entry.Name}\n{entry.Description}"));
            DraftWorkflowStatus = "Preview ready. Review the project, set, relationship direction, and case contents. Publish is a separate action.";
        }
        catch (Exception ex)
        {
            DraftWorkflowStatus = $"Preview unavailable: {ex.Message}";
            TestCaseEditorApp.Services.Logging.Log.Error(ex, "Draft publication preview failed");
        }
    }

    [RelayCommand(CanExecute = nameof(CanRunDraftWorkflow))]
    private async Task PublishDraftsAsync()
    {
        var plan = _draftPublishPlan;
        if (plan == null)
        {
            DraftWorkflowStatus = "Create and review a fresh publication preview first.";
            return;
        }
        InvalidateDraftPreview();
        IsDraftWorkflowBusy = true;
        try
        {
            EnsureDraftWorkspace(plan.Workspace);
            if (GetPublishProjectId(plan.Workspace) != plan.ProjectId ||
                SelectedDraftContainer != plan.Container || SelectedDraftItemType != plan.ItemType ||
                SelectedDraftRelationshipType != plan.RelationshipType ||
                plan.Entries.Any(entry => !DraftRequirements.Any(row => row.IsSelected && row.Requirement == entry.Requirement) ||
                    !entry.Requirement.GeneratedTestCases.Contains(entry.TestCase) ||
                    BuildDraftEntry(entry.Requirement, entry.TestCase) != entry))
                throw new InvalidOperationException("The selection, case content, or destination changed. Review a new preview.");
            await _jamaConnectService.ValidateDraftDestinationAsync(plan.ProjectId, plan.Container.Id, plan.ItemType.Id,
                plan.Entries.Select(entry => int.Parse(entry.Requirement.ApiId)).ToList());
            await _jamaConnectService.ValidateStructuredTestCaseTypeAsync(plan.ProjectId, plan.ItemType.Id);
            foreach (var existing in plan.Entries.Where(entry => !string.IsNullOrWhiteSpace(entry.ExistingCaseApiId)))
                await _jamaConnectService.ValidateExistingDraftTestCaseAsync(plan.ProjectId, plan.Container.Id,
                    plan.ItemType.Id, int.Parse(existing.ExistingCaseApiId));
            var completed = 0;
            foreach (var entry in plan.Entries)
            {
                EnsureDraftWorkspace(plan.Workspace);
                if (GetPublishProjectId(plan.Workspace) != plan.ProjectId ||
                    BuildDraftEntry(entry.Requirement, entry.TestCase) != entry)
                    throw new InvalidOperationException("The case or requirement changed during publication. Review a new preview.");
                var test = entry.TestCase;
                if (test.Status == DraftPublished) continue;
                if (string.IsNullOrWhiteSpace(test.ApiId))
                {
                    if (test.Status == DraftPending)
                        throw new InvalidOperationException("Creation outcome is unknown. Inspect Jama before retrying.");
                    test.Status = DraftPending;
                    CheckpointDrafts(plan.Workspace);
                    DraftWorkflowStatus = $"Creating case {completed + 1}/{plan.Entries.Count}: {entry.Name}";
                    var steps = JsonSerializer.Deserialize<List<JamaDraftStep>>(entry.StepsJson)
                        ?? throw new InvalidDataException("The previewed structured steps are missing.");
                    var id = await _jamaConnectService.CreateStructuredDraftTestCaseAsync(
                        plan.ProjectId, plan.Container.Id, plan.ItemType.Id, entry.Name, entry.Description, steps);
                    test.ApiId = id.ToString();
                    test.Status = DraftCreated;
                    CheckpointDrafts(plan.Workspace);
                }
                await _jamaConnectService.LinkDraftTestCaseAsync(plan.ProjectId,
                    int.Parse(entry.RequirementApiId), int.Parse(test.ApiId), plan.RelationshipType.Id);
                test.Status = DraftPublished;
                CheckpointDrafts(plan.Workspace);
                completed++;
                _mediator.UpdateRequirement(entry.Requirement, new[] { nameof(Requirement.GeneratedTestCases) });
            }
            DraftWorkflowStatus = $"Published and linked {completed} AI draft case(s) to Jama project {plan.ProjectId}. Local item IDs were saved. Verify the first result in Jama.";
        }
        catch (Exception ex)
        {
            DraftWorkflowStatus = $"Publication stopped: {ex.Message} " +
                "Earlier results remain saved. Do not retry unknown creations; inspect Jama first. Known created cases can resume linking without recreation.";
            TestCaseEditorApp.Services.Logging.Log.Error(ex, "Draft publication stopped");
        }
        finally { IsDraftWorkflowBusy = false; }
    }

    private static DraftPublishEntry BuildDraftEntry(Requirement requirement, TestCase test) => new(
        requirement, test, requirement.ApiId, test.ApiId, test.Status, test.Name,
        $"Local case ID: {test.Id}\n" +
        $"Source requirement: {requirement.Item} (Jama item {requirement.ApiId})\n\n{test.TestCaseText}",
        JsonSerializer.Serialize(test.Steps.Select(step => new JamaDraftStep(step.StepAction, step.StepExpectedResult, step.StepNotes))));

    private Workspace RequireDraftWorkspace()
    {
        var workspace = _workspaceContext.CurrentWorkspace ?? throw new InvalidOperationException("Open a saved project first.");
        if (!IsCurrentDraftWorkspace(workspace))
            throw new InvalidOperationException("Load the requirement selection for this project first.");
        return workspace;
    }

    private void EnsureDraftWorkspace(Workspace workspace)
    {
        if (!IsCurrentDraftWorkspace(workspace) ||
            DraftRequirements.Any(row => row.IsSelected && !_mediator.Requirements.Contains(row.Requirement)))
            throw new InvalidOperationException("The project or selected requirements changed. Work stopped without sending further requests.");
    }

    private void CheckpointDrafts(Workspace workspace)
    {
        EnsureDraftWorkspace(workspace);
        var path = _workspaceContext.CurrentWorkspaceInfo?.Path;
        if (string.IsNullOrWhiteSpace(path)) throw new InvalidOperationException("No saved project path is available.");
        var saved = ProjectWorkspaceSave.Prepare(path, _mediator.Requirements);
        _draftPersistence.Save(path, saved);
    }

    private void InvalidateDraftPreview()
    {
        _draftPublishPlan = null;
        DraftPublicationPreview = string.Empty;
    }
}
