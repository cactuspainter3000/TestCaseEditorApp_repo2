using System.Collections.ObjectModel;
using System.IO;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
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
public class WorkshopEngineeringReviewTests
{
    private readonly Mock<IRequirementsMediator> _mediator = new();
    private readonly Mock<IWorkspaceContext> _context = new();
    private readonly Mock<IPersistenceService> _persistence = new();
    private readonly Mock<IJamaConnectService> _jama = new(MockBehavior.Strict);
    private readonly Mock<ITestCaseGenerationService> _generation = new(MockBehavior.Strict);
    private readonly Mock<ITestPlanDraftService> _planning = new(MockBehavior.Strict);
    private readonly Requirement _requirement = new()
    {
        Item = "R1", Name = "Configuration identity", Description = "The test system shall record the configuration identifier.",
        ClarifyingQuestions = [new() { Text = "Which configuration?", Answer = "A" }]
    };
    private readonly ObservableCollection<Requirement> _requirements = [];
    private readonly Workspace _workspace = new() { Name = "Keep project metadata" };
    private string _path = string.Empty;

    [TestInitialize]
    public void Initialize()
    {
        _path = Path.GetTempFileName();
        _requirements.Add(_requirement);
        _workspace.Requirements = _requirements.ToList();
        File.WriteAllText(_path, JsonSerializer.Serialize(_workspace));
        _mediator.SetupGet(service => service.Requirements).Returns(_requirements);
        _mediator.SetupGet(service => service.CurrentRequirement).Returns(_requirement);
        _context.SetupGet(service => service.CurrentWorkspace).Returns(_workspace);
        _context.SetupGet(service => service.CurrentWorkspaceInfo).Returns(new WorkspaceInfo { Path = _path });
        _persistence.Setup(service => service.Save(_path, It.IsAny<Workspace>()))
            .Callback<string, Workspace>((path, workspace) =>
            {
                File.WriteAllText(path, JsonSerializer.Serialize(workspace));
                _context.SetupGet(service => service.CurrentWorkspace)
                    .Returns(JsonSerializer.Deserialize<Workspace>(File.ReadAllText(path)));
            });
    }

    [TestCleanup]
    public void Cleanup()
    {
        File.Delete(_path);
        _jama.VerifyNoOtherCalls();
        _generation.VerifyNoOtherCalls();
        _planning.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void Editor_IsolatesEditsAndPersistsThemWithoutLosingCurrentCasesOrProjectMetadata()
    {
        var before = File.ReadAllText(_path);
        var vm = CreateLoaded();
        vm.EngineeringReviewDraft!.Intent = "Record configuration identity";
        Assert.IsNull(_requirement.EngineeringReview);
        Assert.AreEqual(before, File.ReadAllText(_path));
        _requirement.GeneratedTestCases.Add(new() { Id = "TC1", Name = "Case added after editor load" });

        vm.SaveEngineeringReviewDraftCommand.Execute(null);

        Assert.IsFalse(vm.HasUnsavedEngineeringReview);
        Assert.AreEqual("Record configuration identity", Saved().Requirements.Single().EngineeringReview!.Intent);
        Assert.AreEqual("TC1", Saved().Requirements.Single().GeneratedTestCases.Single().Id);
        Assert.AreEqual("Keep project metadata", Saved().Name);
        vm.EngineeringReviewDraft.Intent = "Unsaved change";
        Assert.AreEqual("Record configuration identity", _requirement.EngineeringReview!.Intent);
        vm.DiscardEngineeringReviewEditsCommand.Execute(null);
        vm.LoadEngineeringReviewCommand.Execute(null);
        Assert.AreEqual("Record configuration identity", vm.EngineeringReviewDraft!.Intent);
        Assert.AreEqual("Record configuration identity", ProjectWorkspaceSave.Prepare(_path, _requirements)
            .Requirements.Single().EngineeringReview!.Intent);
    }

    [TestMethod]
    public void Editor_RequiresExplicitEvaluationAndHumanConfirmationAndInvalidatesReviewWhenEdited()
    {
        var vm = CreateLoaded();
        SetReviewSummary(vm);
        vm.CompleteEngineeringEvaluationCommand.Execute(null);
        Assert.IsNotNull(_requirement.EngineeringReview!.EvaluatedUtc);
        Assert.IsNull(_requirement.EngineeringReview.EngineerReviewedUtc);
        vm.SaveEngineerReviewedRequirementCommand.Execute(null);
        StringAssert.Contains(vm.EngineeringReviewStatus, "Explicitly confirm");
        Assert.IsNull(Saved().Requirements.Single().EngineeringReview!.EngineerReviewedUtc);

        vm.IsEngineeringReviewConfirmed = true;
        vm.SaveEngineerReviewedRequirementCommand.Execute(null);

        Assert.IsNotNull(Saved().Requirements.Single().EngineeringReview!.EngineerReviewedUtc);
        StringAssert.Contains(vm.EngineeringReviewStateText, "EngineerReviewed");
        vm.IsEngineeringReviewConfirmed = true;
        vm.EngineeringReviewDraft!.DispositionRationale = "Changed rationale requiring another review";
        Assert.IsFalse(vm.IsEngineeringReviewConfirmed);
        StringAssert.Contains(vm.EngineeringReviewStateText, "AwaitingEngineerReview");
        Assert.IsTrue(vm.HasUnsavedEngineeringReview);
    }

    [TestMethod]
    public void Editor_ReviewedSaveFailureKeepsEditorAndPersistedReviewUnapproved()
    {
        var vm = CreateLoaded();
        SetReviewSummary(vm);
        vm.CompleteEngineeringEvaluationCommand.Execute(null);
        var before = File.ReadAllText(_path);
        _persistence.Setup(service => service.Save(_path, It.IsAny<Workspace>())).Throws(new IOException("Disk unavailable"));
        vm.IsEngineeringReviewConfirmed = true;

        vm.SaveEngineerReviewedRequirementCommand.Execute(null);

        Assert.AreEqual(before, File.ReadAllText(_path));
        Assert.IsNull(_requirement.EngineeringReview!.EngineerReviewedUtc);
        Assert.IsNull(vm.EngineeringReviewDraft!.EngineerReviewedUtc);
        StringAssert.Contains(vm.EngineeringReviewStatus, "Disk unavailable");
    }

    [TestMethod]
    public void Editor_StaleSourceBlocksSavingUntilExplicitReopenWhichPreservesFindings()
    {
        var vm = CreateLoaded();
        vm.AddEngineeringFindingCommand.Execute(null);
        vm.SelectedEngineeringFinding!.Description = "Resolve source detail";
        vm.SelectedEngineeringFinding.Area = RequirementReviewArea.SourceSupport;
        vm.SaveEngineeringReviewDraftCommand.Execute(null);
        var findingId = vm.EngineeringReviewDraft!.Findings.Single().Id;
        var before = File.ReadAllText(_path);
        var loadedText = vm.EngineeringReviewRequirementText;
        _requirement.Description += " Updated requirement.";
        Assert.AreEqual(loadedText, vm.EngineeringReviewRequirementText);
        StringAssert.Contains(vm.EngineeringReviewStateText, "Stale");

        vm.SaveEngineeringReviewDraftCommand.Execute(null);

        StringAssert.Contains(vm.EngineeringReviewStatus, "Reopen Against Current Source");
        Assert.AreEqual(before, File.ReadAllText(_path));
        vm.ReopenEngineeringReviewCommand.Execute(null);
        Assert.AreEqual(_requirement.Description, vm.EngineeringReviewRequirementText);
        Assert.AreEqual(findingId, vm.EngineeringReviewDraft.Findings.Single().Id);
        Assert.IsNull(vm.EngineeringReviewDraft.EvaluatedUtc);
        vm.SaveEngineeringReviewDraftCommand.Execute(null);
        Assert.AreEqual(_requirement.Description, Saved().Requirements.Single().Description);
        StringAssert.Contains(vm.EngineeringReviewStateText, "InProgress");
    }

    [DataTestMethod]
    [DataRow("project")]
    [DataRow("selection")]
    [DataRow("external-review")]
    public void Editor_GuardsProjectSelectionAndConcurrentReviewChanges(string change)
    {
        var vm = CreateLoaded();
        var before = File.ReadAllText(_path);
        switch (change)
        {
            case "project":
                _context.SetupGet(service => service.CurrentWorkspaceInfo).Returns(new WorkspaceInfo { Path = _path + ".other" });
                break;
            case "selection":
                var other = new Requirement { Item = "R2" };
                _requirements.Add(other);
                vm.CurrentRequirement = other;
                break;
            case "external-review":
                RequirementEngineeringReviewService.Start(_requirement);
                break;
        }

        vm.SaveEngineeringReviewDraftCommand.Execute(null);

        StringAssert.Contains(vm.EngineeringReviewStatus, "changed");
        Assert.AreEqual(before, File.ReadAllText(_path));
        _persistence.Verify(service => service.Save(It.IsAny<string>(), It.IsAny<Workspace>()), Times.Never);
    }

    [TestMethod]
    public void Editor_LoadDoesNotDiscardDirtyEditsAndExplicitDiscardLeavesOriginalUntouched()
    {
        var vm = CreateLoaded();
        vm.EngineeringReviewDraft!.Intent = "Unsaved intent";
        var reviewId = vm.EngineeringReviewDraft.Id;

        vm.LoadEngineeringReviewCommand.Execute(null);

        StringAssert.Contains(vm.EngineeringReviewStatus, "explicitly discard");
        Assert.AreEqual(reviewId, vm.EngineeringReviewDraft.Id);
        Assert.AreEqual("Unsaved intent", vm.EngineeringReviewDraft.Intent);
        vm.DiscardEngineeringReviewEditsCommand.Execute(null);
        Assert.IsNull(vm.EngineeringReviewDraft);
        Assert.AreEqual("Load a requirement to see its text here.", vm.EngineeringReviewRequirementText);
        Assert.IsNull(_requirement.EngineeringReview);
        Assert.IsNull(Saved().Requirements.Single().EngineeringReview);
    }

    [TestMethod]
    public void Editor_LinksExistingRecordsAndRemovesInboundReferencesWhenDeletingEvidenceOrDecisions()
    {
        var vm = CreateLoaded();
        vm.AddEngineeringEvidenceCommand.Execute(null);
        vm.SelectedEngineeringEvidence!.Reference = "Approved specification";
        var evidenceId = vm.SelectedEngineeringEvidence.Id;
        vm.AddEngineeringDecisionCommand.Execute(null);
        vm.SelectedEngineeringDecision!.Description = "Confirm configuration scope";
        vm.DecisionEvidenceLinks.Single().IsSelected = true;
        vm.AddEngineeringFindingCommand.Execute(null);
        vm.SelectedEngineeringFinding!.Description = "Missing scope";
        vm.SelectedEngineeringFinding.Area = RequirementReviewArea.Scope;
        vm.FindingEvidenceLinks.Single().IsSelected = true;
        vm.FindingDecisionLinks.Single().IsSelected = true;
        vm.FindingQuestionLinks.Single().IsSelected = true;
        Assert.AreEqual(evidenceId, vm.SelectedEngineeringFinding.EvidenceIds.Single());
        Assert.AreEqual(evidenceId, vm.SelectedEngineeringDecision.EvidenceIds.Single());

        vm.RemoveEngineeringEvidenceCommand.Execute(null);
        vm.RemoveEngineeringDecisionCommand.Execute(null);

        Assert.AreEqual(0, vm.SelectedEngineeringFinding.EvidenceIds.Count);
        Assert.AreEqual(0, vm.SelectedEngineeringFinding.DecisionIds.Count);
        vm.SaveEngineeringReviewDraftCommand.Execute(null);
        var saved = Saved().Requirements.Single();
        RequirementEngineeringReviewService.Validate(saved);
        Assert.AreEqual(_requirement.ClarifyingQuestions.Single().Id, saved.EngineeringReview!.Findings.Single().QuestionIds.Single());
    }

    [TestMethod]
    public void ReviewTab_BindsActualEditableControlsAndSaveCommand()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var vm = CreateLoaded();
                var root = new DirectoryInfo(AppContext.BaseDirectory);
                while (root != null && !File.Exists(Path.Combine(root.FullName, "TestCaseEditorApp.csproj"))) root = root.Parent;
                Assert.IsNotNull(root);
                var view = XDocument.Load(Path.Combine(root.FullName, "MVVM", "Domains", "Workshop", "Views", "WorkshopDesignerReproView.xaml"));
                XNamespace p = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
                XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
                var tab = view.Descendants(p + "TabItem").Single(item => (string?)item.Attribute("Header") == "Engineering Review");
                Assert.IsFalse(tab.Ancestors(p + "TabItem").Any());
                var controlXml = new XElement(p + "UserControl", new XAttribute(XNamespace.Xmlns + "x", x),
                    new XElement(p + "UserControl.Resources", new XElement(p + "ResourceDictionary",
                        new XAttribute("Source", "/TestCaseEditorApp;component/Resources/DesignSystem.xaml"))),
                    new XElement(p + "TabControl", new XElement(tab)));
                var control = (UserControl)XamlReader.Parse(controlXml.ToString());
                control.DataContext = vm;
                Render(control);
                var requirementText = VisualDescendants<TextBox>(control).Single(text =>
                    text.GetBindingExpression(TextBox.TextProperty)?.ParentBinding.Path.Path == "EngineeringReviewRequirementText");
                Assert.IsTrue(requirementText.IsReadOnly);
                Assert.AreEqual(_requirement.Description, requirementText.Text);
                var surface = VisualDescendants<ScrollViewer>(control).Single(scroll => scroll.Name == "EngineeringReviewSummarySurface");
                var heading = VisualDescendants<TextBlock>(surface).Single(text => text.Name == "EngineeringReviewSummaryHeading");
                var bitmap = new RenderTargetBitmap((int)Math.Ceiling(surface.ActualWidth),
                    (int)Math.Ceiling(surface.ActualHeight), 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(surface);
                var pixel = new byte[4];
                bitmap.CopyPixels(new Int32Rect(2, 2, 1, 1), pixel, 4, 0);
                Assert.AreEqual((byte)255, pixel[3], "The review form must paint an opaque background.");
                var background = Color.FromRgb(pixel[2], pixel[1], pixel[0]);
                Assert.IsTrue(ContrastRatio(((SolidColorBrush)heading.Foreground).Color, background) >= 4.5,
                    "Review guidance must be readable against the actual rendered form background.");
                var intent = VisualDescendants<TextBox>(control).Single(text =>
                    text.GetBindingExpression(TextBox.TextProperty)?.ParentBinding.Path.Path == "EngineeringReviewDraft.Intent");
                intent.SetCurrentValue(TextBox.TextProperty, "Intent entered through the review editor");
                intent.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
                Assert.AreEqual("Intent entered through the review editor", vm.EngineeringReviewDraft!.Intent);
                var save = VisualDescendants<Button>(control).Single(button => Equals(button.Content, "Save Draft"));
                Assert.AreSame(vm.SaveEngineeringReviewDraftCommand, save.Command);
                save.Command.Execute(null);
                Assert.AreEqual(vm.EngineeringReviewDraft.Intent, Saved().Requirements.Single().EngineeringReview!.Intent);

                var editorTabs = VisualDescendants<TabControl>(control).Single(tabs =>
                    tabs.Items.OfType<TabItem>().Any(item => Equals(item.Header, "Findings")));
                editorTabs.SelectedIndex = 1;
                vm.AddEngineeringFindingCommand.Execute(null);
                Render(control);
                var area = VisualDescendants<ComboBox>(control).Single(combo =>
                    combo.GetBindingExpression(Selector.SelectedItemProperty)?.ParentBinding.Path.Path == "Area");
                area.SetCurrentValue(Selector.SelectedItemProperty, RequirementReviewArea.SourceSupport);
                area.GetBindingExpression(Selector.SelectedItemProperty)!.UpdateSource();
                Assert.AreEqual(RequirementReviewArea.SourceSupport, vm.SelectedEngineeringFinding!.Area);
            }
            catch (Exception ex) { failure = ex; }
            finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(30)), "Review editor UI check did not complete.");
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private static void Render(FrameworkElement element)
    {
        element.Measure(new Size(1400, 1000));
        element.Arrange(new Rect(0, 0, 1400, 1000));
        element.UpdateLayout();
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
    }

    private static double ContrastRatio(Color first, Color second)
    {
        static double Linear(byte channel)
        {
            var value = channel / 255.0;
            return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }
        static double Luminance(Color color) => 0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);
        var firstLuminance = Luminance(first);
        var secondLuminance = Luminance(second);
        return (Math.Max(firstLuminance, secondLuminance) + 0.05) / (Math.Min(firstLuminance, secondLuminance) + 0.05);
    }

    private static IEnumerable<T> VisualDescendants<T>(DependencyObject parent) where T : DependencyObject
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            var child = VisualTreeHelper.GetChild(parent, index);
            if (child is T match) yield return match;
            foreach (var descendant in VisualDescendants<T>(child)) yield return descendant;
        }
    }

    private WorkshopReproViewModel CreateLoaded()
    {
        var vm = new WorkshopReproViewModel(_mediator.Object, Mock.Of<IWorkspaceDiagnosticsService>(),
            Mock.Of<IFileDialogService>(), Mock.Of<IJamaDocumentParserService>(), _context.Object, _jama.Object,
            _generation.Object, _persistence.Object, _planning.Object);
        vm.LoadEngineeringReviewCommand.Execute(null);
        Assert.IsNotNull(vm.EngineeringReviewDraft, vm.EngineeringReviewStatus);
        return vm;
    }

    private static void SetReviewSummary(WorkshopReproViewModel vm)
    {
        vm.EngineeringReviewDraft!.Intent = "Record configuration identity";
        vm.EngineeringReviewDraft.Category = RequirementReviewCategory.Capability;
        vm.EngineeringReviewDraft.Disposition = RequirementReviewDisposition.Retain;
        vm.EngineeringReviewDraft.DispositionRationale = "Supported by the approved scope";
        vm.EngineeringReviewDraft.VerificationApproach = "Inspect the result record";
        vm.EngineeringReviewAreaSelections.Single(area => area.Area == RequirementReviewArea.Clarity).IsSelected = true;
    }

    private Workspace Saved() => JsonSerializer.Deserialize<Workspace>(File.ReadAllText(_path))!;
}
