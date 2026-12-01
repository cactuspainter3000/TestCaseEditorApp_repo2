using System.Collections.ObjectModel;

namespace TestCaseEditorApp.MVVM.Models;

public sealed record TestPlanSourceCase(string Key, string RequirementKey, string RequirementName,
    string RequirementDescription, string CaseId, string CaseApiId, string Name, string Content, IReadOnlyList<TestPlanSourceStep> Steps);
public sealed record TestPlanSourceStep(int Number, string Action, string ExpectedResult, string Notes);

public sealed class LocalTestPlanDraft
{
    public DateTime CreatedUtc { get; set; }
    public DateTime? ReviewedUtc { get; set; }
    public List<TestPlanSourceCase> Sources { get; set; } = [];
    public ObservableCollection<LocalTestPlan> Plans { get; set; } = [];
    public ObservableCollection<LocalTestGroup> Groups { get; set; } = [];
    public ObservableCollection<LocalTestPlanAssignment> Assignments { get; set; } = [];
}

public sealed class LocalTestPlan
{
    public string Key { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Objective { get; set; } = string.Empty;
    public string Prerequisites { get; set; } = string.Empty;
}

public sealed class LocalTestGroup
{
    public string Key { get; set; } = string.Empty;
    public string PlanKey { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Rationale { get; set; } = string.Empty;
}

public sealed class LocalTestPlanAssignment
{
    public string CaseKey { get; set; } = string.Empty;
    public string? GroupKey { get; set; }
    public string ExclusionReason { get; set; } = string.Empty;
}
