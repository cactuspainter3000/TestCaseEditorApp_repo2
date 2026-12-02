using System.IO;
using System.Text.Json;
using CommunityToolkit.Mvvm.Input;
using TestCaseEditorApp.MVVM.Models;
using TestCaseEditorApp.Services;

namespace TestCaseEditorApp.MVVM.Domains.Workshop.ViewModels;

public partial class WorkshopReproViewModel
{
    [RelayCommand(CanExecute = nameof(CanRunDraftWorkflow))]
    private async Task ExportReviewPackageAsync()
    {
        IsDraftWorkflowBusy = true;
        try
        {
            var workspace = _workspaceContext.CurrentWorkspace
                ?? throw new InvalidOperationException("Open a project before exporting a review package.");
            var requirements = _mediator.Requirements.Where(requirement => requirement.HasGeneratedTestCase).ToList();
            if (requirements.Count == 0)
                throw new InvalidOperationException("No requirements have generated cases. Generate cases or open the intended project first.");

            var projectPath = _workspaceContext.CurrentWorkspaceInfo?.Path;
            var path = _fileDialogService.ShowSaveFile("Export review package - inspect before sharing",
                "r2t2-review-package.txt", "Text files (*.txt)|*.txt", ".txt");
            if (string.IsNullOrWhiteSpace(path))
            {
                DraftWorkflowStatus = "Review export canceled. No project or Jama changes were made.";
                return;
            }
            if (!ReferenceEquals(workspace, _workspaceContext.CurrentWorkspace) ||
                projectPath != _workspaceContext.CurrentWorkspaceInfo?.Path)
                throw new InvalidOperationException("The project changed. Export again from the intended project.");
            if (!string.IsNullOrWhiteSpace(projectPath) &&
                string.Equals(Path.GetFullPath(path), Path.GetFullPath(projectPath), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Review export cannot overwrite the open project file. Choose a different path.");
            if (!string.Equals(Path.GetExtension(path), ".txt", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Choose a .txt file for the review package; project files must not be overwritten.");

            // Project models contain connection and personal metadata; export only review evidence.
            var package = new
            {
                Format = "R2T2 engineering review package",
                FormatVersion = 2,
                CapturedUtc = DateTime.UtcNow,
                Notice = "Contains engineering content, not anonymized or automatically redacted. Inspect and sanitize before sharing, and use only approved transfer/storage locations. No automatic upload.",
                Scope = "All current requirements with generated local cases, regardless of checkbox selection. Includes current in-memory edits; does not save the project.",
                Limitations = "Local evidence only; not a fresh Jama read or a claim of correctness, completeness, confirmed remote traceability, or execution results. Missing fields are preserved. No source attachments, raw AI conversations, or test plans/runs are included.",
                JamaProjectId = GetPublishProjectId(workspace),
                TotalWorkspaceRequirements = _mediator.Requirements.Count,
                IncludedRequirements = requirements.Count,
                OmittedRequirementsWithoutCases = _mediator.Requirements.Count - requirements.Count,
                IncludedCases = requirements.Sum(requirement => requirement.GeneratedTestCases.Count),
                Requirements = requirements.Select((requirement, index) => new
                {
                    ReviewKey = $"R{index + 1}",
                    requirement.Item,
                    requirement.ApiId,
                    requirement.Name,
                    requirement.Description,
                    requirement.RequirementType,
                    requirement.Status,
                    requirement.Version,
                    requirement.Rationale,
                    requirement.Allocations,
                    requirement.SafetyRequirement,
                    requirement.SafetyRationale,
                    requirement.SecurityRequirement,
                    requirement.SecurityRationale,
                    requirement.ExportControlled,
                    Source = new
                    {
                        DocumentName = Path.GetFileName(requirement.SourceDocumentName),
                        Level = requirement.SourceDocumentLevel.ToString(),
                        requirement.SourceSection,
                        requirement.TraceReference,
                        requirement.SourceJamaItemId,
                        requirement.SourceAttachmentId
                    },
                    VerificationMethods = requirement.VerificationMethods.Select(method => method.ToString()),
                    VerificationMethod = requirement.Method.ToString(),
                    requirement.VerificationMethodText,
                    requirement.VerificationMethodRaw,
                    requirement.UpstreamRelationshipsText,
                    requirement.RelationshipsText,
                    Tables = requirement.Tables.Select(table => new { table.EditableTitle, table.ColumnHeaders, table.Table }),
                    SupportingContent = new
                    {
                        requirement.LooseContent.Paragraphs,
                        requirement.LooseContent.CleanedDescription,
                        Tables = requirement.LooseContent.Tables.Select(table => new { table.EditableTitle, table.ColumnHeaders, table.Rows }),
                        ImageText = requirement.LooseContent.ExtractedImageTexts.Select(image => new
                        {
                            image.ExtractedText,
                            image.Confidence,
                            Tables = image.DetectedTables.Select(table => new { table.EditableTitle, table.ColumnHeaders, table.Rows })
                        })
                    },
                    requirement.SelectedAssumptionKeys,
                    Questions = requirement.ClarifyingQuestions.Select(question => new
                    {
                        question.Id, question.Text, question.Answer, question.Category, question.Severity,
                        question.Rationale, question.MarkedAsAssumption, question.IsSubmitted, question.Options
                    }),
                    EngineeringReview = requirement.EngineeringReview == null ? null : new
                    {
                        requirement.EngineeringReview.Id,
                        State = RequirementEngineeringReviewService.GetState(requirement).ToString(),
                        requirement.EngineeringReview.CreatedUtc,
                        requirement.EngineeringReview.EvaluatedUtc,
                        requirement.EngineeringReview.EngineerReviewedUtc,
                        requirement.EngineeringReview.Intent,
                        requirement.EngineeringReview.Category,
                        requirement.EngineeringReview.Disposition,
                        requirement.EngineeringReview.DispositionRationale,
                        requirement.EngineeringReview.VerificationApproach,
                        EvaluatedAreas = requirement.EngineeringReview.EvaluatedAreas.OrderBy(area => area),
                        Findings = requirement.EngineeringReview.Findings.Select(finding => new
                        {
                            finding.Id, finding.Area, finding.Severity, finding.Description, finding.Status,
                            finding.BlocksVerification, finding.ResolutionRationale,
                            finding.EvidenceIds, finding.DecisionIds, finding.QuestionIds
                        }),
                        Evidence = requirement.EngineeringReview.Evidence.Select(evidence => new
                        {
                            evidence.Id, evidence.Reference, evidence.Revision, evidence.Section, evidence.Description
                        }),
                        Decisions = requirement.EngineeringReview.Decisions.Select(decision => new
                        {
                            decision.Id, decision.Description, decision.Status, decision.BlocksVerification,
                            decision.Resolution, decision.EvidenceIds
                        })
                    },
                    Derivation = requirement.AtpDerivation == null ? null : new
                    {
                        requirement.AtpDerivation.SourceAtpStep,
                        DocumentName = Path.GetFileName(requirement.AtpDerivation.SourceDocumentName),
                        requirement.AtpDerivation.DerivationRationale,
                        requirement.AtpDerivation.MissingSpecifications,
                        requirement.AtpDerivation.AllocationTargets,
                        requirement.AtpDerivation.ValidationWarnings
                    },
                    Cases = requirement.GeneratedTestCases.Select((test, caseIndex) => new
                    {
                        ReviewKey = $"R{index + 1}.C{caseIndex + 1}",
                        test.Id,
                        test.ApiId,
                        test.Name,
                        test.TestCaseText,
                        test.Status,
                        test.Tags,
                        test.StepNumber,
                        test.StepAction,
                        test.StepExpectedResult,
                        test.StepNotes,
                        Steps = test.Steps.Select(step => new
                        {
                            step.StepNumber, step.StepAction, step.StepExpectedResult, step.StepNotes
                        })
                    })
                })
            };
            var text = JsonSerializer.Serialize(package, new JsonSerializerOptions { WriteIndented = true });
            var tempPath = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!,
                $".r2t2-review-{Guid.NewGuid():N}.tmp");
            try
            {
                await File.WriteAllTextAsync(tempPath, text);
                File.Move(tempPath, path, overwrite: true);
            }
            finally
            {
                if (File.Exists(tempPath)) File.Delete(tempPath);
            }
            DraftWorkflowStatus = $"Review package saved to {path}: {requirements.Count} requirements, " +
                $"{package.IncludedCases} cases. Inspect and sanitize before sharing through approved channels. Nothing was uploaded; project and Jama are unchanged.";
        }
        catch (Exception ex)
        {
            DraftWorkflowStatus = $"Review export failed: {ex.Message}";
            TestCaseEditorApp.Services.Logging.Log.Error(ex, "Review package export failed");
        }
        finally { IsDraftWorkflowBusy = false; }
    }
}
