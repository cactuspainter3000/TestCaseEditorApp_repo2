using System.IO;
using System.Text.Json;
using TestCaseEditorApp.MVVM.Models;
using TestCaseEditorApp.Services;

namespace TestCaseEditorApp.Tests;

[TestClass]
public class RequirementEngineeringReviewTests
{
    [TestMethod]
    public void LegacyWorkspace_IsUnassessedAndQuestionIdsBecomeStableAfterSave()
    {
        var workspace = JsonSerializer.Deserialize<Workspace>(
            """{"Requirements":[{"Item":"R1","ClarifyingQuestions":[{"Text":"Which configuration?"}]}]}""")!;
        var requirement = workspace.Requirements.Single();
        Assert.IsNull(requirement.EngineeringReview);
        Assert.AreEqual(RequirementEngineeringReviewState.NotEvaluated, RequirementEngineeringReviewService.GetState(requirement));
        var questionId = requirement.ClarifyingQuestions.Single().Id;
        var restored = JsonSerializer.Deserialize<Workspace>(JsonSerializer.Serialize(workspace))!;
        Assert.AreNotEqual(Guid.Empty, questionId);
        Assert.AreEqual(questionId, restored.Requirements.Single().ClarifyingQuestions.Single().Id);
    }

    [TestMethod]
    public void EmptyFindings_DoNotMeanEvaluatedAndScopeMustBeExplicit()
    {
        var requirement = Source();
        RequirementEngineeringReviewService.Start(requirement);
        var review = requirement.EngineeringReview!;
        Assert.AreEqual(RequirementEngineeringReviewState.InProgress, RequirementEngineeringReviewService.GetState(requirement));
        Assert.ThrowsException<InvalidOperationException>(() => RequirementEngineeringReviewService.CompleteEvaluation(requirement));
        Assert.IsNull(review.EvaluatedUtc);

        review.EvaluatedAreas.Add(RequirementReviewArea.Clarity);
        RequirementEngineeringReviewService.CompleteEvaluation(requirement);

        Assert.AreEqual(0, review.Findings.Count);
        Assert.AreEqual(RequirementEngineeringReviewState.AwaitingEngineerReview, RequirementEngineeringReviewService.GetState(requirement));
        Assert.IsNull(review.EngineerReviewedUtc);
        Assert.ThrowsException<InvalidOperationException>(() => RequirementEngineeringReviewService.RecordEngineerReview(requirement));
    }

    [TestMethod]
    public void BlockingDecisionsRemainUnresolvedWhenDeferred_AndReviewEditsInvalidateEngineerStamp()
    {
        var requirement = EvaluatedSource();
        var review = requirement.EngineeringReview!;
        var decision = new RequirementReviewDecision
        {
            Description = "Establish applicable configuration", Status = RequirementReviewDecisionStatus.Deferred,
            Resolution = "Awaiting stakeholder input"
        };
        review.Decisions.Add(decision);
        Assert.AreEqual(RequirementEngineeringReviewState.ChangesNeeded, RequirementEngineeringReviewService.GetState(requirement));
        Assert.ThrowsException<InvalidOperationException>(() => RequirementEngineeringReviewService.RecordEngineerReview(requirement));
        Assert.IsNull(review.EngineerReviewedUtc);

        decision.Status = RequirementReviewDecisionStatus.Resolved;
        decision.Resolution = "Configuration A is the approved scope.";
        RequirementEngineeringReviewService.RecordEngineerReview(requirement);
        Assert.AreEqual(RequirementEngineeringReviewState.EngineerReviewed, RequirementEngineeringReviewService.GetState(requirement));

        review.VerificationApproach = "Revised approach pending review";
        Assert.AreEqual(RequirementEngineeringReviewState.AwaitingEngineerReview, RequirementEngineeringReviewService.GetState(requirement));
        RequirementEngineeringReviewService.RecordEngineerReview(requirement);
        Assert.AreEqual(RequirementEngineeringReviewState.EngineerReviewed, RequirementEngineeringReviewService.GetState(requirement));
    }

    [DataTestMethod]
    [DataRow("description")]
    [DataRow("question")]
    [DataRow("table")]
    [DataRow("provenance")]
    [DataRow("assumption")]
    public void ChangedInputsBecomeStale_AndReopeningPreservesDecisions(string input)
    {
        var requirement = EvaluatedSource();
        var review = requirement.EngineeringReview!;
        review.Decisions.Add(new() { Description = "Nonblocking follow-up", BlocksVerification = false });
        RequirementEngineeringReviewService.RecordEngineerReview(requirement);
        switch (input)
        {
            case "description": requirement.Description += " Changed"; break;
            case "question": requirement.ClarifyingQuestions[0].Answer = "Configuration B"; break;
            case "table": requirement.Tables[0].Table[0][1] = "Different"; break;
            case "provenance": requirement.SourceSection = "4.3"; break;
            case "assumption": requirement.SelectedAssumptionKeys.Add("unapproved-input"); break;
        }

        Assert.AreEqual(RequirementEngineeringReviewState.Stale, RequirementEngineeringReviewService.GetState(requirement));
        Assert.ThrowsException<InvalidOperationException>(() => RequirementEngineeringReviewService.RecordEngineerReview(requirement));
        Assert.ThrowsException<InvalidOperationException>(() => RequirementEngineeringReviewService.CompleteEvaluation(requirement));
        Assert.ThrowsException<InvalidOperationException>(() => RequirementEngineeringReviewService.Start(requirement));
        var id = review.Id;
        RequirementEngineeringReviewService.ReopenForCurrentSource(requirement);
        Assert.AreEqual(id, requirement.EngineeringReview!.Id);
        Assert.AreEqual(1, review.Decisions.Count);
        Assert.IsNull(review.EvaluatedUtc);
        Assert.IsNull(review.EngineerReviewedUtc);
        Assert.AreEqual(RequirementEngineeringReviewState.InProgress, RequirementEngineeringReviewService.GetState(requirement));
    }

    [TestMethod]
    public void EngineerReview_CannotIncludeFindingsOutsideTheEvaluatedScope()
    {
        var requirement = EvaluatedSource();
        var review = requirement.EngineeringReview!;
        review.Findings.Add(new()
        {
            Area = RequirementReviewArea.Interfaces, Description = "Interface scope is unresolved",
            BlocksVerification = false
        });

        Assert.ThrowsException<InvalidOperationException>(() => RequirementEngineeringReviewService.RecordEngineerReview(requirement));
        Assert.IsNull(review.EngineerReviewedUtc);
        review.EvaluatedAreas.Add(RequirementReviewArea.Interfaces);
        RequirementEngineeringReviewService.CompleteEvaluation(requirement);
        RequirementEngineeringReviewService.RecordEngineerReview(requirement);
        Assert.AreEqual(RequirementEngineeringReviewState.EngineerReviewed, RequirementEngineeringReviewService.GetState(requirement));
    }

    [TestMethod]
    public void CheckpointSaveReload_PreservesLinkedCollectionsAndReviewWithoutTreatingAiOrCasesAsApproval()
    {
        var path = Path.GetTempFileName();
        try
        {
            var requirement = EvaluatedSource();
            var review = requirement.EngineeringReview!;
            var evidence = new RequirementReviewEvidence { Reference = "Approved specification", Revision = "A", Section = "4.2" };
            var decision = new RequirementReviewDecision
            {
                Description = "Applicable configuration", Status = RequirementReviewDecisionStatus.Resolved,
                Resolution = "Configuration A", EvidenceIds = [evidence.Id]
            };
            review.Evidence.Add(evidence);
            review.Decisions.Add(decision);
            review.Findings.Add(new()
            {
                Area = RequirementReviewArea.SourceSupport, Description = "Scope needs an authoritative reference",
                Status = RequirementReviewFindingStatus.Resolved, ResolutionRationale = "Stakeholder reference recorded",
                EvidenceIds = [evidence.Id], DecisionIds = [decision.Id],
                QuestionIds = [requirement.ClarifyingQuestions[0].Id]
            });
            RequirementEngineeringReviewService.RecordEngineerReview(requirement);
            requirement.Analysis = new() { OriginalQualityScore = 10, ImprovedRequirement = "AI replacement" };
            requirement.GeneratedTestCases.Add(new() { Id = "TC1", Name = "Candidate" });
            File.WriteAllText(path, JsonSerializer.Serialize(new Workspace { Requirements = [requirement] }));
            var saved = ProjectWorkspaceSave.Prepare(path, [requirement]);
            File.WriteAllText(path, JsonSerializer.Serialize(saved, new JsonSerializerOptions { WriteIndented = true }));
            var restored = WorkspaceService.Load(path).Requirements.Single();

            Assert.AreEqual(RequirementEngineeringReviewState.EngineerReviewed, RequirementEngineeringReviewService.GetState(restored));
            Assert.AreEqual("The test system shall record the configuration identifier.", restored.Description);
            Assert.AreEqual(review.Id, restored.EngineeringReview!.Id);
            RequirementEngineeringReviewService.Validate(restored);
            var sources = new[] { restored }.SelectMany(item => item.EngineeringReview!.Findings)
                .SelectMany(finding => finding.EvidenceIds).ToList();
            CollectionAssert.AreEqual(new[] { evidence.Id }, sources);
            Assert.AreEqual(requirement.ClarifyingQuestions[0].Id, restored.EngineeringReview.Findings[0].QuestionIds.Single());
        }
        finally { File.Delete(path); }
    }

    [DataTestMethod]
    [DataRow("evidence")]
    [DataRow("decision")]
    [DataRow("question")]
    [DataRow("duplicate-id")]
    [DataRow("resolution")]
    [DataRow("unclassified")]
    [DataRow("duplicate-reference")]
    public void InvalidReviewLinksAndResolutionsAreRejected(string error)
    {
        var requirement = EvaluatedSource();
        var review = requirement.EngineeringReview!;
        var finding = new RequirementReviewFinding { Description = "Missing scope", Area = RequirementReviewArea.SourceSupport };
        review.Findings.Add(finding);
        switch (error)
        {
            case "evidence": finding.EvidenceIds.Add(Guid.NewGuid()); break;
            case "decision": finding.DecisionIds.Add(Guid.NewGuid()); break;
            case "question": finding.QuestionIds.Add(Guid.NewGuid()); break;
            case "duplicate-id": review.Findings.Add(new() { Id = finding.Id, Description = "Duplicate" }); break;
            case "resolution": finding.Status = RequirementReviewFindingStatus.Resolved; break;
            case "unclassified": finding.Area = RequirementReviewArea.Unspecified; break;
            case "duplicate-reference":
                var evidence = new RequirementReviewEvidence { Reference = "Approved specification" };
                review.Evidence.Add(evidence);
                finding.EvidenceIds.AddRange([evidence.Id, evidence.Id]);
                break;
        }

        Assert.ThrowsException<InvalidDataException>(() => RequirementEngineeringReviewService.CompleteEvaluation(requirement));
        Assert.IsNull(review.EngineerReviewedUtc);
    }

    [TestMethod]
    public void LegacyReviewedFingerprint_RemainsValidWithObservableReviewRecords()
    {
        var requirement = Source();
        RequirementEngineeringReviewService.Start(requirement);
        var review = requirement.EngineeringReview!;
        review.Intent = "Review existing input";
        review.Category = RequirementReviewCategory.Capability;
        review.Disposition = RequirementReviewDisposition.Retain;
        review.DispositionRationale = "Supported";
        review.VerificationApproach = "Inspect";
        review.EvaluatedAreas.Add(RequirementReviewArea.Clarity);
        var decisionId = Guid.Parse("22222222-2222-2222-2222-222222222222");
        review.Findings.Add(new()
        {
            Id = Guid.Parse("11111111-1111-1111-1111-111111111111"),
            Area = RequirementReviewArea.Clarity, Description = "Recorded issue",
            Status = RequirementReviewFindingStatus.Resolved, ResolutionRationale = "Addressed",
            DecisionIds = [decisionId]
        });
        review.Decisions.Add(new()
        {
            Id = decisionId, Description = "Scope", Status = RequirementReviewDecisionStatus.Resolved,
            Resolution = "Agreed"
        });
        review.EvaluatedUtc = review.EngineerReviewedUtc = DateTime.UtcNow;
        // Fingerprint produced by the pre-editor model's persisted property order.
        review.ReviewedContentFingerprint = "E04749539F2FB3F4AFAFB1BDD45202A9B156FABA95A661E3B9C4D0E74EB86861";

        var restored = JsonSerializer.Deserialize<Requirement>(JsonSerializer.Serialize(requirement))!;

        Assert.AreEqual(RequirementEngineeringReviewState.EngineerReviewed,
            RequirementEngineeringReviewService.GetState(restored));
    }

    private static Requirement Source() => new()
    {
        Item = "R1", Name = "Configuration record", ApiId = "123",
        Description = "The test system shall record the configuration identifier.",
        SourceDocumentName = "Specification.docx", SourceSection = "4.2",
        Tables = [new() { EditableTitle = "Scope", Table = [["Configuration", "A"]] }],
        ClarifyingQuestions = [new() { Text = "Which configuration?", Answer = "Configuration A" }]
    };

    private static Requirement EvaluatedSource()
    {
        var requirement = Source();
        RequirementEngineeringReviewService.Start(requirement);
        var review = requirement.EngineeringReview!;
        review.Intent = "Associate results with the configuration used";
        review.Category = RequirementReviewCategory.Capability;
        review.Disposition = RequirementReviewDisposition.Retain;
        review.DispositionRationale = "The source establishes the intended record.";
        review.VerificationApproach = "Inspect the recorded configuration identifier.";
        review.EvaluatedAreas.UnionWith([RequirementReviewArea.Clarity, RequirementReviewArea.SourceSupport]);
        RequirementEngineeringReviewService.CompleteEvaluation(requirement);
        return requirement;
    }
}
