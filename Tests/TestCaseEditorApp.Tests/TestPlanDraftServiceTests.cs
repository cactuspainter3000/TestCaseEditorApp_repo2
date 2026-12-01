using System.IO;
using System.Text.Json;
using Moq;
using TestCaseEditorApp.MVVM.Models;
using TestCaseEditorApp.Services;

namespace TestCaseEditorApp.Tests;

[TestClass]
public class TestPlanDraftServiceTests
{
    [DataTestMethod]
    [DataRow(50, 0, 5)]
    [DataRow(5, 6000, 3)]
    public async Task Generation_BatchesEveryCaseWithinBudgetAndReusesCatalogWithoutChangingSources(int count, int contentLength, int expectedRequests)
    {
        var prompts = new List<string>();
        var llm = new Mock<IAnythingLLMService>();
        llm.Setup(service => service.SendChatMessageAsync("approved-workspace", It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string _, string prompt, CancellationToken _) =>
            {
                prompts.Add(prompt);
                using var cases = JsonDocument.Parse(prompt.Split("Cases in this batch:\n")[1]);
                var keys = cases.RootElement.EnumerateArray().Select(source => source.GetProperty("Key").GetString()!).ToArray();
                return prompts.Count == 1 ? Proposal(keys) : JsonSerializer.Serialize(new
                {
                    plans = new[] { new { planKey = "P1", groups = new[] { new { groupKey = "G1", caseKeys = keys } } } }
                });
            });
        var sources = Enumerable.Range(1, count).Select(number => Source($"C{number}") with
            { Content = new string('x', contentLength) }).ToList();
        var before = JsonSerializer.Serialize(sources);

        var draft = await new TestPlanDraftService(llm.Object).GenerateAsync("approved-workspace", sources, _ => { }, default);

        Assert.AreEqual(expectedRequests, prompts.Count);
        Assert.IsTrue(prompts.All(prompt => prompt.Length <= TestPlanDraftService.MaxPromptCharacters));
        Assert.AreEqual(1, draft.Plans.Count);
        Assert.AreEqual(1, draft.Groups.Count);
        CollectionAssert.AreEquivalent(sources.Select(source => source.Key).ToArray(), draft.Assignments.Select(assignment => assignment.CaseKey).ToArray());
        Assert.AreEqual(before, JsonSerializer.Serialize(sources));
        Assert.IsNull(draft.ReviewedUtc);
        StringAssert.Contains(prompts[1], "\"name\":\"Functional\"");
    }

    [DataTestMethod]
    [DataRow("missing")]
    [DataRow("unknown")]
    [DataRow("duplicate")]
    [DataRow("malformed")]
    [DataRow("unknown-plan")]
    [DataRow("unknown-group")]
    public async Task Generation_RejectsInvalidCoverageOrJson(string kind)
    {
        var llm = new Mock<IAnythingLLMService>();
        var response = kind switch
        {
            "missing" => Proposal(["C1"]),
            "unknown" => Proposal(["C1", "C999"]),
            "duplicate" => Proposal(["C1", "C1", "C2"]),
            "unknown-plan" => """{"plans":[{"planKey":"P999","groups":[]}]}""",
            "unknown-group" => """{"plans":[{"name":"New","objective":"Verify","prerequisites":"Review","groups":[{"groupKey":"G999","caseKeys":["C1","C2"]}]}]}""",
            _ => "This is not JSON"
        };
        llm.Setup(service => service.SendChatMessageAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(response);

        try
        {
            await new TestPlanDraftService(llm.Object).GenerateAsync("approved", [Source("C1"), Source("C2")], _ => { }, default);
            Assert.Fail("Invalid planning output was accepted.");
        }
        catch (Exception ex) when (ex is InvalidDataException or JsonException) { }
    }

    [TestMethod]
    public async Task Generation_RejectsOversizeCaseWithoutTruncatingOrSendingIt()
    {
        var llm = new Mock<IAnythingLLMService>();
        var source = Source("C1") with { Content = new string('x', TestPlanDraftService.MaxPromptCharacters) };

        await Assert.ThrowsExceptionAsync<InvalidDataException>(() =>
            new TestPlanDraftService(llm.Object).GenerateAsync("approved", [source], _ => { }, default));

        llm.VerifyNoOtherCalls();
    }

    [TestMethod]
    public async Task Generation_CancellationStopsFurtherBatches()
    {
        using var cts = new CancellationTokenSource();
        var llm = new Mock<IAnythingLLMService>();
        llm.Setup(service => service.SendChatMessageAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                cts.Cancel();
                return Proposal(Enumerable.Range(1, 12).Select(number => $"C{number}").ToArray());
            });

        await Assert.ThrowsExceptionAsync<OperationCanceledException>(() =>
            new TestPlanDraftService(llm.Object).GenerateAsync("approved",
                Enumerable.Range(1, 13).Select(number => Source($"C{number}")).ToList(), _ => { }, cts.Token));

        llm.Verify(service => service.SendChatMessageAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [TestMethod]
    public void Validation_AllowsReuseAcrossPlansButNotWithinPlanAndRequiresExplicitExclusion()
    {
        var draft = Draft([Source("C1"), Source("C2")]);
        draft.Plans.Add(new LocalTestPlan { Key = "P2", Name = "Regression", Objective = "Regression coverage", Prerequisites = "Review setup" });
        draft.Groups.Add(new LocalTestGroup { Key = "G2", PlanKey = "P2", Name = "Regression", Rationale = "Repeat critical behavior" });
        draft.Assignments.Add(new LocalTestPlanAssignment { CaseKey = "C1", GroupKey = "G2" });
        TestPlanDraftService.Validate(draft);

        draft.Groups[1].PlanKey = "P1";
        Assert.ThrowsException<InvalidDataException>(() => TestPlanDraftService.Validate(draft));
        draft.Groups[1].PlanKey = "P2";
        draft.Assignments.Single(assignment => assignment.CaseKey == "C2").GroupKey = null;
        Assert.ThrowsException<InvalidDataException>(() => TestPlanDraftService.Validate(draft));
        draft.Assignments.Single(assignment => assignment.CaseKey == "C2").ExclusionReason = "Outside this campaign";
        TestPlanDraftService.Validate(draft);
        draft.Assignments.Add(new LocalTestPlanAssignment { CaseKey = "C2", GroupKey = "G1" });
        Assert.ThrowsException<InvalidDataException>(() => TestPlanDraftService.Validate(draft));
    }

    internal static TestPlanSourceCase Source(string key) =>
        new(key, "Requirement", "Warning", "Show warning", "TC-1", "", "Verify warning", "Inject fault", []);

    internal static LocalTestPlanDraft Draft(IReadOnlyList<TestPlanSourceCase> sources) => new()
    {
        CreatedUtc = DateTime.UtcNow, Sources = sources.ToList(),
        Plans = [new() { Key = "P1", Name = "Functional", Objective = "Verify behavior", Prerequisites = "Review setup" }],
        Groups = [new() { Key = "G1", PlanKey = "P1", Name = "Warnings", Rationale = "Shared behavior" }],
        Assignments = new(sources.Select(source => new LocalTestPlanAssignment { CaseKey = source.Key, GroupKey = "G1" }))
    };

    private static string Proposal(string[] keys) => JsonSerializer.Serialize(new
    {
        plans = new[]
        {
            new { name = "Functional", objective = "Verify behavior", prerequisites = "Review setup",
                groups = new[] { new { name = "Warnings", rationale = "Shared behavior", caseKeys = keys } } }
        }
    });
}
