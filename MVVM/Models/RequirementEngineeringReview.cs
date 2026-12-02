using System.Text.Json;
using System.Text.Json.Serialization;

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

public sealed class RequirementEngineeringReview
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public JsonElement? SourceSnapshot { get; set; }
    public string Intent { get; set; } = string.Empty;
    public RequirementReviewCategory Category { get; set; }
    public RequirementReviewDisposition Disposition { get; set; }
    public string DispositionRationale { get; set; } = string.Empty;
    public string VerificationApproach { get; set; } = string.Empty;
    public HashSet<RequirementReviewArea> EvaluatedAreas { get; set; } = [];
    public DateTime? EvaluatedUtc { get; set; }
    public DateTime? EngineerReviewedUtc { get; set; }
    public string? ReviewedContentFingerprint { get; set; }
    public List<RequirementReviewFinding> Findings { get; set; } = [];
    public List<RequirementReviewEvidence> Evidence { get; set; } = [];
    public List<RequirementReviewDecision> Decisions { get; set; } = [];
}

public sealed class RequirementReviewFinding
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public RequirementReviewArea Area { get; set; }
    public RequirementReviewSeverity Severity { get; set; } = RequirementReviewSeverity.Medium;
    public string Description { get; set; } = string.Empty;
    public RequirementReviewFindingStatus Status { get; set; }
    public bool BlocksVerification { get; set; } = true;
    public string ResolutionRationale { get; set; } = string.Empty;
    public List<Guid> EvidenceIds { get; set; } = [];
    public List<Guid> DecisionIds { get; set; } = [];
    public List<Guid> QuestionIds { get; set; } = [];
}

public sealed class RequirementReviewEvidence
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Reference { get; set; } = string.Empty;
    public string Revision { get; set; } = string.Empty;
    public string Section { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
}

public sealed class RequirementReviewDecision
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Description { get; set; } = string.Empty;
    public RequirementReviewDecisionStatus Status { get; set; }
    public bool BlocksVerification { get; set; } = true;
    public string Resolution { get; set; } = string.Empty;
    public List<Guid> EvidenceIds { get; set; } = [];
}
