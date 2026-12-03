using System.Collections.ObjectModel;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using System.Xml.Linq;
using Moq;
using Microsoft.Extensions.Logging.Abstractions;
using TestCaseEditorApp.MVVM.Domains.NewProject.Mediators;
using TestCaseEditorApp.MVVM.Domains.Requirements.Mediators;
using TestCaseEditorApp.MVVM.Domains.TestCaseCreation.Models;
using TestCaseEditorApp.MVVM.Domains.TestCaseCreation.Services;
using TestCaseEditorApp.MVVM.Domains.Workshop.ViewModels;
using TestCaseEditorApp.MVVM.Models;
using TestCaseEditorApp.Services;

namespace TestCaseEditorApp.Tests;

[TestClass]
public class WorkshopDraftMilestoneTests
{
    private readonly Mock<IRequirementsMediator> _mediator = new();
    private readonly Mock<IWorkspaceContext> _context = new();
    private readonly Mock<ITestCaseGenerationService> _generation = new();
    private readonly Mock<IJamaConnectService> _jama = new();
    private readonly Mock<IPersistenceService> _persistence = new();
    private readonly Mock<IFileDialogService> _fileDialog = new();
    private readonly Requirement _requirement = new() { Item = "DEMO-REQ-1", ApiId = "123", Name = "Warning" };
    private readonly Workspace _workspace = new() { JamaProjectId = 42, AnythingLLMWorkspaceSlug = "demo" };
    private string _path = string.Empty;

    [TestInitialize]
    public void Initialize()
    {
        _path = Path.GetTempFileName();
        File.WriteAllText(_path, JsonSerializer.Serialize(_workspace));
        _mediator.SetupGet(m => m.Requirements).Returns(new ObservableCollection<Requirement> { _requirement });
        _context.SetupGet(c => c.CurrentWorkspace).Returns(_workspace);
        _context.SetupGet(c => c.CurrentWorkspaceInfo).Returns(new WorkspaceInfo { Path = _path });
        _persistence.Setup(p => p.Save(_path, It.IsAny<Workspace>()))
            .Callback<string, Workspace>((path, workspace) => File.WriteAllText(path, JsonSerializer.Serialize(workspace)));
        _jama.Setup(j => j.GetDraftPublicationOptionsAsync(42, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new JamaDraftOptions([new(194, "Test Case")], [new(501, "Verification", 194)], [new(7, "Verifies")]));
    }

    [TestCleanup]
    public void Cleanup() => File.Delete(_path);

    [DataTestMethod]
    [DataRow(false, "no item types with category TEST_CASE")]
    [DataRow(true, "no compatible existing destinations")]
    public async Task DestinationDiscovery_ExplainsEmptyChoicesWithProjectId(bool hasTestCaseType, string expectedMessage)
    {
        _jama.Setup(j => j.GetDraftPublicationOptionsAsync(42, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new JamaDraftOptions(hasTestCaseType ? [new(194, "Test Case")] : [], [], [new(7, "traces")]));
        var vm = Create();

        await vm.LoadDraftDestinationsCommand.ExecuteAsync(null);

        StringAssert.Contains(vm.DraftWorkflowStatus, "project 42");
        StringAssert.Contains(vm.DraftWorkflowStatus, expectedMessage);
        Assert.AreEqual(hasTestCaseType ? 1 : 0, vm.DraftItemTypes.Count);
        Assert.AreEqual(0, vm.DraftContainers.Count);
        Assert.AreEqual(1, vm.DraftRelationshipTypes.Count);
        Assert.IsNull(vm.SelectedDraftItemType);
        Assert.IsFalse(vm.IsDraftWorkflowBusy);
    }

    [TestMethod]
    public async Task ContainerCreation_UnconfirmedOutcomeBlocksRepeatedCreation()
    {
        var vm = Create();
        _jama.Setup(j => j.GetDraftContainerCreationOptionsAsync(42, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new JamaContainerCreationOptions([new(10, "System")],
                [new(55, "Folder", "SECTION", null, [])]));
        await vm.LoadDraftDestinationsCommand.ExecuteAsync(null);
        vm.SelectedDraftItemType = vm.DraftItemTypes.Single();
        await vm.LoadDraftContainerCreationOptionsCommand.ExecuteAsync(null);
        vm.SelectedDraftContainerParent = vm.DraftContainerParents.Single();
        vm.SelectedDraftContainerKind = vm.DraftContainerKinds.Single();
        vm.DraftContainerName = "Folder";
        vm.PreviewDraftContainerCreationCommand.Execute(null);
        _jama.Setup(j => j.CreateDraftContainerAsync(It.IsAny<JamaCreateContainerRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("Response lost"));
        await vm.ConfirmDraftContainerCreationCommand.ExecuteAsync(null);

        vm.PreviewDraftContainerCreationCommand.Execute(null);
        await vm.ConfirmDraftContainerCreationCommand.ExecuteAsync(null);

        _jama.Verify(j => j.CreateDraftContainerAsync(It.IsAny<JamaCreateContainerRequest>(), It.IsAny<CancellationToken>()), Times.Once);
        Assert.IsTrue(string.IsNullOrEmpty(vm.DraftContainerCreationPreview));
    }

    [TestMethod]
    public async Task ContainerCreation_RequiresPreviewAndExplicitLookup()
    {
        var vm = Create();
        _jama.Setup(j => j.GetDraftContainerCreationOptionsAsync(42, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new JamaContainerCreationOptions([new(10, "System")],
                [new(54, "Set", "SET", "export", [new(9, "Option")])]));
        await vm.LoadDraftDestinationsCommand.ExecuteAsync(null);
        vm.SelectedDraftItemType = vm.DraftItemTypes.Single();
        await vm.LoadDraftContainerCreationOptionsCommand.ExecuteAsync(null);
        vm.SelectedDraftContainerParent = vm.DraftContainerParents.Single();
        vm.SelectedDraftContainerKind = vm.DraftContainerKinds.Single();
        vm.DraftContainerName = "Cases";
        vm.DraftContainerSetKey = "CASE";
        vm.PreviewDraftContainerCreationCommand.Execute(null);
        Assert.IsTrue(string.IsNullOrEmpty(vm.DraftContainerCreationPreview));
        await vm.ConfirmDraftContainerCreationCommand.ExecuteAsync(null);
        _jama.Verify(j => j.CreateDraftContainerAsync(It.IsAny<JamaCreateContainerRequest>(), It.IsAny<CancellationToken>()), Times.Never);

        vm.SelectedDraftContainerLookup = vm.DraftContainerLookupOptions.Single();
        vm.PreviewDraftContainerCreationCommand.Execute(null);
        StringAssert.Contains(vm.DraftContainerCreationPreview, "Cases");
        _jama.Setup(j => j.CreateDraftContainerAsync(It.IsAny<JamaCreateContainerRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(777);
        await vm.ConfirmDraftContainerCreationCommand.ExecuteAsync(null);
        _jama.Verify(j => j.CreateDraftContainerAsync(It.Is<JamaCreateContainerRequest>(r =>
            r.ParentId == 10 && r.LookupOptionId == 9 && r.SetKey == "CASE"), It.IsAny<CancellationToken>()), Times.Once);
        StringAssert.Contains(vm.DraftWorkflowStatus, "777");
    }

    [TestMethod]
    public async Task ReviewExport_IncludesAllCasesAndReviewEvidenceWithoutSettingsOrPersonalMetadata()
    {
        var exportPath = _path + ".txt";
        try
        {
            var before = File.ReadAllText(_path);
            _workspace.SourceDocPath = @"C:\private-source-folder\whole-document.docx";
            _workspace.CreatedBy = "workspace-user-not-for-export";
            _requirement.CreatedBy = "requirement-user-not-for-export";
            _requirement.SourceDocumentName = @"C:\private-source-folder\input.docx";
            _requirement.SourceDocumentLevel = RequirementSourceLevel.L0;
            _requirement.SourceSection = "4.2";
            _requirement.Description = "Current unsaved requirement text";
            _requirement.Rationale = "Protect the operator";
            _requirement.VerificationMethods = [VerificationMethod.Test];
            _requirement.Tables = [new() { EditableTitle = "Limits", Table = [["Voltage", "28 V"]] }];
            _requirement.ClarifyingQuestions = [new() { Text = "What tolerance?", Answer = "", MarkedAsAssumption = true }];
            _requirement.AtpDerivation = new()
            {
                SourceAtpStep = "Apply power",
                SourceDocumentName = @"C:\private-source-folder\procedure.docx",
                MissingSpecifications = ["tolerance"]
            };
            _requirement.CurrentResponse = new() { Output = "raw-ai-response-not-for-export" };
            RequirementEngineeringReviewService.Start(_requirement);
            _requirement.EngineeringReview!.Findings.Add(new()
            {
                Area = RequirementReviewArea.SourceSupport, Description = "Tolerance needs an authoritative source",
                QuestionIds = [_requirement.ClarifyingQuestions[0].Id]
            });
            _requirement.GeneratedTestCases.Add(new()
            {
                Id = "TC-1", ApiId = "900", Name = "Verify warning", TestCaseText = "Inject fault",
                Assigned = "case-assignee-not-for-export", StepAction = "Legacy action",
                Steps = [new() { StepNumber = 1, StepAction = "Apply 28 V", StepExpectedResult = "", StepNotes = "Record reading" }]
            });
            _mediator.Object.Requirements.Add(new()
            {
                Item = "DEMO-REQ-2", GeneratedTestCases = [new() { Id = "TC-1", Name = "" }]
            });
            _mediator.Object.Requirements.Add(new() { Item = "NO-CASES", Description = "omitted-requirement-text" });
            _fileDialog.Setup(dialog => dialog.ShowSaveFile(It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>())).Returns(exportPath);
            var vm = Create();
            Assert.IsTrue(vm.DraftRequirements.All(row => !row.IsSelected));

            await vm.ExportReviewPackageCommand.ExecuteAsync(null);

            var text = File.ReadAllText(exportPath);
            using var json = JsonDocument.Parse(text);
            var package = json.RootElement;
            Assert.AreEqual(2, package.GetProperty("IncludedRequirements").GetInt32());
            Assert.AreEqual(2, package.GetProperty("IncludedCases").GetInt32());
            Assert.AreEqual(1, package.GetProperty("OmittedRequirementsWithoutCases").GetInt32());
            var first = package.GetProperty("Requirements")[0];
            Assert.AreEqual("Current unsaved requirement text", first.GetProperty("Description").GetString());
            Assert.AreEqual("L0", first.GetProperty("Source").GetProperty("Level").GetString());
            Assert.AreEqual("input.docx", first.GetProperty("Source").GetProperty("DocumentName").GetString());
            Assert.AreEqual("28 V", first.GetProperty("Tables")[0].GetProperty("Table")[0][1].GetString());
            Assert.AreEqual("tolerance", first.GetProperty("Derivation").GetProperty("MissingSpecifications")[0].GetString());
            Assert.AreEqual("", first.GetProperty("Questions")[0].GetProperty("Answer").GetString());
            Assert.AreEqual(_requirement.ClarifyingQuestions[0].Id, first.GetProperty("Questions")[0].GetProperty("Id").GetGuid());
            var exportedReview = first.GetProperty("EngineeringReview");
            Assert.AreEqual("InProgress", exportedReview.GetProperty("State").GetString());
            Assert.AreEqual(_requirement.ClarifyingQuestions[0].Id,
                exportedReview.GetProperty("Findings")[0].GetProperty("QuestionIds")[0].GetGuid());
            Assert.IsFalse(exportedReview.TryGetProperty("SourceSnapshot", out _));
            Assert.IsFalse(exportedReview.TryGetProperty("ReviewedContentFingerprint", out _));
            var test = first.GetProperty("Cases")[0];
            Assert.AreEqual("R1.C1", test.GetProperty("ReviewKey").GetString());
            Assert.AreEqual("900", test.GetProperty("ApiId").GetString());
            Assert.AreEqual("Legacy action", test.GetProperty("StepAction").GetString());
            Assert.AreEqual("Apply 28 V", test.GetProperty("Steps")[0].GetProperty("StepAction").GetString());
            Assert.AreEqual("", test.GetProperty("Steps")[0].GetProperty("StepExpectedResult").GetString());
            Assert.AreEqual("Record reading", test.GetProperty("Steps")[0].GetProperty("StepNotes").GetString());
            var secondCase = package.GetProperty("Requirements")[1].GetProperty("Cases")[0];
            Assert.AreEqual("TC-1", secondCase.GetProperty("Id").GetString());
            Assert.AreEqual("R2.C1", secondCase.GetProperty("ReviewKey").GetString());
            Assert.AreEqual("", secondCase.GetProperty("Name").GetString());
            foreach (var excluded in new[] { "AnythingLLM", "SourceDocPath", "private-source-folder",
                "workspace-user-not-for-export", "requirement-user-not-for-export", "case-assignee-not-for-export",
                "raw-ai-response-not-for-export", "omitted-requirement-text" })
                Assert.IsFalse(text.Contains(excluded, StringComparison.Ordinal), excluded);
            Assert.AreEqual(before, File.ReadAllText(_path));
            _jama.VerifyNoOtherCalls();
            _generation.VerifyNoOtherCalls();
            _persistence.VerifyNoOtherCalls();
            StringAssert.Contains(vm.DraftWorkflowStatus, "Nothing was uploaded");
            Assert.IsFalse(vm.IsDraftWorkflowBusy);
        }
        finally { File.Delete(exportPath); }
    }

    [TestMethod]
    public async Task ReviewExport_NoCasesOrCanceledDialogLeavesFilesUnchanged()
    {
        var before = File.ReadAllText(_path);
        var vm = Create();
        await vm.ExportReviewPackageCommand.ExecuteAsync(null);
        StringAssert.Contains(vm.DraftWorkflowStatus, "No requirements have generated cases");
        _fileDialog.Verify(dialog => dialog.ShowSaveFile(It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>()), Times.Never);
        _requirement.GeneratedTestCases.Add(new() { Id = "TC-1" });

        await vm.ExportReviewPackageCommand.ExecuteAsync(null);

        StringAssert.Contains(vm.DraftWorkflowStatus, "canceled");
        Assert.AreEqual(before, File.ReadAllText(_path));
        Assert.IsFalse(vm.IsDraftWorkflowBusy);
        _jama.VerifyNoOtherCalls();
        _persistence.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task ReviewExport_RejectsProjectAndOtherNonTextOutput(bool currentProject)
    {
        var before = File.ReadAllText(_path);
        _requirement.GeneratedTestCases.Add(new() { Id = "TC-1" });
        _fileDialog.Setup(dialog => dialog.ShowSaveFile(It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>()))
            .Returns(currentProject ? _path : _path + ".tcex.json");
        var vm = Create();

        await vm.ExportReviewPackageCommand.ExecuteAsync(null);

        StringAssert.Contains(vm.DraftWorkflowStatus, currentProject ? "cannot overwrite" : "Choose a .txt file");
        Assert.AreEqual(before, File.ReadAllText(_path));
        Assert.IsFalse(File.Exists(_path + ".tcex.json"));
        _jama.VerifyNoOtherCalls();
    }

    [TestMethod]
    public async Task ReviewExport_FailedReplacementPreservesExistingOutputAndCleansTemporaryFile()
    {
        var exportDirectory = _path + ".review";
        Directory.CreateDirectory(exportDirectory);
        var exportPath = Path.Combine(exportDirectory, "package.txt");
        File.WriteAllText(exportPath, "Previous export");
        try
        {
            _requirement.GeneratedTestCases.Add(new() { Id = "TC-1" });
            _fileDialog.Setup(dialog => dialog.ShowSaveFile(It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>())).Returns(exportPath);
            var vm = Create();
            using (new FileStream(exportPath, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                await vm.ExportReviewPackageCommand.ExecuteAsync(null);
            }

            Assert.AreEqual("Previous export", File.ReadAllText(exportPath));
            StringAssert.Contains(vm.DraftWorkflowStatus, "Review export failed");
            Assert.AreEqual(0, Directory.GetFiles(exportDirectory, ".r2t2-review-*.tmp").Length);
            Assert.IsFalse(vm.IsDraftWorkflowBusy);
        }
        finally
        {
            File.Delete(exportPath);
            Directory.Delete(exportDirectory);
        }
    }

    [TestMethod]
    public async Task SchemaExport_SavesLocalIndexUsingExistingJamaService()
    {
        var exportPath = _path + ".schema.json";
        try
        {
            _fileDialog.Setup(dialog => dialog.ShowSaveFile(It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>())).Returns(exportPath);
            _jama.Setup(j => j.GetProjectSchemaIndexAsync(42, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new JamaProjectSchemaIndex(42, DateTime.UtcNow, [], [], [], [],
                    new Dictionary<string, IReadOnlyList<string>>(), [new("Relationship rules", "Not available")]));
            var vm = Create();

            await vm.ExportJamaSchemaIndexCommand.ExecuteAsync(null);

            Assert.IsTrue(File.Exists(exportPath));
            using var json = JsonDocument.Parse(File.ReadAllText(exportPath));
            Assert.AreEqual(42, json.RootElement.GetProperty("ProjectId").GetInt32());
            StringAssert.Contains(vm.DraftWorkflowStatus, "1 limitations or errors");
        }
        finally
        {
            if (File.Exists(exportPath)) File.Delete(exportPath);
        }
    }

    [TestMethod]
    public async Task SchemaExport_RejectsOpenProjectAsOutputWithoutRemoteRequest()
    {
        _fileDialog.Setup(dialog => dialog.ShowSaveFile(It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>())).Returns(_path);
        var vm = Create();
        await vm.ExportJamaSchemaIndexCommand.ExecuteAsync(null);

        StringAssert.Contains(vm.DraftWorkflowStatus, "cannot overwrite");
        _jama.Verify(j => j.GetProjectSchemaIndexAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.AreEqual(42, Load().JamaProjectId);
    }

    [TestMethod]
    public async Task SchemaExport_CancellationLeavesExistingOutputUntouched()
    {
        var exportPath = _path + ".schema.json";
        try
        {
            File.WriteAllText(exportPath, "Existing export");
            _fileDialog.Setup(dialog => dialog.ShowSaveFile(It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>())).Returns(exportPath);
            var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _jama.Setup(j => j.GetProjectSchemaIndexAsync(42, It.IsAny<CancellationToken>()))
                .Returns(async (int _, CancellationToken ct) =>
                {
                    started.SetResult();
                    await Task.Delay(Timeout.Infinite, ct);
                    throw new InvalidOperationException("Unreachable");
                });
            var vm = Create();
            var export = vm.ExportJamaSchemaIndexCommand.ExecuteAsync(null);
            await started.Task;

            vm.ExportJamaSchemaIndexCancelCommand.Execute(null);
            await export;

            Assert.AreEqual("Existing export", File.ReadAllText(exportPath));
            StringAssert.Contains(vm.DraftWorkflowStatus, "canceled");
            Assert.IsFalse(vm.IsDraftWorkflowBusy);
        }
        finally { File.Delete(exportPath); }
    }

    [TestMethod]
    public async Task SelectedGeneration_CheckpointsFlaggedDraftAndPointsToReviewWarnings()
    {
        var vm = Create();
        vm.DraftRequirements.Single().IsSelected = true;
        var generated = Generated();
        generated.Notes = "Original model note\n\nGENERATION REVIEW WARNINGS (not approval):\n- Review case notes.";
        _generation.Setup(g => g.GenerateTestCasesForSingleRequirementAsync(_requirement,
            It.IsAny<Action<string, int, int>>(), It.IsAny<CancellationToken>())).ReturnsAsync([generated]);

        await vm.GenerateSelectedDraftsCommand.ExecuteAsync(null);

        var saved = Load().Requirements.Single().GeneratedTestCases.Single();
        Assert.AreEqual("AI Draft", saved.Status);
        StringAssert.Contains(saved.TestCaseText, generated.Notes);
        StringAssert.Contains(vm.DraftWorkflowStatus, "generation review warnings");
    }

    [TestMethod]
    public async Task SelectedGeneration_RejectedContentDisplaysServiceReasonWithoutAddingCases()
    {
        var vm = Create();
        vm.DraftRequirements.Single().IsSelected = true;
        _generation.Setup(g => g.GenerateTestCasesForSingleRequirementAsync(_requirement,
            It.IsAny<Action<string, int, int>>(), It.IsAny<CancellationToken>()))
            .Callback<Requirement, Action<string, int, int>, CancellationToken>((_, progress, _) =>
                progress("Generated content was rejected: copied response-template guidance.", 1, 1))
            .ReturnsAsync([]);

        await vm.GenerateSelectedDraftsCommand.ExecuteAsync(null);

        Assert.AreEqual(0, _requirement.GeneratedTestCases.Count);
        StringAssert.Contains(vm.DraftRequirements.Single().Result, "copied response-template guidance");
    }

    [TestMethod]
    public async Task SelectedGeneration_CheckpointsAndResumeSkipsExistingCases()
    {
        var unselected = new Requirement { Item = "OTHER" };
        _mediator.Object.Requirements.Add(unselected);
        var vm = Create();
        vm.DraftRequirements[0].IsSelected = true;
        _generation.Setup(g => g.GenerateTestCasesForSingleRequirementAsync(_requirement,
            It.IsAny<Action<string, int, int>>(), It.IsAny<CancellationToken>())).ReturnsAsync([Generated()]);

        await vm.GenerateSelectedDraftsCommand.ExecuteAsync(null);
        await vm.GenerateSelectedDraftsCommand.ExecuteAsync(null);

        Assert.AreEqual(0, unselected.GeneratedTestCases.Count);
        Assert.AreEqual("TC-1", Load().Requirements.Single(r => r.Item == "DEMO-REQ-1").GeneratedTestCases.Single().Id);
        _generation.Verify(g => g.GenerateTestCasesForSingleRequirementAsync(_requirement,
            It.IsAny<Action<string, int, int>>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [TestMethod]
    public async Task SelectedGeneration_FileCheckpointReloadsWorkspace_ContinuesAndPublishesPreview()
    {
        var management = new Mock<INewProjectMediator>();
        management.Setup(m => m.GetCurrentWorkspaceInfo()).Returns(new WorkspaceInfo { Path = _path });
        var context = new WorkspaceContextService(management.Object, NullLogger<WorkspaceContextService>.Instance);
        var vm = new WorkshopReproViewModel(_mediator.Object, Mock.Of<IWorkspaceDiagnosticsService>(),
            Mock.Of<IFileDialogService>(), Mock.Of<IJamaDocumentParserService>(), context, _jama.Object,
            _generation.Object, _persistence.Object, Mock.Of<ITestPlanDraftService>());
        var original = context.CurrentWorkspace;
        var saveNumber = 0;
        _persistence.Setup(p => p.Save(_path, It.IsAny<Workspace>()))
            .Callback<string, Workspace>((path, workspace) =>
            {
                File.WriteAllText(path, JsonSerializer.Serialize(workspace));
                File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddSeconds(++saveNumber));
            });
        vm.LoadDraftRequirementsCommand.Execute(null);
        vm.DraftRequirements.Single().IsSelected = true;
        _generation.Setup(g => g.GenerateTestCasesForSingleRequirementAsync(_requirement,
            It.IsAny<Action<string, int, int>>(), It.IsAny<CancellationToken>())).ReturnsAsync([Generated()]);

        await vm.GenerateSelectedDraftsCommand.ExecuteAsync(null);

        Assert.AreNotSame(original, context.CurrentWorkspace);
        Assert.AreEqual(1, Load().Requirements.Single().GeneratedTestCases.Count);
        StringAssert.Contains(vm.DraftWorkflowStatus, "1 processed successfully");
        await Preview(vm);
        _jama.Setup(j => j.CreateStructuredDraftTestCaseAsync(42, 501, 194, It.IsAny<string>(),
            It.IsAny<string>(), It.IsAny<IReadOnlyList<JamaDraftStep>>(), It.IsAny<CancellationToken>())).ReturnsAsync(900);
        await vm.PublishDraftsCommand.ExecuteAsync(null);
        StringAssert.Contains(vm.DraftWorkflowStatus, "Published and linked 1");
    }

    [TestMethod]
    public async Task SelectedGeneration_ProjectPathChangesAfterCheckpoint_StopsBeforeLlmRequest()
    {
        var vm = Create();
        vm.DraftRequirements.Single().IsSelected = true;
        _persistence.Setup(p => p.Save(_path, It.IsAny<Workspace>()))
            .Callback(() => _context.SetupGet(c => c.CurrentWorkspaceInfo)
                .Returns(new WorkspaceInfo { Path = _path + ".other" }));

        await vm.GenerateSelectedDraftsCommand.ExecuteAsync(null);

        StringAssert.Contains(vm.DraftWorkflowStatus, "project or selected requirements changed");
        _generation.Verify(g => g.GenerateTestCasesForSingleRequirementAsync(It.IsAny<Requirement>(),
            It.IsAny<Action<string, int, int>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [TestMethod]
    public async Task SelectedGeneration_JamaAssociationChangesAfterCheckpoint_StopsBeforeLlmRequest()
    {
        var vm = Create();
        vm.DraftRequirements.Single().IsSelected = true;
        _persistence.Setup(p => p.Save(_path, It.IsAny<Workspace>()))
            .Callback(() => _workspace.JamaProjectId = 99);

        await vm.GenerateSelectedDraftsCommand.ExecuteAsync(null);

        StringAssert.Contains(vm.DraftWorkflowStatus, "project or selected requirements changed");
        _generation.Verify(g => g.GenerateTestCasesForSingleRequirementAsync(It.IsAny<Requirement>(),
            It.IsAny<Action<string, int, int>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [TestMethod]
    public async Task FiftySelectedRequirements_AllProduceSavedLinkedDraftsWithoutPublishing()
    {
        _mediator.Object.Requirements.Clear();
        foreach (var id in Enumerable.Range(1, 50))
            _mediator.Object.Requirements.Add(new Requirement { Item = $"REQ-{id}", ApiId = (1000 + id).ToString() });
        var vm = Create();
        foreach (var row in vm.DraftRequirements) row.IsSelected = true;
        _generation.Setup(g => g.GenerateTestCasesForSingleRequirementAsync(It.IsAny<Requirement>(),
            It.IsAny<Action<string, int, int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Requirement requirement, Action<string, int, int>? _, CancellationToken _) =>
            {
                var test = Generated();
                test.CoveredRequirementIds = [requirement.Item];
                return new List<LLMTestCase> { test };
            });

        await vm.GenerateSelectedDraftsCommand.ExecuteAsync(null);

        var saved = Load();
        Assert.AreEqual(50, saved.Requirements.Count);
        Assert.IsTrue(saved.Requirements.All(requirement => requirement.GeneratedTestCases.Count == 1));
        StringAssert.Contains(vm.DraftWorkflowStatus, "50 processed successfully");
        _persistence.Verify(p => p.Save(_path, It.IsAny<Workspace>()), Times.Exactly(51));
        _jama.VerifyNoOtherCalls();
    }

    [TestMethod]
    public async Task Publication_RequiresPreviewAndSavesCreatedIdBeforeLinking()
    {
        var vm = CreateWithDraft();
        await vm.PublishDraftsCommand.ExecuteAsync(null);
        _jama.Verify(j => j.CreateStructuredDraftTestCaseAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(),
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<JamaDraftStep>>(), It.IsAny<CancellationToken>()), Times.Never);
        await Preview(vm);
        Assert.IsFalse(vm.DraftPublicationPreview.Contains("[AI DRAFT]", StringComparison.Ordinal));
        Assert.IsFalse(vm.DraftPublicationPreview.Contains("AI-generated draft", StringComparison.Ordinal));
        _jama.Setup(j => j.CreateStructuredDraftTestCaseAsync(42, 501, 194, "Verify warning",
            It.IsAny<string>(), It.IsAny<IReadOnlyList<JamaDraftStep>>(), It.IsAny<CancellationToken>())).ReturnsAsync(900);
        _jama.Setup(j => j.LinkDraftTestCaseAsync(42, 123, 900, 7, It.IsAny<CancellationToken>()))
            .Callback(() => Assert.AreEqual("900", Load().Requirements.Single().GeneratedTestCases.Single().ApiId))
            .Returns(Task.CompletedTask);

        await vm.PublishDraftsCommand.ExecuteAsync(null);
        _jama.Verify(j => j.CreateStructuredDraftTestCaseAsync(42, 501, 194, "Verify warning",
            It.Is<string>(description => description.StartsWith("Local case ID: TC-1\n") &&
                description.Contains("Source requirement: DEMO-REQ-1 (Jama item 123)") &&
                !description.Contains("AI-generated draft")), It.IsAny<IReadOnlyList<JamaDraftStep>>(), It.IsAny<CancellationToken>()), Times.Once);
        Assert.AreEqual("AI Draft - published and linked", Load().Requirements.Single().GeneratedTestCases.Single().Status);
        StringAssert.Contains(vm.DraftWorkflowStatus, "Published and linked 1");
    }

    [TestMethod]
    public async Task ChangedStructuredStep_InvalidatesPreviewWithoutCreatingItem()
    {
        var vm = CreateWithDraft();
        await Preview(vm);
        _requirement.GeneratedTestCases.Single().Steps.Single().StepAction = "Changed action";

        await vm.PublishDraftsCommand.ExecuteAsync(null);

        StringAssert.Contains(vm.DraftWorkflowStatus, "changed");
        _jama.Verify(j => j.CreateStructuredDraftTestCaseAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(),
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<JamaDraftStep>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [TestMethod]
    public async Task Publication_ContentChangedDuringPreflight_StopsBeforeCreation()
    {
        var vm = CreateWithDraft();
        await Preview(vm);
        _jama.Setup(j => j.ValidateDraftDestinationAsync(42, 501, 194,
            It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .Callback(() => _requirement.GeneratedTestCases.Single().Name = "Changed after preview")
            .Returns(Task.CompletedTask);

        await vm.PublishDraftsCommand.ExecuteAsync(null);

        StringAssert.Contains(vm.DraftWorkflowStatus, "changed during publication");
        _jama.Verify(j => j.CreateStructuredDraftTestCaseAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(),
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<JamaDraftStep>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [TestMethod]
    [DataRow("description")]
    [DataRow("support")]
    [DataRow("table")]
    public async Task SelectedGeneration_RequirementEditedDuringRequest_DoesNotAttachStaleDrafts(string change)
    {
        _requirement.Tables.Add(new() { Table = [["Reference", "A"]] });
        var vm = Create();
        vm.DraftRequirements.Single().IsSelected = true;
        _generation.Setup(g => g.GenerateTestCasesForSingleRequirementAsync(_requirement,
            It.IsAny<Action<string, int, int>>(), It.IsAny<CancellationToken>()))
            .Callback(() =>
            {
                switch (change)
                {
                    case "description": _requirement.Description = "Changed during generation"; break;
                    case "support": _requirement.LooseContent.Paragraphs.Add("New supporting context"); break;
                    case "table": _requirement.Tables[0].Table[0][1] = "B"; break;
                }
            })
            .ReturnsAsync([Generated()]);

        await vm.GenerateSelectedDraftsCommand.ExecuteAsync(null);

        Assert.AreEqual(0, _requirement.GeneratedTestCases.Count);
        StringAssert.Contains(vm.DraftRequirements.Single().Result, "requirement changed");
        StringAssert.Contains(vm.DraftWorkflowStatus, "1 failed");
    }

    [TestMethod]
    public async Task UnknownCreation_IsSavedAndCannotBeAutomaticallyRetried()
    {
        var vm = CreateWithDraft();
        await Preview(vm);
        _jama.Setup(j => j.CreateStructuredDraftTestCaseAsync(42, 501, 194, It.IsAny<string>(),
            It.IsAny<string>(), It.IsAny<IReadOnlyList<JamaDraftStep>>(), It.IsAny<CancellationToken>())).ThrowsAsync(new HttpRequestException("Response lost"));
        await vm.PublishDraftsCommand.ExecuteAsync(null);
        Assert.AreEqual("AI Draft - creation outcome unconfirmed", Load().Requirements.Single().GeneratedTestCases.Single().Status);
        vm.PreviewDraftPublicationCommand.Execute(null);
        await vm.PublishDraftsCommand.ExecuteAsync(null);
        _jama.Verify(j => j.CreateStructuredDraftTestCaseAsync(42, 501, 194, It.IsAny<string>(),
            It.IsAny<string>(), It.IsAny<IReadOnlyList<JamaDraftStep>>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [TestMethod]
    public async Task LinkFailure_ResumesKnownItemWithoutRecreating()
    {
        var vm = CreateWithDraft();
        await Preview(vm);
        _jama.Setup(j => j.CreateStructuredDraftTestCaseAsync(42, 501, 194, It.IsAny<string>(),
            It.IsAny<string>(), It.IsAny<IReadOnlyList<JamaDraftStep>>(), It.IsAny<CancellationToken>())).ReturnsAsync(900);
        _jama.SetupSequence(j => j.LinkDraftTestCaseAsync(42, 123, 900, 7, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("Link rejected")).Returns(Task.CompletedTask);
        await vm.PublishDraftsCommand.ExecuteAsync(null);
        vm.PreviewDraftPublicationCommand.Execute(null);
        await vm.PublishDraftsCommand.ExecuteAsync(null);
        _jama.Verify(j => j.CreateStructuredDraftTestCaseAsync(42, 501, 194, It.IsAny<string>(),
            It.IsAny<string>(), It.IsAny<IReadOnlyList<JamaDraftStep>>(), It.IsAny<CancellationToken>()), Times.Once);
        Assert.AreEqual("AI Draft - published and linked", Load().Requirements.Single().GeneratedTestCases.Single().Status);
    }

    [TestMethod]
    public async Task SaveFailure_StopsBeforeRemoteCreation()
    {
        var vm = CreateWithDraft();
        await Preview(vm);
        _persistence.Setup(p => p.Save(_path, It.IsAny<Workspace>())).Throws(new IOException("Disk full"));
        await vm.PublishDraftsCommand.ExecuteAsync(null);
        _jama.Verify(j => j.CreateStructuredDraftTestCaseAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(),
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<JamaDraftStep>>(), It.IsAny<CancellationToken>()), Times.Never);
        StringAssert.Contains(vm.DraftWorkflowStatus, "Disk full");
    }

    [TestMethod]
    public async Task ChangedContent_InvalidatesPublicationPreview()
    {
        var vm = CreateWithDraft();
        await Preview(vm);
        _requirement.GeneratedTestCases.Single().Name = "Changed";
        await vm.PublishDraftsCommand.ExecuteAsync(null);
        _jama.Verify(j => j.CreateStructuredDraftTestCaseAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(),
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<JamaDraftStep>>(), It.IsAny<CancellationToken>()), Times.Never);
        StringAssert.Contains(vm.DraftWorkflowStatus, "changed");
    }

    [TestMethod]
    public async Task SelectedGeneration_CancellationKeepsCompletedCheckpoint()
    {
        var second = new Requirement { ApiId = "124", Item = "DEMO-REQ-2" };
        _mediator.Object.Requirements.Add(second);
        var vm = Create();
        foreach (var row in vm.DraftRequirements) row.IsSelected = true;
        _generation.Setup(g => g.GenerateTestCasesForSingleRequirementAsync(_requirement,
            It.IsAny<Action<string, int, int>>(), It.IsAny<CancellationToken>())).ReturnsAsync([Generated()]);
        var pending = new TaskCompletionSource<List<LLMTestCase>>();
        _generation.Setup(g => g.GenerateTestCasesForSingleRequirementAsync(second,
            It.IsAny<Action<string, int, int>>(), It.IsAny<CancellationToken>()))
            .Callback(() => vm.GenerateSelectedDraftsCancelCommand.Execute(null)).Returns(pending.Task);

        var running = vm.GenerateSelectedDraftsCommand.ExecuteAsync(null);
        pending.SetResult([]);
        await running;

        Assert.AreEqual(1, Load().Requirements.Single(r => r.ApiId == "123").GeneratedTestCases.Count);
        Assert.AreEqual(0, second.GeneratedTestCases.Count);
        StringAssert.Contains(vm.DraftWorkflowStatus, "canceled");
        Assert.IsFalse(vm.IsDraftWorkflowBusy);
    }

    [TestMethod]
    public async Task SelectedGeneration_ContinuesAfterInvalidResultAndCheckpointsLaterSuccess()
    {
        var second = new Requirement { ApiId = "124", Item = "DEMO-REQ-2" };
        _mediator.Object.Requirements.Add(second);
        var vm = Create();
        foreach (var row in vm.DraftRequirements) row.IsSelected = true;
        _generation.Setup(g => g.GenerateTestCasesForSingleRequirementAsync(_requirement,
            It.IsAny<Action<string, int, int>>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);
        var test = Generated();
        test.CoveredRequirementIds = [second.Item];
        _generation.Setup(g => g.GenerateTestCasesForSingleRequirementAsync(second,
            It.IsAny<Action<string, int, int>>(), It.IsAny<CancellationToken>())).ReturnsAsync([test]);

        await vm.GenerateSelectedDraftsCommand.ExecuteAsync(null);

        Assert.AreEqual(0, Load().Requirements.Single(r => r.ApiId == "123").GeneratedTestCases.Count);
        Assert.AreEqual(1, Load().Requirements.Single(r => r.ApiId == "124").GeneratedTestCases.Count);
        StringAssert.Contains(vm.DraftWorkflowStatus, "1 failed");
    }

    [TestMethod]
    public async Task IncompatibleContainer_IsRejectedWithoutRemoteWrites()
    {
        var vm = CreateWithDraft();
        await vm.LoadDraftDestinationsCommand.ExecuteAsync(null);
        vm.SelectedDraftItemType = vm.DraftItemTypes.Single();
        vm.SelectedDraftContainer = new JamaDraftOption(502, "Requirements", 193);
        vm.SelectedDraftRelationshipType = vm.DraftRelationshipTypes.Single();
        vm.PreviewDraftPublicationCommand.Execute(null);
        await vm.PublishDraftsCommand.ExecuteAsync(null);
        Assert.IsTrue(string.IsNullOrEmpty(vm.DraftPublicationPreview));
        _jama.Verify(j => j.CreateStructuredDraftTestCaseAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(),
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<JamaDraftStep>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [TestMethod]
    public void RequirementTree_WpfCheckboxSelectsOnlyFolderDescendants()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                _mediator.Object.Requirements.Add(new Requirement { Item = "COMMON", ApiId = "124" });
                _mediator.Object.Requirements.Add(new Requirement { Item = "SECOND", ApiId = "125" });
                var vm = Create();
                _jama.SetupGet(j => j.IsConfigured).Returns(true);
                _jama.Setup(j => j.GetRequirementTreeItemsAsync(42, It.IsAny<CancellationToken>()))
                    .ReturnsAsync([new(1, null, "Functional Test"), new(2, null, "Common"),
                        new(123, 1, "First"), new(124, 2, "Other"), new(125, 1, "Second")]);
                vm.LoadDraftRequirementsCommand.ExecuteAsync(null).GetAwaiter().GetResult();

                var root = new DirectoryInfo(AppContext.BaseDirectory);
                while (root != null && !File.Exists(Path.Combine(root.FullName, "TestCaseEditorApp.csproj"))) root = root.Parent;
                Assert.IsNotNull(root);
                var view = XDocument.Load(Path.Combine(root.FullName, "MVVM", "Domains", "Workshop", "Views", "WorkshopDesignerReproView.xaml"));
                XNamespace p = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
                XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
                var tab = view.Descendants(p + "TabItem").Single(item => (string?)item.Attribute("Header") == "Draft Test Case Delivery");
                var treeXml = tab.Descendants(p + "TreeView").Single();
                var xml = new XElement(p + "UserControl", new XAttribute(XNamespace.Xmlns + "x", x),
                    new XElement(p + "UserControl.Resources", new XElement(p + "ResourceDictionary",
                        new XAttribute("Source", "/TestCaseEditorApp;component/Resources/DesignSystem.xaml"))),
                    new XElement(treeXml));
                var control = (UserControl)XamlReader.Parse(xml.ToString());
                control.DataContext = vm;
                control.Measure(new Size(900, 600));
                control.Arrange(new Rect(0, 0, 900, 600));
                control.UpdateLayout();
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                var tree = (TreeView)control.Content;
                var item = (TreeViewItem)tree.ItemContainerGenerator.ContainerFromIndex(0);
                var checkbox = Descendants<CheckBox>(item).Single(box => Equals(box.Content, "Functional Test"));
                checkbox.SetCurrentValue(ToggleButton.IsCheckedProperty, true);
                Assert.IsTrue(vm.DraftRequirements.Single(row => row.Requirement.Item == "DEMO-REQ-1").IsSelected);
                Assert.IsTrue(vm.DraftRequirements.Single(row => row.Requirement.Item == "SECOND").IsSelected);
                Assert.IsFalse(vm.DraftRequirements.Single(row => row.Requirement.Item == "COMMON").IsSelected);
                vm.DraftRequirements.Single(row => row.Requirement.Item == "SECOND").IsSelected = false;
                Assert.IsNull(checkbox.IsChecked);
            }
            catch (Exception ex) { failure = ex; }
            finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(30)), "Tree UI check did not complete.");
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject parent) where T : DependencyObject
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            var child = VisualTreeHelper.GetChild(parent, index);
            if (child is T match) yield return match;
            foreach (var descendant in Descendants<T>(child)) yield return descendant;
        }
    }

    [TestMethod]
    public async Task RequirementTree_ContainerSelectionTracksDescendantsAndExcludesOtherBranches()
    {
        _mediator.Object.Requirements.Add(new Requirement { Item = "SECOND", ApiId = "124" });
        _mediator.Object.Requirements.Add(new Requirement { Item = "COMMON", ApiId = "125" });
        _mediator.Object.Requirements.Add(new Requirement { Item = "LOCAL" });
        var vm = Create();
        _jama.SetupGet(j => j.IsConfigured).Returns(true);
        _jama.Setup(j => j.GetRequirementTreeItemsAsync(42, It.IsAny<CancellationToken>()))
            .ReturnsAsync([
                new(1, null, "Software"), new(2, 1, "Functional Test"), new(3, 2, "Nested"),
                new(4, 1, "Common"), new(123, 2, "First"), new(124, 3, "Second"),
                new(125, 4, "Common requirement")
            ]);

        await vm.LoadDraftRequirementsCommand.ExecuteAsync(null);

        var software = vm.DraftRequirementTree.Single(node => node.Label == "Software");
        var functional = software.Children.Single(node => node.Label == "Functional Test");
        var common = software.Children.Single(node => node.Label == "Common");
        functional.IsSelected = true;
        Assert.IsTrue(vm.DraftRequirements.Single(row => row.Requirement.Item == "DEMO-REQ-1").IsSelected);
        Assert.IsTrue(vm.DraftRequirements.Single(row => row.Requirement.Item == "SECOND").IsSelected);
        Assert.IsFalse(vm.DraftRequirements.Single(row => row.Requirement.Item == "COMMON").IsSelected);
        Assert.IsFalse(vm.DraftRequirements.Single(row => row.Requirement.Item == "LOCAL").IsSelected);
        Assert.IsNull(software.IsSelected);
        Assert.AreEqual(false, common.IsSelected);
        Assert.AreEqual("Checked requirements: 2 / 4", vm.DraftSelectionSummary);
        StringAssert.Contains(vm.DraftWorkflowStatus, "1 requirement(s) could not be located");

        functional.Children.Single(node => node.Label.StartsWith("DEMO-REQ-1")).IsSelected = false;
        Assert.IsNull(functional.IsSelected);
        _generation.Setup(g => g.GenerateTestCasesForSingleRequirementAsync(It.IsAny<Requirement>(),
            It.IsAny<Action<string, int, int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Requirement requirement, Action<string, int, int>? _, CancellationToken _) =>
            {
                var test = Generated();
                test.CoveredRequirementIds = [requirement.Item];
                return [test];
            });
        await vm.GenerateSelectedDraftsCommand.ExecuteAsync(null);
        _generation.Verify(g => g.GenerateTestCasesForSingleRequirementAsync(
            It.Is<Requirement>(r => r.Item == "SECOND"), It.IsAny<Action<string, int, int>>(),
            It.IsAny<CancellationToken>()), Times.Once);
        _generation.Verify(g => g.GenerateTestCasesForSingleRequirementAsync(
            It.Is<Requirement>(r => r.Item != "SECOND"), It.IsAny<Action<string, int, int>>(),
            It.IsAny<CancellationToken>()), Times.Never);
        StringAssert.Contains(functional.Children.Single(node => node.Label == "Nested").Children.Single().Result,
            "Saved 1 draft case");
        vm.ClearDraftRequirementSelectionCommand.Execute(null);
        Assert.AreEqual(false, software.IsSelected);
        Assert.AreEqual("Unlocated requirements", vm.DraftRequirementTree.Last().Label);
    }

    [TestMethod]
    public async Task RequirementTree_ProjectChangedDuringReadDiscardsOldSelection()
    {
        var vm = Create();
        _jama.SetupGet(j => j.IsConfigured).Returns(true);
        var pending = new TaskCompletionSource<IReadOnlyList<JamaRequirementTreeItem>>();
        _jama.Setup(j => j.GetRequirementTreeItemsAsync(42, It.IsAny<CancellationToken>()))
            .Returns(pending.Task);

        var loading = vm.LoadDraftRequirementsCommand.ExecuteAsync(null);
        _context.SetupGet(c => c.CurrentWorkspace).Returns(new Workspace { JamaProjectId = 99 });
        pending.SetResult([new(123, null, "Old project requirement")]);
        await loading;

        Assert.AreEqual(0, vm.DraftRequirements.Count);
        Assert.AreEqual(0, vm.DraftRequirementTree.Count);
        StringAssert.Contains(vm.DraftWorkflowStatus, "Project changed");
    }

    [TestMethod]
    public async Task RequirementTree_IncompleteHierarchyAndReadFailureKeepRowsIndividuallySelectable()
    {
        var vm = Create();
        _jama.SetupGet(j => j.IsConfigured).Returns(true);
        _jama.Setup(j => j.GetRequirementTreeItemsAsync(42, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new(123, 999, "Missing parent")]);
        await vm.LoadDraftRequirementsCommand.ExecuteAsync(null);
        var unlocated = vm.DraftRequirementTree.Single();
        Assert.AreEqual("Unlocated requirements", unlocated.Label);
        unlocated.Children.Single().IsSelected = true;
        Assert.IsTrue(vm.DraftRequirements.Single().IsSelected);

        _jama.Setup(j => j.GetRequirementTreeItemsAsync(42, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("No access"));
        await vm.LoadDraftRequirementsCommand.ExecuteAsync(null);
        StringAssert.Contains(vm.DraftWorkflowStatus, "Could not load Jama hierarchy: No access");
        Assert.AreEqual("Unlocated requirements", vm.DraftRequirementTree.Single().Label);
        Assert.IsFalse(vm.DraftRequirements.Single().IsSelected);
    }

    [TestMethod]
    public async Task BulkSelection_UpdatesAllRowsAndSummaryAndInvalidatesPreview()
    {
        _mediator.Object.Requirements.Add(new Requirement { Item = "SECOND", ApiId = "124" });
        _requirement.GeneratedTestCases.Add(Generated().ToWorkspaceTestCase());
        var vm = Create();
        vm.DraftRequirements[0].IsSelected = true;
        await Preview(vm);

        vm.SelectAllDraftRequirementsCommand.Execute(null);

        Assert.IsTrue(vm.DraftRequirements.All(row => row.IsSelected));
        Assert.AreEqual("Checked requirements: 2 / 2", vm.DraftSelectionSummary);
        Assert.AreEqual(string.Empty, vm.DraftPublicationPreview);

        vm.ClearDraftRequirementSelectionCommand.Execute(null);

        Assert.IsTrue(vm.DraftRequirements.All(row => !row.IsSelected));
        Assert.AreEqual("Checked requirements: 0 / 2", vm.DraftSelectionSummary);
        _generation.VerifyNoOtherCalls();
        _jama.Verify(j => j.CreateStructuredDraftTestCaseAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(),
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<JamaDraftStep>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void BulkSelection_DisabledDuringBatchOrSingleGeneration(bool batch)
    {
        var vm = Create();
        var notifications = 0;
        vm.SelectAllDraftRequirementsCommand.CanExecuteChanged += (_, _) => notifications++;
        vm.ClearDraftRequirementSelectionCommand.CanExecuteChanged += (_, _) => notifications++;
        if (batch) vm.IsDraftWorkflowBusy = true;
        else vm.IsGeneratingTestCases = true;

        Assert.IsFalse(vm.SelectAllDraftRequirementsCommand.CanExecute(null));
        Assert.IsFalse(vm.ClearDraftRequirementSelectionCommand.CanExecute(null));
        Assert.IsFalse(vm.ExportReviewPackageCommand.CanExecute(null));
        Assert.AreEqual(2, notifications);

        if (batch) vm.IsDraftWorkflowBusy = false;
        else vm.IsGeneratingTestCases = false;

        Assert.IsTrue(vm.SelectAllDraftRequirementsCommand.CanExecute(null));
        Assert.IsTrue(vm.ClearDraftRequirementSelectionCommand.CanExecute(null));
        Assert.IsTrue(vm.ExportReviewPackageCommand.CanExecute(null));
        Assert.AreEqual(4, notifications);
    }

    [TestMethod]
    public void DeliveryTab_IsTopLevelAndUsesBoundCommands()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "TestCaseEditorApp.csproj"))) root = root.Parent;
        Assert.IsNotNull(root);
        var view = XDocument.Load(Path.Combine(root.FullName, "MVVM", "Domains", "Workshop", "Views", "WorkshopDesignerReproView.xaml"));
        XNamespace p = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        var tab = view.Descendants(p + "TabItem").Single(item => (string?)item.Attribute("Header") == "Draft Test Case Delivery");
        Assert.IsFalse(tab.Ancestors(p + "TabItem").Any());
        Assert.IsTrue(tab.Descendants(p + "Button").All(button => button.Attribute("Command") != null));
        Assert.AreEqual("{Binding SelectAllDraftRequirementsCommand}", (string?)tab.Descendants(p + "Button")
            .Single(button => (string?)button.Attribute("Content") == "Select All").Attribute("Command"));
        Assert.AreEqual("{Binding ClearDraftRequirementSelectionCommand}", (string?)tab.Descendants(p + "Button")
            .Single(button => (string?)button.Attribute("Content") == "Clear Selection").Attribute("Command"));
        Assert.AreEqual("{Binding ExportReviewPackageCommand}", (string?)tab.Descendants(p + "Button")
            .Single(button => (string?)button.Attribute("Content") == "Export Review Package").Attribute("Command"));
    }

    private WorkshopReproViewModel Create()
    {
        var vm = new WorkshopReproViewModel(_mediator.Object, Mock.Of<IWorkspaceDiagnosticsService>(),
            _fileDialog.Object, Mock.Of<IJamaDocumentParserService>(), _context.Object, _jama.Object,
            _generation.Object, _persistence.Object, Mock.Of<ITestPlanDraftService>());
        vm.LoadDraftRequirementsCommand.Execute(null);
        _jama.VerifyGet(j => j.IsConfigured, Times.Once);
        return vm;
    }

    private WorkshopReproViewModel CreateWithDraft()
    {
        _requirement.GeneratedTestCases.Add(Generated().ToWorkspaceTestCase());
        var vm = Create();
        vm.DraftRequirements.Single().IsSelected = true;
        return vm;
    }

    private async Task Preview(WorkshopReproViewModel vm)
    {
        await vm.LoadDraftDestinationsCommand.ExecuteAsync(null);
        vm.SelectedDraftItemType = vm.DraftItemTypes.Single();
        vm.SelectedDraftContainer = vm.DraftContainers.Single();
        vm.SelectedDraftRelationshipType = vm.DraftRelationshipTypes.Single();
        vm.PreviewDraftPublicationCommand.Execute(null);
        Assert.IsFalse(string.IsNullOrEmpty(vm.DraftPublicationPreview), vm.DraftWorkflowStatus);
    }

    private Workspace Load() => JsonSerializer.Deserialize<Workspace>(File.ReadAllText(_path))!;
    private static LLMTestCase Generated() => new()
    {
        Id = "TC-1", Title = "Verify warning", Description = "Display a warning",
        CoveredRequirementIds = ["DEMO-REQ-1"],
        Steps = [new() { StepNumber = 1, Action = "Inject fault", ExpectedResult = "Warning" }]
    };
}
