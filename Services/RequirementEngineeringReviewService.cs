using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TestCaseEditorApp.MVVM.Models;

namespace TestCaseEditorApp.Services;

public static class RequirementEngineeringReviewService
{
    public static void Start(Requirement requirement)
    {
        ArgumentNullException.ThrowIfNull(requirement);
        if (requirement.EngineeringReview != null)
            throw new InvalidOperationException("A review already exists. Reopen it explicitly to preserve its findings and decisions.");
        requirement.EngineeringReview = new() { SourceSnapshot = CaptureSourceSnapshot(requirement) };
    }

    public static void ReopenForCurrentSource(Requirement requirement)
    {
        var review = RequireReview(requirement);
        review.SourceSnapshot = CaptureSourceSnapshot(requirement);
        review.EvaluatedUtc = null;
        review.EngineerReviewedUtc = null;
        review.ReviewedContentFingerprint = null;
    }

    public static RequirementEngineeringReviewState GetState(Requirement requirement)
    {
        ArgumentNullException.ThrowIfNull(requirement);
        var review = requirement.EngineeringReview;
        if (review == null) return RequirementEngineeringReviewState.NotEvaluated;
        if (review.SourceSnapshot == null) return RequirementEngineeringReviewState.NotEvaluated;
        if (JsonSerializer.Serialize(review.SourceSnapshot.Value) != JsonSerializer.Serialize(CaptureSourceSnapshot(requirement)))
            return RequirementEngineeringReviewState.Stale;
        if (!review.EvaluatedUtc.HasValue) return RequirementEngineeringReviewState.InProgress;
        if (HasBlockingItems(review)) return RequirementEngineeringReviewState.ChangesNeeded;
        return review.EngineerReviewedUtc.HasValue && review.ReviewedContentFingerprint == ReviewFingerprint(review)
            ? RequirementEngineeringReviewState.EngineerReviewed
            : RequirementEngineeringReviewState.AwaitingEngineerReview;
    }

    public static void CompleteEvaluation(Requirement requirement)
    {
        var review = RequireCurrentReview(requirement);
        Validate(requirement);
        ValidateEvaluationScope(review);
        review.EvaluatedUtc = DateTime.UtcNow;
        review.EngineerReviewedUtc = null;
        review.ReviewedContentFingerprint = null;
    }

    public static void RecordEngineerReview(Requirement requirement)
    {
        var review = RequireCurrentReview(requirement);
        Validate(requirement);
        if (!review.EvaluatedUtc.HasValue || review.EvaluatedAreas.Count == 0)
            throw new InvalidOperationException("Complete an evaluation before recording engineer review.");
        ValidateEvaluationScope(review);
        if (HasBlockingItems(review))
            throw new InvalidOperationException("Resolve blocking findings and decisions before recording engineer review. Deferred decisions remain unresolved.");
        if (review.Category == RequirementReviewCategory.Unspecified || string.IsNullOrWhiteSpace(review.Intent) ||
            review.Disposition == RequirementReviewDisposition.Unspecified || string.IsNullOrWhiteSpace(review.DispositionRationale))
            throw new InvalidOperationException("Record the requirement intent, category, disposition, and disposition rationale.");
        review.ReviewedContentFingerprint = ReviewFingerprint(review);
        review.EngineerReviewedUtc = DateTime.UtcNow;
    }

    public static void Validate(Requirement requirement)
    {
        var review = RequireReview(requirement);
        EnsureIds(review.Findings.Select(item => item.Id), "finding");
        EnsureIds(review.Evidence.Select(item => item.Id), "evidence");
        EnsureIds(review.Decisions.Select(item => item.Id), "decision");
        EnsureIds(requirement.ClarifyingQuestions.Select(item => item.Id), "question");
        if (review.Id == Guid.Empty || !Enum.IsDefined(review.Category) || !Enum.IsDefined(review.Disposition) ||
            review.EvaluatedAreas.Any(area => !Enum.IsDefined(area) || area == RequirementReviewArea.Unspecified))
            throw new InvalidDataException("Review identity, category, disposition, or evaluated area is invalid.");

        var evidenceIds = review.Evidence.Select(item => item.Id).ToHashSet();
        var decisionIds = review.Decisions.Select(item => item.Id).ToHashSet();
        var questionIds = requirement.ClarifyingQuestions.Select(item => item.Id).ToHashSet();
        foreach (var evidence in review.Evidence)
            if (string.IsNullOrWhiteSpace(evidence.Reference))
                throw new InvalidDataException("Each evidence record needs an identifiable source reference.");
        foreach (var finding in review.Findings)
        {
            if (!Enum.IsDefined(finding.Area) || finding.Area == RequirementReviewArea.Unspecified ||
                !Enum.IsDefined(finding.Severity) || !Enum.IsDefined(finding.Status) ||
                string.IsNullOrWhiteSpace(finding.Description))
                throw new InvalidDataException("Each finding needs a description and valid area, severity, and status.");
            if (finding.Status != RequirementReviewFindingStatus.Open && string.IsNullOrWhiteSpace(finding.ResolutionRationale))
                throw new InvalidDataException("Resolved or non-applicable findings need a resolution rationale.");
            EnsureReferences(finding.EvidenceIds, evidenceIds, "evidence");
            EnsureReferences(finding.DecisionIds, decisionIds, "decision");
            EnsureReferences(finding.QuestionIds, questionIds, "question");
        }
        foreach (var decision in review.Decisions)
        {
            if (!Enum.IsDefined(decision.Status) || string.IsNullOrWhiteSpace(decision.Description))
                throw new InvalidDataException("Each decision needs a description and valid status.");
            if (decision.Status != RequirementReviewDecisionStatus.Open && string.IsNullOrWhiteSpace(decision.Resolution))
                throw new InvalidDataException("Resolved or deferred decisions need a recorded resolution or deferral rationale.");
            EnsureReferences(decision.EvidenceIds, evidenceIds, "evidence");
        }
    }

    private static bool HasBlockingItems(RequirementEngineeringReview review) =>
        review.Findings.Any(item => item.BlocksVerification && item.Status == RequirementReviewFindingStatus.Open) ||
        review.Decisions.Any(item => item.BlocksVerification && item.Status != RequirementReviewDecisionStatus.Resolved);

    private static void ValidateEvaluationScope(RequirementEngineeringReview review)
    {
        if (review.EvaluatedAreas.Count == 0)
            throw new InvalidOperationException("Record the areas evaluated; an empty findings list does not establish an evaluation.");
        if (review.Findings.Any(finding => !review.EvaluatedAreas.Contains(finding.Area)))
            throw new InvalidOperationException("Each finding must belong to an explicitly evaluated area.");
    }

    private static RequirementEngineeringReview RequireReview(Requirement requirement)
    {
        ArgumentNullException.ThrowIfNull(requirement);
        return requirement.EngineeringReview ?? throw new InvalidOperationException("Start an engineering review first.");
    }

    private static RequirementEngineeringReview RequireCurrentReview(Requirement requirement)
    {
        var review = RequireReview(requirement);
        if (review.SourceSnapshot == null || GetState(requirement) == RequirementEngineeringReviewState.Stale)
            throw new InvalidOperationException("The review has no current source snapshot. Reopen it against the current requirement and evaluate again.");
        return review;
    }

    private static void EnsureIds(IEnumerable<Guid> ids, string kind)
    {
        var values = ids.ToList();
        if (values.Contains(Guid.Empty) || values.Distinct().Count() != values.Count)
            throw new InvalidDataException($"Review {kind} IDs must be nonempty and unique.");
    }

    private static void EnsureReferences(IEnumerable<Guid> references, HashSet<Guid> knownIds, string kind)
    {
        var ids = references.ToList();
        if (ids.Distinct().Count() != ids.Count || ids.Any(id => !knownIds.Contains(id)))
            throw new InvalidDataException($"Review contains an unknown or duplicate {kind} reference.");
    }

    private static string ReviewFingerprint(RequirementEngineeringReview review) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
        {
            review.Intent, review.Category, review.Disposition, review.DispositionRationale,
            review.VerificationApproach, EvaluatedAreas = review.EvaluatedAreas.OrderBy(area => area),
            review.Findings, review.Evidence, review.Decisions
        }))));

    public static JsonElement CaptureSourceSnapshot(Requirement requirement)
    {
        ArgumentNullException.ThrowIfNull(requirement);
        return JsonSerializer.SerializeToElement(new
        {
            requirement.Item, requirement.ApiId, requirement.Name, requirement.Description, requirement.RequirementType,
            requirement.Version, requirement.CurrentVersion, requirement.Rationale, requirement.Allocations, requirement.Allocation,
            requirement.SourceDocumentName, requirement.SourceDocumentLevel, requirement.SourceSection,
            requirement.Heading, requirement.SourcePrefix, requirement.SourcePrefixType, requirement.SourcePrefixEvidence,
            requirement.TraceReference, requirement.SourceJamaItemId, requirement.SourceAttachmentId,
            requirement.SafetyRequirement, requirement.SafetyRationale, requirement.SecurityRequirement,
            requirement.SecurityRationale, requirement.ExportControlled, requirement.UpstreamRelationshipsText,
            requirement.RelationshipsText, requirement.Method, requirement.VerificationMethodText, requirement.VerificationMethodRaw,
            VerificationMethods = requirement.VerificationMethods.OrderBy(method => method),
            requirement.Tables, requirement.LooseContent, requirement.AtpDerivation,
            SelectedAssumptionKeys = requirement.SelectedAssumptionKeys.OrderBy(key => key, StringComparer.Ordinal),
            Questions = requirement.ClarifyingQuestions.OrderBy(question => question.Id)
        });
    }
}
