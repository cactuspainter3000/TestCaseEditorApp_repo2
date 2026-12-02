using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.IO;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TestCaseEditorApp.MVVM.Models;
using TestCaseEditorApp.Services;

namespace TestCaseEditorApp.MVVM.Domains.Workshop.ViewModels;

public partial class EngineeringReviewAreaSelection(RequirementReviewArea area) : ObservableObject
{
    public RequirementReviewArea Area { get; } = area;
    public string Prompt => Area switch
    {
        RequirementReviewArea.Scope => "Scope - Are the system boundary and responsibilities clear?",
        RequirementReviewArea.Clarity => "Clarity - Does the wording have one clear meaning?",
        RequirementReviewArea.SourceSupport => "Source support - Are the stated obligations supported by an identifiable source?",
        RequirementReviewArea.Completeness => "Completeness - Are necessary conditions, limits and exceptions defined?",
        RequirementReviewArea.MeasurementPerformance => "Measurement performance - Are ranges, accuracy and uncertainty defined where needed?",
        RequirementReviewArea.Interfaces => "Interfaces - Are connections, signals and data exchanges defined?",
        RequirementReviewArea.Operations => "Operations - Are operating conditions, modes and constraints defined?",
        RequirementReviewArea.Evidence => "Evidence - Is the supporting material identifiable and adequate for this assessment?",
        RequirementReviewArea.Lifecycle => "Lifecycle - Are applicable maintenance, calibration and support obligations addressed?",
        RequirementReviewArea.Verifiability => "Verifiability - Could objective evidence establish whether the requirement is met?",
        _ => throw new ArgumentOutOfRangeException(nameof(Area), Area, "Unsupported review area.")
    };
    [ObservableProperty] private bool isSelected;
}

public partial class EngineeringReviewLinkSelection(Guid id, string label) : ObservableObject
{
    public Guid Id { get; } = id;
    public string Label { get; } = label;
    [ObservableProperty] private bool isSelected;
}

public partial class WorkshopReproViewModel
{
    private enum EngineeringReviewSaveAction { Draft, Evaluation, Engineer }
    private Requirement? _reviewEditorSource;
    private Requirement? _reviewEditorTarget;
    private DraftWorkspaceIdentity? _reviewEditorIdentity;
    private JsonElement _reviewEditorLoadedSource;
    private string _reviewEditorBaseline = "null";
    [ObservableProperty] private string engineeringReviewStatus = "Select a requirement, then Load / Start Review. Editor changes remain separate until explicitly saved.";
    [ObservableProperty] private RequirementReviewFinding? selectedEngineeringFinding;
    [ObservableProperty] private RequirementReviewEvidence? selectedEngineeringEvidence;
    [ObservableProperty] private RequirementReviewDecision? selectedEngineeringDecision;
    [ObservableProperty] private bool isEngineeringReviewConfirmed;

    public RequirementEngineeringReview? EngineeringReviewDraft => _reviewEditorSource?.EngineeringReview;
    public bool CanEditEngineeringReview => _reviewEditorSource != null && CanRunDraftWorkflow();
    public bool HasUnsavedEngineeringReview => EngineeringReviewDraft != null &&
        JsonSerializer.Serialize(EngineeringReviewDraft) != _reviewEditorBaseline;
    public string EngineeringReviewSourceText => _reviewEditorSource == null ? "No source loaded." :
        JsonSerializer.Serialize(_reviewEditorLoadedSource, new JsonSerializerOptions { WriteIndented = true });
    public string EngineeringReviewTargetLabel => _reviewEditorTarget == null ? "No review loaded." :
        $"Loaded review: {_reviewEditorTarget.Item} - {_reviewEditorSource!.Name}";
    public string EngineeringReviewRequirementText => _reviewEditorSource?.Description ?? "Load a requirement to see its text here.";
    public string EngineeringReviewStateText
    {
        get
        {
            if (_reviewEditorSource == null) return "NotEvaluated";
            if (!IsReviewEditorContextCurrent()) return "Selection/project changed. Loaded edits are retained; return to that requirement or discard before loading another.";
            var state = ReviewEditorSourceChanged() ? RequirementEngineeringReviewState.Stale :
                RequirementEngineeringReviewService.GetState(_reviewEditorSource);
            return $"{state} | {(HasUnsavedEngineeringReview ? "Unsaved editor changes" : "Matches loaded requirement review")}";
        }
    }

    public IReadOnlyList<RequirementReviewCategory> EngineeringReviewCategories { get; } = Enum.GetValues<RequirementReviewCategory>();
    public IReadOnlyList<RequirementReviewDisposition> EngineeringReviewDispositions { get; } = Enum.GetValues<RequirementReviewDisposition>();
    public IReadOnlyList<RequirementReviewArea> EngineeringReviewAreas { get; } =
        Enum.GetValues<RequirementReviewArea>().Where(area => area != RequirementReviewArea.Unspecified).ToArray();
    public IReadOnlyList<RequirementReviewSeverity> EngineeringReviewSeverities { get; } = Enum.GetValues<RequirementReviewSeverity>();
    public IReadOnlyList<RequirementReviewFindingStatus> EngineeringFindingStatuses { get; } = Enum.GetValues<RequirementReviewFindingStatus>();
    public IReadOnlyList<RequirementReviewDecisionStatus> EngineeringDecisionStatuses { get; } = Enum.GetValues<RequirementReviewDecisionStatus>();
    public ObservableCollection<EngineeringReviewAreaSelection> EngineeringReviewAreaSelections { get; } = [];
    public ObservableCollection<EngineeringReviewLinkSelection> FindingEvidenceLinks { get; } = [];
    public ObservableCollection<EngineeringReviewLinkSelection> FindingDecisionLinks { get; } = [];
    public ObservableCollection<EngineeringReviewLinkSelection> FindingQuestionLinks { get; } = [];
    public ObservableCollection<EngineeringReviewLinkSelection> DecisionEvidenceLinks { get; } = [];
    public IReadOnlyList<ClarifyingQuestionData> EngineeringReviewQuestions => _reviewEditorSource?.ClarifyingQuestions ?? [];

    partial void OnCurrentRequirementChanged(Requirement? value) => RefreshEngineeringReviewEditor();
    partial void OnSelectedEngineeringFindingChanged(RequirementReviewFinding? value) => RebuildEngineeringReviewLinks();
    partial void OnSelectedEngineeringDecisionChanged(RequirementReviewDecision? value) => RebuildEngineeringReviewLinks();

    private void NotifyEngineeringReviewCommands()
    {
        OnPropertyChanged(nameof(CanEditEngineeringReview));
        LoadEngineeringReviewCommand.NotifyCanExecuteChanged();
        DiscardEngineeringReviewEditsCommand.NotifyCanExecuteChanged();
        ReopenEngineeringReviewCommand.NotifyCanExecuteChanged();
        ValidateEngineeringReviewCommand.NotifyCanExecuteChanged();
        SaveEngineeringReviewDraftCommand.NotifyCanExecuteChanged();
        CompleteEngineeringEvaluationCommand.NotifyCanExecuteChanged();
        SaveEngineerReviewedRequirementCommand.NotifyCanExecuteChanged();
        AddEngineeringFindingCommand.NotifyCanExecuteChanged();
        RemoveEngineeringFindingCommand.NotifyCanExecuteChanged();
        AddEngineeringEvidenceCommand.NotifyCanExecuteChanged();
        RemoveEngineeringEvidenceCommand.NotifyCanExecuteChanged();
        AddEngineeringDecisionCommand.NotifyCanExecuteChanged();
        RemoveEngineeringDecisionCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanRunDraftWorkflow))]
    private void LoadEngineeringReview()
    {
        try
        {
            if (HasUnsavedEngineeringReview)
                throw new InvalidOperationException("Save or explicitly discard the loaded editor changes before loading another review.");
            var identity = GetDraftWorkspaceIdentity(_workspaceContext.CurrentWorkspace)
                ?? throw new InvalidOperationException("Open and save a project before reviewing requirements.");
            var target = CurrentRequirement;
            if (target == null || !_mediator.Requirements.Contains(target))
                throw new InvalidOperationException("Select a requirement in the current project.");
            if (!File.Exists(_workspaceContext.CurrentWorkspaceInfo!.Path))
                throw new InvalidOperationException("Save Project first so review changes have a project file.");
            ClearEngineeringReviewEditor();
            _reviewEditorTarget = target;
            _reviewEditorTarget.PropertyChanged += EngineeringReviewTargetChanged;
            _reviewEditorIdentity = identity;
            AttachEngineeringReviewEditor();
            EngineeringReviewStatus = "Local editor loaded. Record evidence, findings, decisions and evaluated areas. No AI or Jama request was made.";
        }
        catch (Exception ex) { ReportEngineeringReviewError(ex); }
    }

    [RelayCommand(CanExecute = nameof(CanRunDraftWorkflow))]
    private void DiscardEngineeringReviewEdits()
    {
        ClearEngineeringReviewEditor();
        EngineeringReviewStatus = "Editor changes discarded. Saved project and requirements are unchanged; load the selected requirement to continue.";
    }

    [RelayCommand(CanExecute = nameof(CanEditEngineeringReview))]
    private void ReopenEngineeringReview()
    {
        try
        {
            EnsureEngineeringReviewContext(requireUnchangedSource: false);
            var review = CloneReviewValue(EngineeringReviewDraft!);
            DetachEngineeringReviewEvents();
            _reviewEditorSource = CloneReviewValue(_reviewEditorTarget!);
            _reviewEditorSource.EngineeringReview = review;
            RequirementEngineeringReviewService.ReopenForCurrentSource(_reviewEditorSource);
            _reviewEditorLoadedSource = RequirementEngineeringReviewService.CaptureSourceSnapshot(_reviewEditorTarget!);
            BindEngineeringReviewEditor();
            EngineeringReviewStatus = "Reopened against current requirement content. Findings and decisions retained for reassessment; evaluation/review stamps cleared in the editor. Save Draft to persist.";
        }
        catch (Exception ex) { ReportEngineeringReviewError(ex); }
    }

    [RelayCommand(CanExecute = nameof(CanEditEngineeringReview))]
    private void ValidateEngineeringReview()
    {
        try
        {
            EnsureEngineeringReviewContext();
            RequirementEngineeringReviewService.Validate(_reviewEditorSource!);
            RefreshEngineeringReviewEditor();
            EngineeringReviewStatus = "Structure and references are valid. This is not an engineering adequacy or execution-readiness approval. Nothing was saved.";
        }
        catch (Exception ex) { ReportEngineeringReviewError(ex); }
    }

    [RelayCommand(CanExecute = nameof(CanEditEngineeringReview))]
    private void SaveEngineeringReviewDraft() => PersistEngineeringReview(EngineeringReviewSaveAction.Draft);

    [RelayCommand(CanExecute = nameof(CanEditEngineeringReview))]
    private void CompleteEngineeringEvaluation() => PersistEngineeringReview(EngineeringReviewSaveAction.Evaluation);

    [RelayCommand(CanExecute = nameof(CanEditEngineeringReview))]
    private void SaveEngineerReviewedRequirement() => PersistEngineeringReview(EngineeringReviewSaveAction.Engineer);

    private void PersistEngineeringReview(EngineeringReviewSaveAction action)
    {
        try
        {
            EnsureEngineeringReviewContext();
            var candidate = CloneReviewValue(_reviewEditorTarget!);
            candidate.EngineeringReview = CloneReviewValue(EngineeringReviewDraft!);
            RequirementEngineeringReviewService.Validate(candidate);
            if (action == EngineeringReviewSaveAction.Evaluation) RequirementEngineeringReviewService.CompleteEvaluation(candidate);
            if (action == EngineeringReviewSaveAction.Engineer)
            {
                if (!IsEngineeringReviewConfirmed)
                    throw new InvalidOperationException("Explicitly confirm your engineering review of the evaluated scope first.");
                RequirementEngineeringReviewService.RecordEngineerReview(candidate);
            }
            var path = _workspaceContext.CurrentWorkspaceInfo!.Path;
            var saved = ProjectWorkspaceSave.Prepare(path, _mediator.Requirements);
            var index = saved.Requirements.IndexOf(_reviewEditorTarget!);
            saved.Requirements[index] = candidate;
            _draftPersistence.Save(path, saved);

            _reviewEditorTarget!.EngineeringReview = CloneReviewValue(candidate.EngineeringReview);
            AttachEngineeringReviewEditor();
            _mediator.UpdateRequirement(_reviewEditorTarget, [nameof(Requirement.EngineeringReview)]);
            EngineeringReviewStatus = action switch
            {
                EngineeringReviewSaveAction.Evaluation => "Evaluation saved for the selected areas. Open gaps remain visible; this does not record engineer review.",
                EngineeringReviewSaveAction.Engineer => "Engineer review saved locally for the evaluated scope. This is not Jama approval, test-case approval, or execution readiness.",
                _ => "Review draft saved locally. No new evaluation or engineer approval was recorded."
            };
        }
        catch (Exception ex) { ReportEngineeringReviewError(ex); }
    }

    private bool IsReviewEditorContextCurrent() =>
        _reviewEditorTarget != null && ReferenceEquals(CurrentRequirement, _reviewEditorTarget) &&
        _mediator.Requirements.Contains(_reviewEditorTarget) &&
        GetDraftWorkspaceIdentity(_workspaceContext.CurrentWorkspace) == _reviewEditorIdentity;

    private bool ReviewEditorSourceChanged() => _reviewEditorTarget != null &&
        JsonSerializer.Serialize(RequirementEngineeringReviewService.CaptureSourceSnapshot(_reviewEditorTarget)) !=
        JsonSerializer.Serialize(_reviewEditorLoadedSource);

    private void EnsureEngineeringReviewContext(bool requireUnchangedSource = true)
    {
        if (_reviewEditorSource == null || !IsReviewEditorContextCurrent())
            throw new InvalidOperationException("The selected requirement or project changed. Return to the loaded requirement, or discard and load the intended review.");
        if (JsonSerializer.Serialize(_reviewEditorTarget!.EngineeringReview) != _reviewEditorBaseline)
            throw new InvalidOperationException("The requirement's review changed outside this editor. Discard and reload before saving.");
        if (requireUnchangedSource && ReviewEditorSourceChanged())
            throw new InvalidOperationException("Source requirement content changed. Reopen Against Current Source, reassess, and save again.");
    }

    private void AttachEngineeringReviewEditor()
    {
        DetachEngineeringReviewEvents();
        _reviewEditorBaseline = JsonSerializer.Serialize(_reviewEditorTarget!.EngineeringReview);
        _reviewEditorSource = CloneReviewValue(_reviewEditorTarget);
        _reviewEditorLoadedSource = RequirementEngineeringReviewService.CaptureSourceSnapshot(_reviewEditorTarget);
        if (_reviewEditorSource.EngineeringReview == null) RequirementEngineeringReviewService.Start(_reviewEditorSource);
        BindEngineeringReviewEditor();
    }

    private void BindEngineeringReviewEditor()
    {
        var review = EngineeringReviewDraft!;
        review.PropertyChanged += EngineeringReviewItemChanged;
        review.Findings.CollectionChanged += EngineeringReviewCollectionChanged;
        review.Evidence.CollectionChanged += EngineeringReviewCollectionChanged;
        review.Decisions.CollectionChanged += EngineeringReviewCollectionChanged;
        foreach (var item in review.Findings.Cast<INotifyPropertyChanged>().Concat(review.Evidence).Concat(review.Decisions))
            item.PropertyChanged += EngineeringReviewItemChanged;
        SelectedEngineeringFinding = null;
        SelectedEngineeringEvidence = null;
        SelectedEngineeringDecision = null;
        EngineeringReviewAreaSelections.Clear();
        foreach (var area in EngineeringReviewAreas)
        {
            var selection = new EngineeringReviewAreaSelection(area) { IsSelected = review.EvaluatedAreas.Contains(area) };
            selection.PropertyChanged += (_, _) =>
            {
                if (selection.IsSelected) review.EvaluatedAreas.Add(area);
                else review.EvaluatedAreas.Remove(area);
                RefreshEngineeringReviewEditor();
            };
            EngineeringReviewAreaSelections.Add(selection);
        }
        RebuildEngineeringReviewLinks();
        OnPropertyChanged(nameof(EngineeringReviewDraft));
        OnPropertyChanged(nameof(EngineeringReviewSourceText));
        OnPropertyChanged(nameof(EngineeringReviewTargetLabel));
        OnPropertyChanged(nameof(EngineeringReviewRequirementText));
        OnPropertyChanged(nameof(EngineeringReviewQuestions));
        RefreshEngineeringReviewEditor();
    }

    private void DetachEngineeringReviewEvents()
    {
        if (EngineeringReviewDraft is not { } review) return;
        review.PropertyChanged -= EngineeringReviewItemChanged;
        review.Findings.CollectionChanged -= EngineeringReviewCollectionChanged;
        review.Evidence.CollectionChanged -= EngineeringReviewCollectionChanged;
        review.Decisions.CollectionChanged -= EngineeringReviewCollectionChanged;
        foreach (var item in review.Findings.Cast<INotifyPropertyChanged>().Concat(review.Evidence).Concat(review.Decisions))
            item.PropertyChanged -= EngineeringReviewItemChanged;
    }

    private void ClearEngineeringReviewEditor()
    {
        DetachEngineeringReviewEvents();
        if (_reviewEditorTarget != null) _reviewEditorTarget.PropertyChanged -= EngineeringReviewTargetChanged;
        _reviewEditorSource = null;
        _reviewEditorTarget = null;
        _reviewEditorIdentity = null;
        SelectedEngineeringFinding = null;
        SelectedEngineeringEvidence = null;
        SelectedEngineeringDecision = null;
        EngineeringReviewAreaSelections.Clear();
        RebuildEngineeringReviewLinks();
        OnPropertyChanged(nameof(EngineeringReviewDraft));
        OnPropertyChanged(nameof(EngineeringReviewSourceText));
        OnPropertyChanged(nameof(EngineeringReviewTargetLabel));
        OnPropertyChanged(nameof(EngineeringReviewRequirementText));
        OnPropertyChanged(nameof(EngineeringReviewQuestions));
        RefreshEngineeringReviewEditor();
    }

    private void EngineeringReviewCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems != null)
            foreach (INotifyPropertyChanged item in e.OldItems) item.PropertyChanged -= EngineeringReviewItemChanged;
        if (e.NewItems != null)
            foreach (INotifyPropertyChanged item in e.NewItems) item.PropertyChanged += EngineeringReviewItemChanged;
        RebuildEngineeringReviewLinks();
        RefreshEngineeringReviewEditor();
    }

    private void EngineeringReviewItemChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is RequirementReviewEvidence or RequirementReviewDecision) RebuildEngineeringReviewLinks();
        RefreshEngineeringReviewEditor();
    }

    private void EngineeringReviewTargetChanged(object? sender, PropertyChangedEventArgs e) => RefreshEngineeringReviewEditor();

    private void RefreshEngineeringReviewEditor()
    {
        IsEngineeringReviewConfirmed = false;
        OnPropertyChanged(nameof(HasUnsavedEngineeringReview));
        OnPropertyChanged(nameof(EngineeringReviewStateText));
        NotifyEngineeringReviewCommands();
    }

    private void RebuildEngineeringReviewLinks()
    {
        var evidence = EngineeringReviewDraft?.Evidence.Select(item => (item.Id, $"{item.Reference} | Rev {item.Revision} | {item.Section}")).ToArray() ?? [];
        ReplaceEngineeringReviewLinks(FindingEvidenceLinks, evidence, SelectedEngineeringFinding?.EvidenceIds);
        ReplaceEngineeringReviewLinks(DecisionEvidenceLinks, evidence, SelectedEngineeringDecision?.EvidenceIds);
        ReplaceEngineeringReviewLinks(FindingDecisionLinks,
            EngineeringReviewDraft?.Decisions.Select(item => (item.Id, item.Description)) ?? [], SelectedEngineeringFinding?.DecisionIds);
        ReplaceEngineeringReviewLinks(FindingQuestionLinks,
            EngineeringReviewQuestions.Select(item => (item.Id, item.Text)), SelectedEngineeringFinding?.QuestionIds);
    }

    private void ReplaceEngineeringReviewLinks(ObservableCollection<EngineeringReviewLinkSelection> options,
        IEnumerable<(Guid Id, string Label)> candidates, List<Guid>? linkedIds)
    {
        options.Clear();
        if (linkedIds == null) return;
        foreach (var (id, label) in candidates)
        {
            var option = new EngineeringReviewLinkSelection(id, label) { IsSelected = linkedIds.Contains(id) };
            option.PropertyChanged += (_, _) =>
            {
                if (option.IsSelected) linkedIds.Add(id);
                else linkedIds.Remove(id);
                RefreshEngineeringReviewEditor();
            };
            options.Add(option);
        }
    }

    [RelayCommand(CanExecute = nameof(CanEditEngineeringReview))]
    private void AddEngineeringFinding()
    {
        var finding = new RequirementReviewFinding();
        EngineeringReviewDraft!.Findings.Add(finding);
        SelectedEngineeringFinding = finding;
    }

    [RelayCommand(CanExecute = nameof(CanEditEngineeringReview))]
    private void RemoveEngineeringFinding()
    {
        if (SelectedEngineeringFinding == null) { EngineeringReviewStatus = "Select a finding to remove."; return; }
        EngineeringReviewDraft!.Findings.Remove(SelectedEngineeringFinding);
        SelectedEngineeringFinding = null;
    }

    [RelayCommand(CanExecute = nameof(CanEditEngineeringReview))]
    private void AddEngineeringEvidence()
    {
        var evidence = new RequirementReviewEvidence();
        EngineeringReviewDraft!.Evidence.Add(evidence);
        SelectedEngineeringEvidence = evidence;
    }

    [RelayCommand(CanExecute = nameof(CanEditEngineeringReview))]
    private void RemoveEngineeringEvidence()
    {
        if (SelectedEngineeringEvidence == null) { EngineeringReviewStatus = "Select evidence to remove."; return; }
        var id = SelectedEngineeringEvidence.Id;
        foreach (var finding in EngineeringReviewDraft!.Findings) finding.EvidenceIds.Remove(id);
        foreach (var decision in EngineeringReviewDraft.Decisions) decision.EvidenceIds.Remove(id);
        EngineeringReviewDraft.Evidence.Remove(SelectedEngineeringEvidence);
        SelectedEngineeringEvidence = null;
    }

    [RelayCommand(CanExecute = nameof(CanEditEngineeringReview))]
    private void AddEngineeringDecision()
    {
        var decision = new RequirementReviewDecision();
        EngineeringReviewDraft!.Decisions.Add(decision);
        SelectedEngineeringDecision = decision;
    }

    [RelayCommand(CanExecute = nameof(CanEditEngineeringReview))]
    private void RemoveEngineeringDecision()
    {
        if (SelectedEngineeringDecision == null) { EngineeringReviewStatus = "Select a decision to remove."; return; }
        foreach (var finding in EngineeringReviewDraft!.Findings) finding.DecisionIds.Remove(SelectedEngineeringDecision.Id);
        EngineeringReviewDraft.Decisions.Remove(SelectedEngineeringDecision);
        SelectedEngineeringDecision = null;
    }

    private static T CloneReviewValue<T>(T value) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value))
        ?? throw new InvalidDataException("Review data could not be copied.");

    private void ReportEngineeringReviewError(Exception ex)
    {
        EngineeringReviewStatus = $"Engineering review stopped: {ex.Message}";
        RefreshEngineeringReviewEditor();
        TestCaseEditorApp.Services.Logging.Log.Error(ex, "Engineering review workflow failed");
    }
}
