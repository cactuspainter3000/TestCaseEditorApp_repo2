using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using System.Xml.Linq;
using Moq;
using TestCaseEditorApp.MVVM.Domains.NewProject.Mediators;
using TestCaseEditorApp.MVVM.Domains.Requirements.Mediators;
using TestCaseEditorApp.MVVM.Domains.TestCaseCreation.Services;
using TestCaseEditorApp.MVVM.Domains.Workshop.ViewModels;
using TestCaseEditorApp.MVVM.Models;
using TestCaseEditorApp.Services;

namespace TestCaseEditorApp.Tests;

[TestClass]
public class WorkshopTestPlanningTests
{
    private readonly Mock<IRequirementsMediator> _mediator = new();
    private readonly Mock<IWorkspaceContext> _context = new();
    private readonly Mock<ITestPlanDraftService> _planning = new();
    private readonly Mock<IPersistenceService> _persistence = new();
    private readonly Mock<IJamaConnectService> _jama = new(MockBehavior.Strict);
    private readonly Workspace _workspace = new() { JamaProjectId = 9, AnythingLLMWorkspaceSlug = "approved", Name = "Preserve project metadata" };
    private readonly ObservableCollection<Requirement> _requirements =
    [
        new() { Item = "R1", Name = "Warning", GeneratedTestCases = [new() { Id = "TC-1", Name = "Show warning", TestCaseText = "Inject fault" }] },
        new() { Item = "R2", Name = "Recovery", GeneratedTestCases = [new() { Id = "TC-1", Name = "Clear warning", TestCaseText = "Clear fault" }] }
    ];
    private string _path = string.Empty;

    [TestInitialize]
    public void Initialize()
    {
        _path = Path.GetTempFileName();
        _workspace.Requirements = _requirements.ToList();
        File.WriteAllText(_path, JsonSerializer.Serialize(_workspace));
        _mediator.SetupGet(mediator => mediator.Requirements).Returns(_requirements);
        _context.SetupGet(context => context.CurrentWorkspace).Returns(_workspace);
        _context.SetupGet(context => context.CurrentWorkspaceInfo).Returns(new WorkspaceInfo { Path = _path });
        _jama.SetupGet(service => service.IsConfigured).Returns(false);
        _persistence.Setup(service => service.Save(_path, It.IsAny<Workspace>()))
            .Callback<string, Workspace>((path, workspace) => File.WriteAllText(path, JsonSerializer.Serialize(workspace)));
        _planning.Setup(service => service.GenerateAsync("approved", It.IsAny<IReadOnlyList<TestPlanSourceCase>>(),
            It.IsAny<Action<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string _, IReadOnlyList<TestPlanSourceCase> sources, Action<string> _, CancellationToken _) =>
                TestPlanDraftServiceTests.Draft(sources));
    }

    [TestCleanup]
    public void Cleanup() => File.Delete(_path);

    [TestMethod]
    public async Task Planning_PersistsCompositeCaseReferencesAndReviewedEditsAcrossReloadAndOrdinarySave()
    {
        var vm = CreateWithScope();
        await vm.GenerateLocalTestPlanDraftCommand.ExecuteAsync(null);

        Assert.IsNull(Saved().LocalTestPlanDraft!.ReviewedUtc);
        Assert.AreEqual(2, vm.LocalPlanDraft!.Sources.Select(source => source.Key).Distinct().Count());
        Assert.AreEqual(1, vm.LocalPlanDraft.Sources.Select(source => source.CaseId).Distinct().Count());
        vm.LocalPlanDraft.Plans[0].Name = "Reviewed warning campaign";
        vm.SelectedLocalAssignment = vm.LocalPlanDraft.Assignments[1];
        vm.MoveLocalAssignmentUpCommand.Execute(null);
        vm.SaveReviewedTestPlanDraftCommand.Execute(null);

        var restored = Create();
        restored.LoadSavedTestPlanDraftCommand.Execute(null);
        Assert.AreEqual("Reviewed warning campaign", restored.LocalPlanDraft!.Plans[0].Name);
        Assert.IsNotNull(restored.LocalPlanDraft.ReviewedUtc);
        Assert.AreEqual("C2", restored.LocalPlanDraft.Assignments[0].CaseKey);
        var ordinarySave = ProjectWorkspaceSave.Prepare(_path, _requirements);
        Assert.AreEqual("Reviewed warning campaign", ordinarySave.LocalTestPlanDraft!.Plans[0].Name);
        Assert.AreEqual("Preserve project metadata", ordinarySave.Name);
        Assert.AreEqual(9, ordinarySave.JamaProjectId);
        Assert.AreEqual("Inject fault", _requirements[0].GeneratedTestCases[0].TestCaseText);
        _jama.VerifyNoOtherCalls();
    }

    [TestMethod]
    public async Task Planning_RequiresExplicitScopeCompletionAndCasesForEveryRequirement()
    {
        var vm = CreateWithScope();
        vm.IsPlanningScopeConfirmed = false;
        await vm.GenerateLocalTestPlanDraftCommand.ExecuteAsync(null);
        StringAssert.Contains(vm.TestPlanningStatus, "Confirm");
        _planning.Verify(service => service.GenerateAsync(It.IsAny<string>(), It.IsAny<IReadOnlyList<TestPlanSourceCase>>(),
            It.IsAny<Action<string>>(), It.IsAny<CancellationToken>()), Times.Never);
        _requirements[1].GeneratedTestCases.Clear();
        vm.LoadPlanningScopeCommand.Execute(null);
        StringAssert.Contains(vm.TestPlanningStatus, "at least one generated case");
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Planning_RejectsSourceChangesOrProjectSwitchWhileAwaitingAi(bool switchProject)
    {
        var vm = CreateWithScope();
        _planning.Setup(service => service.GenerateAsync(It.IsAny<string>(), It.IsAny<IReadOnlyList<TestPlanSourceCase>>(),
            It.IsAny<Action<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string _, IReadOnlyList<TestPlanSourceCase> sources, Action<string> _, CancellationToken _) =>
            {
                if (switchProject) _context.SetupGet(context => context.CurrentWorkspaceInfo).Returns(new WorkspaceInfo { Path = _path + ".other" });
                else _requirements[0].GeneratedTestCases[0].Steps.Add(new() { StepAction = "Changed" });
                return TestPlanDraftServiceTests.Draft(sources);
            });

        await vm.GenerateLocalTestPlanDraftCommand.ExecuteAsync(null);

        Assert.IsNull(Saved().LocalTestPlanDraft);
        StringAssert.Contains(vm.TestPlanningStatus, "changed");
        _persistence.Verify(service => service.Save(It.IsAny<string>(), It.IsAny<Workspace>()), Times.Never);
        _jama.VerifyNoOtherCalls();
    }

    [TestMethod]
    public async Task Planning_CancelAndInvalidEditsKeepPreviousSavedDraft()
    {
        var vm = CreateWithScope();
        await vm.GenerateLocalTestPlanDraftCommand.ExecuteAsync(null);
        var before = File.ReadAllText(_path);
        vm.LocalPlanDraft!.Assignments.RemoveAt(0);
        vm.SaveReviewedTestPlanDraftCommand.Execute(null);
        Assert.AreEqual(before, File.ReadAllText(_path));
        StringAssert.Contains(vm.TestPlanningStatus, "explicit exclusion");
        _planning.Setup(service => service.GenerateAsync(It.IsAny<string>(), It.IsAny<IReadOnlyList<TestPlanSourceCase>>(),
            It.IsAny<Action<string>>(), It.IsAny<CancellationToken>()))
            .Returns(async (string _, IReadOnlyList<TestPlanSourceCase> _, Action<string> _, CancellationToken ct) =>
            {
                await Task.Delay(Timeout.Infinite, ct);
                throw new InvalidOperationException("Unreachable");
            });

        var generation = vm.GenerateLocalTestPlanDraftCommand.ExecuteAsync(null);
        vm.GenerateLocalTestPlanDraftCancelCommand.Execute(null);
        await generation;

        Assert.AreEqual(before, File.ReadAllText(_path));
        StringAssert.Contains(vm.TestPlanningStatus, "canceled");
        Assert.IsFalse(vm.IsDraftWorkflowBusy);
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Planning_RecoveryExhaustionKeepsPreviousSavedDraft(bool invalidResponse)
    {
        _requirements[0].GeneratedTestCases.Add(new() { Id = "TC-2", Name = "Additional warning case" });
        _requirements[1].GeneratedTestCases.Add(new() { Id = "TC-2", Name = "Additional recovery case" });
        var vm = CreateWithScope();
        await vm.GenerateLocalTestPlanDraftCommand.ExecuteAsync(null);
        var before = File.ReadAllText(_path);
        var llm = new Mock<IAnythingLLMService>();
        llm.SetupSequence(service => service.SendChatMessageAsync("approved", It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("""{"plans":[{"name":"Functional","objective":"Verify behavior","prerequisites":"Review setup","groups":[{"name":"Warnings","rationale":"Shared behavior","caseKeys":["C1"]}]}]}""")
            .ReturnsAsync("""{"plans":[{"planKey":"P1","groups":[{"groupKey":"G1","caseKeys":["C2"]}]}]}""")
            .ReturnsAsync(invalidResponse
                ? """{"plans":[{"planKey":"P1","groups":[{"groupKey":"G1","caseKeys":["C3","C3"]}]}]}"""
                : """{"plans":[{"planKey":"P1","groups":[{"groupKey":"G1","caseKeys":["C3"]}]}]}""");
        var planning = new TestPlanDraftService(llm.Object);
        _planning.Setup(service => service.GenerateAsync("approved", It.IsAny<IReadOnlyList<TestPlanSourceCase>>(),
            It.IsAny<Action<string>>(), It.IsAny<CancellationToken>()))
            .Returns((string slug, IReadOnlyList<TestPlanSourceCase> sources, Action<string> progress, CancellationToken ct) =>
                planning.GenerateAsync(slug, sources, progress, ct));

        await vm.GenerateLocalTestPlanDraftCommand.ExecuteAsync(null);

        Assert.AreEqual(before, File.ReadAllText(_path));
        StringAssert.Contains(vm.TestPlanningStatus, invalidResponse ? "AI repeated case key C3" : "Missing case keys: C4.");
        if (invalidResponse) StringAssert.Contains(vm.TestPlanningStatus, "Requested case keys: C3, C4.");
        Assert.IsFalse(vm.IsDraftWorkflowBusy);
        llm.Verify(service => service.SendChatMessageAsync("approved", It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Exactly(3));
        _jama.VerifyNoOtherCalls();
    }

    [TestMethod]
    public async Task Planning_SourceChangesAfterReloadPreventReviewedSave()
    {
        var vm = CreateWithScope();
        await vm.GenerateLocalTestPlanDraftCommand.ExecuteAsync(null);
        var before = File.ReadAllText(_path);
        var restored = Create();
        restored.LoadSavedTestPlanDraftCommand.Execute(null);
        _requirements[0].GeneratedTestCases.Add(new() { Id = "TC-2", Name = "New case" });

        restored.SaveReviewedTestPlanDraftCommand.Execute(null);

        Assert.AreEqual(before, File.ReadAllText(_path));
        StringAssert.Contains(restored.TestPlanningStatus, "Source requirements or cases changed");
    }

    [TestMethod]
    public async Task Planning_SaveFailureDoesNotMarkDraftReviewedOrReplaceSavedProposal()
    {
        var vm = CreateWithScope();
        await vm.GenerateLocalTestPlanDraftCommand.ExecuteAsync(null);
        var before = File.ReadAllText(_path);
        _persistence.Setup(service => service.Save(_path, It.IsAny<Workspace>())).Throws(new IOException("Disk unavailable"));

        vm.SaveReviewedTestPlanDraftCommand.Execute(null);

        StringAssert.Contains(vm.TestPlanningStatus, "Disk unavailable");
        Assert.IsNull(vm.LocalPlanDraft!.ReviewedUtc);
        Assert.AreEqual(before, File.ReadAllText(_path));
    }

    [TestMethod]
    public void PlanningTab_IsTopLevelWithBoundEditingAndCancellationCommands()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "TestCaseEditorApp.csproj"))) root = root.Parent;
        Assert.IsNotNull(root);
        var view = XDocument.Load(Path.Combine(root.FullName, "MVVM", "Domains", "Workshop", "Views", "WorkshopDesignerReproView.xaml"));
        XNamespace p = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        var tab = view.Descendants(p + "TabItem").Single(item => (string?)item.Attribute("Header") == "Local Test Planning");
        Assert.IsFalse(tab.Ancestors(p + "TabItem").Any());
        Assert.IsTrue(tab.Descendants(p + "Button").All(button => button.Attribute("Command") != null));
        Assert.IsTrue(tab.Descendants(p + "Button").Any(button => (string?)button.Attribute("Command") == "{Binding GenerateLocalTestPlanDraftCancelCommand}"));
    }

    private Workspace Saved() => JsonSerializer.Deserialize<Workspace>(File.ReadAllText(_path))!;

    private WorkshopReproViewModel Create() => new(_mediator.Object, Mock.Of<IWorkspaceDiagnosticsService>(),
        Mock.Of<IFileDialogService>(), Mock.Of<IJamaDocumentParserService>(), _context.Object, _jama.Object,
        Mock.Of<ITestCaseGenerationService>(), _persistence.Object, _planning.Object);

    private WorkshopReproViewModel CreateWithScope()
    {
        var vm = Create();
        vm.LoadDraftRequirementsCommand.Execute(null);
        _jama.VerifyGet(service => service.IsConfigured, Times.Once);
        vm.SelectAllDraftRequirementsCommand.Execute(null);
        vm.LoadPlanningScopeCommand.Execute(null);
        vm.IsPlanningScopeConfirmed = true;
        return vm;
    }
}
