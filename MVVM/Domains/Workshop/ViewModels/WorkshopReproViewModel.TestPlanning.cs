using System.IO;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TestCaseEditorApp.MVVM.Models;
using TestCaseEditorApp.Services;

namespace TestCaseEditorApp.MVVM.Domains.Workshop.ViewModels;

public partial class WorkshopReproViewModel
{
    [ObservableProperty] private LocalTestPlanDraft? localPlanDraft;
    [ObservableProperty] private bool isPlanningScopeConfirmed;
    [ObservableProperty] private string testPlanningStatus = "Use the checked requirements from Draft Test Case Delivery after generating all cases for that scope.";
    [ObservableProperty] private LocalTestPlan? selectedLocalPlan;
    [ObservableProperty] private LocalTestGroup? selectedLocalGroup;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedPlanningCaseSummary))]
    private LocalTestPlanAssignment? selectedLocalAssignment;
    private DraftWorkspaceIdentity? _localPlanIdentity;
    private List<Requirement> _localPlanRequirements = [];
    private List<TestPlanSourceCase> _planningSources = [];
    public string PlanningScopeSummary => $"{_localPlanRequirements.Count} requirements, {_planningSources.Count} case snapshots.";
    public string SelectedPlanningCaseSummary
    {
        get
        {
            var source = LocalPlanDraft?.Sources.FirstOrDefault(source => source.Key == SelectedLocalAssignment?.CaseKey);
            return source == null ? "Select an assignment to see its source case." :
                $"{source.Key}: {source.Name} | Requirement: {source.RequirementName} | Local ID: {source.CaseId}";
        }
    }

    partial void OnLocalPlanDraftChanged(LocalTestPlanDraft? value)
    {
        SelectedLocalPlan = null;
        SelectedLocalGroup = null;
        SelectedLocalAssignment = null;
    }

    private void NotifyPlanningCommands()
    {
        LoadPlanningScopeCommand.NotifyCanExecuteChanged();
        LoadSavedTestPlanDraftCommand.NotifyCanExecuteChanged();
        GenerateLocalTestPlanDraftCommand.NotifyCanExecuteChanged();
        SaveReviewedTestPlanDraftCommand.NotifyCanExecuteChanged();
        ValidateLocalTestPlanDraftCommand.NotifyCanExecuteChanged();
        AddLocalPlanCommand.NotifyCanExecuteChanged();
        AddLocalGroupCommand.NotifyCanExecuteChanged();
        DuplicateLocalAssignmentCommand.NotifyCanExecuteChanged();
        MoveLocalAssignmentUpCommand.NotifyCanExecuteChanged();
        MoveLocalAssignmentDownCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanRunDraftWorkflow))]
    private void LoadPlanningScope()
    {
        IsPlanningScopeConfirmed = false;
        try
        {
            var workspace = RequireDraftWorkspace();
            var selected = DraftRequirements.Where(row => row.IsSelected).Select(row => row.Requirement).ToList();
            if (selected.Count == 0) throw new InvalidOperationException("Check the requirements to plan in Draft Test Case Delivery first.");
            EnsureDraftWorkspace(workspace);
            var sources = SnapshotPlanningCases(selected);
            _localPlanIdentity = GetDraftWorkspaceIdentity(workspace);
            _localPlanRequirements = selected;
            _planningSources = sources;
            LocalPlanDraft = null;
            OnPropertyChanged(nameof(PlanningScopeSummary));
            TestPlanningStatus = "Scope loaded. Confirm generation is complete and the project's model/provider is approved, then generate a local proposal. Existing saved draft is unchanged until a valid new proposal is saved.";
        }
        catch (Exception ex) { ReportPlanningError(ex); }
    }

    [RelayCommand(CanExecute = nameof(CanRunDraftWorkflow), IncludeCancelCommand = true)]
    private async Task GenerateLocalTestPlanDraftAsync(CancellationToken ct)
    {
        IsDraftWorkflowBusy = true;
        try
        {
            if (!IsPlanningScopeConfirmed)
                throw new InvalidOperationException("Confirm that all cases for the loaded scope have been generated and the project's provider is approved.");
            EnsurePlanningSourcesCurrent();
            var workspace = _workspaceContext.CurrentWorkspace!;
            var slug = workspace.AnythingLLMWorkspaceSlug ?? workspace.AnythingLLMWorkspaceName;
            if (string.IsNullOrWhiteSpace(slug)) throw new InvalidOperationException("This project has no AnythingLLM workspace association.");
            var proposal = await _testPlanDraftService.GenerateAsync(slug, _planningSources,
                message =>
                {
                    EnsurePlanningSourcesCurrent();
                    TestPlanningStatus = message;
                }, ct);
            ct.ThrowIfCancellationRequested();
            EnsurePlanningSourcesCurrent();
            if (JsonSerializer.Serialize(proposal.Sources) != JsonSerializer.Serialize(_planningSources))
                throw new InvalidDataException("The planning proposal changed its source snapshot.");
            TestPlanDraftService.Validate(proposal);
            proposal.ReviewedUtc = null;
            SavePlanningDraft(proposal);
            LocalPlanDraft = proposal;
            TestPlanningStatus = "Unreviewed proposal saved locally. Edit plans, groups and case assignments below; validate, then Save Reviewed Draft. No Jama changes were made.";
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            TestPlanningStatus = "Planning canceled. The previous saved draft is unchanged.";
        }
        catch (Exception ex) { ReportPlanningError(ex); }
        finally { IsDraftWorkflowBusy = false; }
    }

    [RelayCommand(CanExecute = nameof(CanRunDraftWorkflow))]
    private void LoadSavedTestPlanDraft()
    {
        try
        {
            var identity = GetDraftWorkspaceIdentity(_workspaceContext.CurrentWorkspace)
                ?? throw new InvalidOperationException("Open a saved project first.");
            var saved = JsonSerializer.Deserialize<Workspace>(File.ReadAllText(identity.Path))
                ?? throw new InvalidDataException("The saved project is invalid.");
            var draft = saved.LocalTestPlanDraft ?? throw new InvalidOperationException("This project has no saved local planning draft.");
            TestPlanDraftService.Validate(draft);
            var requirements = draft.Sources.Select(source => source.RequirementKey).Distinct().Select(key =>
                _mediator.Requirements.SingleOrDefault(requirement => PlanningRequirementKey(requirement) == key)
                ?? throw new InvalidOperationException("A source requirement is missing or changed; load a new planning scope.")).ToList();
            _localPlanIdentity = identity;
            _localPlanRequirements = requirements;
            _planningSources = draft.Sources;
            LocalPlanDraft = draft;
            IsPlanningScopeConfirmed = false;
            OnPropertyChanged(nameof(PlanningScopeSummary));
            EnsurePlanningSourcesCurrent();
            TestPlanningStatus = "Saved local draft loaded. Edit and validate before Save Reviewed Draft. Publication and cycle/run creation are not enabled.";
        }
        catch (Exception ex) { ReportPlanningError(ex); }
    }

    [RelayCommand(CanExecute = nameof(CanRunDraftWorkflow))]
    private void ValidateLocalTestPlanDraft()
    {
        try
        {
            EnsurePlanningSourcesCurrent();
            TestPlanDraftService.Validate(LocalPlanDraft ?? throw new InvalidOperationException("Load or generate a planning draft."));
            TestPlanningStatus = "Validation passed: every source case is assigned or explicitly excluded; each case appears at most once per plan. Edits are not saved until Save Reviewed Draft.";
        }
        catch (Exception ex) { ReportPlanningError(ex); }
    }

    [RelayCommand(CanExecute = nameof(CanRunDraftWorkflow))]
    private void SaveReviewedTestPlanDraft()
    {
        try
        {
            EnsurePlanningSourcesCurrent();
            var draft = LocalPlanDraft ?? throw new InvalidOperationException("Load or generate a planning draft.");
            TestPlanDraftService.Validate(draft);
            var copy = JsonSerializer.Deserialize<LocalTestPlanDraft>(JsonSerializer.Serialize(draft))!;
            copy.ReviewedUtc = DateTime.UtcNow;
            SavePlanningDraft(copy);
            draft.ReviewedUtc = copy.ReviewedUtc;
            TestPlanningStatus = "Reviewed draft saved with the project. This records your review, not Jama approval. No Jama changes were made.";
        }
        catch (Exception ex) { ReportPlanningError(ex); }
    }

    [RelayCommand(CanExecute = nameof(CanRunDraftWorkflow))]
    private void AddLocalPlan()
    {
        if (LocalPlanDraft == null) { TestPlanningStatus = "Load or generate a draft first."; return; }
        var key = NextPlanningKey("P", LocalPlanDraft.Plans.Select(plan => plan.Key));
        var plan = new LocalTestPlan { Key = key, Name = "New plan" };
        LocalPlanDraft.Plans.Add(plan);
        SelectedLocalPlan = plan;
    }

    [RelayCommand(CanExecute = nameof(CanRunDraftWorkflow))]
    private void AddLocalGroup()
    {
        if (LocalPlanDraft == null || SelectedLocalPlan == null || !LocalPlanDraft.Plans.Contains(SelectedLocalPlan))
        { TestPlanningStatus = "Select the plan that should contain the new group."; return; }
        var key = NextPlanningKey("G", LocalPlanDraft.Groups.Select(group => group.Key));
        var group = new LocalTestGroup { Key = key, PlanKey = SelectedLocalPlan.Key, Name = "New group" };
        LocalPlanDraft.Groups.Add(group);
        SelectedLocalGroup = group;
    }

    [RelayCommand(CanExecute = nameof(CanRunDraftWorkflow))]
    private void DuplicateLocalAssignment()
    {
        if (LocalPlanDraft == null || SelectedLocalAssignment == null || !LocalPlanDraft.Assignments.Contains(SelectedLocalAssignment))
        { TestPlanningStatus = "Select a case assignment to reuse in another plan."; return; }
        LocalPlanDraft.Assignments.Add(new LocalTestPlanAssignment { CaseKey = SelectedLocalAssignment.CaseKey });
        TestPlanningStatus = "Assignment row added. Choose a group in a different plan; a case can appear only once per plan.";
    }

    [RelayCommand(CanExecute = nameof(CanRunDraftWorkflow))]
    private void MoveLocalAssignmentUp() => MoveLocalAssignment(-1);

    [RelayCommand(CanExecute = nameof(CanRunDraftWorkflow))]
    private void MoveLocalAssignmentDown() => MoveLocalAssignment(1);

    private void MoveLocalAssignment(int direction)
    {
        if (LocalPlanDraft == null || SelectedLocalAssignment == null)
        { TestPlanningStatus = "Select a case assignment to reorder."; return; }
        var index = LocalPlanDraft.Assignments.IndexOf(SelectedLocalAssignment);
        var destination = index + direction;
        if (index >= 0 && destination >= 0 && destination < LocalPlanDraft.Assignments.Count)
            LocalPlanDraft.Assignments.Move(index, destination);
    }

    private static string NextPlanningKey(string prefix, IEnumerable<string> existing)
    {
        var keys = existing.ToHashSet();
        var number = 1;
        while (keys.Contains($"{prefix}{number}")) number++;
        return $"{prefix}{number}";
    }

    private void EnsurePlanningSourcesCurrent()
    {
        if (_localPlanIdentity == null || GetDraftWorkspaceIdentity(_workspaceContext.CurrentWorkspace) != _localPlanIdentity ||
            _localPlanRequirements.Any(requirement => !_mediator.Requirements.Contains(requirement)))
            throw new InvalidOperationException("The project or planning scope changed. Reload the scope or its saved draft.");
        if (JsonSerializer.Serialize(SnapshotPlanningCases(_localPlanRequirements)) != JsonSerializer.Serialize(_planningSources))
            throw new InvalidOperationException("Source requirements or cases changed since this snapshot. Reload the scope and generate a new proposal; the saved draft was not replaced.");
        if (LocalPlanDraft != null && JsonSerializer.Serialize(LocalPlanDraft.Sources) != JsonSerializer.Serialize(_planningSources))
            throw new InvalidOperationException("The planning draft's source snapshot changed.");
    }

    private void SavePlanningDraft(LocalTestPlanDraft draft)
    {
        EnsurePlanningSourcesCurrent();
        var path = _workspaceContext.CurrentWorkspaceInfo?.Path
            ?? throw new InvalidOperationException("No saved project path is available.");
        var saved = ProjectWorkspaceSave.Prepare(path, _mediator.Requirements);
        saved.LocalTestPlanDraft = draft;
        _draftPersistence.Save(path, saved);
    }

    private static string PlanningRequirementKey(Requirement requirement) =>
        JsonSerializer.Serialize(new[] { requirement.Item, requirement.ApiId });

    private static List<TestPlanSourceCase> SnapshotPlanningCases(IReadOnlyList<Requirement> requirements)
    {
        if (requirements.Count == 0 || requirements.Any(requirement => string.IsNullOrWhiteSpace(requirement.Item) ||
            requirement.GeneratedTestCases.Count == 0) ||
            requirements.Select(PlanningRequirementKey).Distinct().Count() != requirements.Count)
            throw new InvalidOperationException("Each scoped requirement needs a unique identifier and at least one generated case. Finish generation or adjust the scope.");
        var sources = new List<TestPlanSourceCase>();
        foreach (var requirement in requirements)
        {
            if (requirement.GeneratedTestCases.Any(test => string.IsNullOrWhiteSpace(test.Id) || string.IsNullOrWhiteSpace(test.Name)) ||
                requirement.GeneratedTestCases.Select(test => test.Id).Distinct().Count() != requirement.GeneratedTestCases.Count)
                throw new InvalidDataException($"Requirement {requirement.Item} has missing or duplicate local case IDs, or a case without a title.");
            foreach (var test in requirement.GeneratedTestCases)
                sources.Add(new TestPlanSourceCase($"C{sources.Count + 1}", PlanningRequirementKey(requirement), requirement.Name,
                    requirement.Description, test.Id, test.ApiId, test.Name, test.TestCaseText,
                    test.Steps.Select(step => new TestPlanSourceStep(step.StepNumber, step.StepAction, step.StepExpectedResult, step.StepNotes)).ToList()));
        }
        return sources;
    }

    private void ReportPlanningError(Exception ex)
    {
        TestPlanningStatus = $"Planning stopped: {ex.Message}";
        TestCaseEditorApp.Services.Logging.Log.Error(ex, "Local test planning failed");
    }
}
