using System.Text.Json;
using System.Text.Json.Serialization;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace TestCaseEditorApp.MVVM.Models;

[JsonConverter(typeof(JsonStringEnumConverter<RequirementReviewCategory>))]
public enum RequirementReviewCategory
{
    Unspecified, Capability, Performance, Interface, Constraint, ProcessObligation
}

[JsonConverter(typeof(JsonStringEnumConverter<RequirementReviewArea>))]
public enum RequirementReviewArea
{
    Unspecified, Scope, Clarity, SourceSupport, Completeness, MeasurementPerformance, Interfaces,
    Operations, Evidence, Lifecycle, Verifiability
}

public enum RequirementEngineeringReviewState
{
    NotEvaluated, InProgress, Stale, ChangesNeeded, AwaitingEngineerReview, EngineerReviewed
}

[JsonConverter(typeof(JsonStringEnumConverter<RequirementReviewDisposition>))]
public enum RequirementReviewDisposition
{
    Unspecified, Retain, Clarify, Decompose, MoveToProcessArtifact
}

[JsonConverter(typeof(JsonStringEnumConverter<RequirementReviewSeverity>))]
public enum RequirementReviewSeverity { Low, Medium, High }

[JsonConverter(typeof(JsonStringEnumConverter<RequirementReviewFindingStatus>))]
public enum RequirementReviewFindingStatus { Open, Resolved, NotApplicable }

[JsonConverter(typeof(JsonStringEnumConverter<RequirementReviewDecisionStatus>))]
public enum RequirementReviewDecisionStatus { Open, Resolved, Deferred }

public sealed partial class RequirementEngineeringReview : ObservableObject
{
    [ObservableProperty] private Guid id = Guid.NewGuid();
    [ObservableProperty] private DateTime createdUtc = DateTime.UtcNow;
    [ObservableProperty] private JsonElement? sourceSnapshot;
    [ObservableProperty] private string intent = string.Empty;
    [ObservableProperty] private RequirementReviewCategory category;
    [ObservableProperty] private RequirementReviewDisposition disposition;
    [ObservableProperty] private string dispositionRationale = string.Empty;
    [ObservableProperty] private string verificationApproach = string.Empty;
    public HashSet<RequirementReviewArea> EvaluatedAreas { get; set; } = [];
    [ObservableProperty] private DateTime? evaluatedUtc;
    [ObservableProperty] private DateTime? engineerReviewedUtc;
    [ObservableProperty] private string? reviewedContentFingerprint;
    public ObservableCollection<RequirementReviewFinding> Findings { get; set; } = [];
    public ObservableCollection<RequirementReviewEvidence> Evidence { get; set; } = [];
    public ObservableCollection<RequirementReviewDecision> Decisions { get; set; } = [];
}

public sealed partial class RequirementReviewFinding : ObservableObject
{
    [ObservableProperty] private Guid id = Guid.NewGuid();
    [ObservableProperty] private RequirementReviewArea area;
    [ObservableProperty] private RequirementReviewSeverity severity = RequirementReviewSeverity.Medium;
    [ObservableProperty] private string description = string.Empty;
    [ObservableProperty] private RequirementReviewFindingStatus status;
    [ObservableProperty] private bool blocksVerification = true;
    [ObservableProperty] private string resolutionRationale = string.Empty;
    // Keep links after generated properties to preserve pre-editor review fingerprints.
    [JsonPropertyOrder(1)]
    public List<Guid> EvidenceIds { get; set; } = [];
    [JsonPropertyOrder(1)]
    public List<Guid> DecisionIds { get; set; } = [];
    [JsonPropertyOrder(1)]
    public List<Guid> QuestionIds { get; set; } = [];
}

public sealed partial class RequirementReviewEvidence : ObservableObject
{
    [ObservableProperty] private Guid id = Guid.NewGuid();
    [ObservableProperty] private string reference = string.Empty;
    [ObservableProperty] private string revision = string.Empty;
    [ObservableProperty] private string section = string.Empty;
    [ObservableProperty] private string description = string.Empty;
}

public sealed partial class RequirementReviewDecision : ObservableObject
{
    [ObservableProperty] private Guid id = Guid.NewGuid();
    [ObservableProperty] private string description = string.Empty;
    [ObservableProperty] private RequirementReviewDecisionStatus status;
    [ObservableProperty] private bool blocksVerification = true;
    [ObservableProperty] private string resolution = string.Empty;
    [JsonPropertyOrder(1)]
    public List<Guid> EvidenceIds { get; set; } = [];
}
