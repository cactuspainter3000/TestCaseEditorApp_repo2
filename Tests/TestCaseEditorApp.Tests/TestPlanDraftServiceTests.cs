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
                return prompts.Count == 1 ? Proposal(keys) : ExistingProposal(keys);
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
        foreach (var prompt in prompts)
        {
            using var cases = JsonDocument.Parse(prompt.Split("Cases in this batch:\n")[1]);
            var keys = cases.RootElement.EnumerateArray().Select(source => source.GetProperty("Key").GetString()).ToArray();
            var instructions = prompt.Split("Existing catalog:")[0];
            StringAssert.Contains(instructions, "\"caseKeys\":" + JsonSerializer.Serialize(keys));
            if (!keys.Contains("C1")) Assert.IsFalse(instructions.Contains("\"C1\""));
        }
        Assert.IsFalse(prompts[0].Contains("\"planKey\":\"P1\""));
    }

    [DataTestMethod]
    [DataRow("unknown")]
    [DataRow("duplicate")]
    [DataRow("malformed")]
    [DataRow("unknown-plan")]
    [DataRow("unknown-group")]
    public async Task Generation_RejectsInvalidResponsesAfterBoundedCorrectionAttempts(string kind)
    {
        var llm = new Mock<IAnythingLLMService>();
        var response = kind switch
        {
            "unknown" => Proposal(["C1", "C999"]),
            "duplicate" => Proposal(["C1", "C1", "C2"]),
            "unknown-plan" => """{"plans":[{"planKey":"P999","groups":[]}]}""",
            "unknown-group" => """{"plans":[{"name":"New","objective":"Verify","prerequisites":"Review","groups":[{"groupKey":"G999","caseKeys":["C1","C2"]}]}]}""",
            _ => "This is not JSON"
        };
        llm.Setup(service => service.SendChatMessageAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(response);

        var error = await Assert.ThrowsExceptionAsync<InvalidDataException>(() =>
            new TestPlanDraftService(llm.Object).GenerateAsync("approved", [Source("C1"), Source("C2")], _ => { }, default));

        StringAssert.Contains(error.Message, "after 3 requests");
        StringAssert.Contains(error.Message, "Requested case keys: C1, C2.");
        StringAssert.Contains(error.Message, "No proposal was saved.");
        if (kind == "unknown") StringAssert.Contains(error.Message, "unknown case key \"C999\"");
        if (kind == "duplicate") StringAssert.Contains(error.Message, "repeated case key C1");
        llm.Verify(service => service.SendChatMessageAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Exactly(3));
    }

    [DataTestMethod]
    [DataRow("unknown")]
    [DataRow("duplicate")]
    [DataRow("conflicting-groups")]
    [DataRow("number")]
    public async Task Generation_CorrectsRejectedResponseWithoutLeakingItsCatalogOrAssignments(string kind)
    {
        var invalidResponse = kind switch
        {
            "unknown" => Proposal(["C1", "C999"]),
            "duplicate" => Proposal(["C1", "C1", "C2"]),
            "conflicting-groups" => """{"plans":[{"name":"Functional","objective":"Verify behavior","prerequisites":"Review setup","groups":[{"name":"Warnings","rationale":"Shared behavior","caseKeys":["C1"]},{"name":"Other","rationale":"Different setup","caseKeys":["C1","C2"]}]}]}""",
            _ => """{"plans":[{"name":"Functional","objective":"Verify behavior","prerequisites":"Review setup","groups":[{"name":"Warnings","rationale":"Shared behavior","caseKeys":["C1",7]}]}]}"""
        };
        var expectedError = kind switch
        {
            "unknown" => "unknown case key",
            "number" => "Number case key",
            _ => "repeated case key"
        };
        var prompts = new List<string>();
        var progress = new List<string>();
        var llm = new Mock<IAnythingLLMService>();
        llm.Setup(service => service.SendChatMessageAsync("approved", It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string _, string prompt, CancellationToken _) =>
            {
                prompts.Add(prompt);
                return prompts.Count == 1 ? invalidResponse : Proposal(["C1", "C2"]);
            });
        var sources = new[] { Source("C1"), Source("C2") };
        var before = JsonSerializer.Serialize(sources);

        var draft = await new TestPlanDraftService(llm.Object).GenerateAsync("approved", sources, progress.Add, default);

        Assert.AreEqual(2, prompts.Count);
        StringAssert.Contains(prompts[1], "previous response was rejected in full");
        StringAssert.Contains(prompts[1], expectedError);
        StringAssert.Contains(progress[1], "AI response rejected");
        using var catalog = JsonDocument.Parse(prompts[1].Split("Existing catalog:")[1].Split("\nRequired case keys")[0]);
        Assert.AreEqual(0, catalog.RootElement.GetArrayLength());
        Assert.IsTrue(prompts.All(prompt => prompt.Length <= TestPlanDraftService.MaxPromptCharacters));
        Assert.AreEqual(1, draft.Plans.Count);
        Assert.AreEqual(1, draft.Groups.Count);
        CollectionAssert.AreEqual(new[] { "C1", "C2" }, draft.Assignments.Select(assignment => assignment.CaseKey).ToArray());
        Assert.AreEqual(before, JsonSerializer.Serialize(sources));
        TestPlanDraftService.Validate(draft);
    }

    [TestMethod]
    public async Task Generation_CompletesOnlyMissingCasesThenContinuesNextBatchWithoutDuplicatingAcceptedWork()
    {
        var prompts = new List<string>();
        var progress = new List<string>();
        var llm = new Mock<IAnythingLLMService>();
        llm.Setup(service => service.SendChatMessageAsync("approved", It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string _, string prompt, CancellationToken _) =>
            {
                prompts.Add(prompt);
                return prompts.Count switch
                {
                    1 => Proposal(Enumerable.Range(1, 10).Select(number => $"C{number}").ToArray()),
                    2 => ExistingProposal(["C11"]),
                    3 => ExistingProposal(["C12"]),
                    4 => ExistingProposal(["C13"]),
                    _ => throw new AssertFailedException("Unexpected extra planning request.")
                };
            });
        var sources = Enumerable.Range(1, 13).Select(number => Source($"C{number}")).ToList();

        var draft = await new TestPlanDraftService(llm.Object).GenerateAsync("approved", sources, progress.Add, default);

        Assert.AreEqual(4, prompts.Count);
        var expectedRequests = new[]
        {
            Enumerable.Range(1, 12).Select(number => $"C{number}").ToArray(),
            new[] { "C11", "C12" }, new[] { "C12" }, new[] { "C13" }
        };
        for (var index = 0; index < prompts.Count; index++)
        {
            using var cases = JsonDocument.Parse(prompts[index].Split("Cases in this batch:\n")[1]);
            CollectionAssert.AreEqual(expectedRequests[index],
                cases.RootElement.EnumerateArray().Select(source => source.GetProperty("Key").GetString()!).ToArray());
            Assert.IsTrue(prompts[index].Length <= TestPlanDraftService.MaxPromptCharacters);
        }
        Assert.AreEqual(1, draft.Plans.Count);
        Assert.AreEqual(1, draft.Groups.Count);
        CollectionAssert.AreEqual(sources.Select(source => source.Key).ToArray(),
            draft.Assignments.Select(assignment => assignment.CaseKey).ToArray());
        StringAssert.Contains(prompts[1], "\"groupKey\":\"G1\"");
        StringAssert.Contains(progress[1], "AI omitted 2 case(s)");
        TestPlanDraftService.Validate(draft);
    }

    [TestMethod]
    public async Task Generation_StopsAfterBoundedCompletionRequestsAndReportsMissingKeys()
    {
        var requests = 0;
        var llm = new Mock<IAnythingLLMService>();
        llm.Setup(service => service.SendChatMessageAsync("approved", It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => ++requests == 1 ? Proposal(["C1"]) : ExistingProposal([$"C{requests}"]));

        var error = await Assert.ThrowsExceptionAsync<InvalidDataException>(() =>
            new TestPlanDraftService(llm.Object).GenerateAsync("approved",
                Enumerable.Range(1, 4).Select(number => Source($"C{number}")).ToList(), _ => { }, default));

        Assert.AreEqual(3, requests);
        StringAssert.Contains(error.Message, "Missing case keys: C4.");
        StringAssert.Contains(error.Message, "No proposal was saved.");
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Generation_CorrectsUnknownOrDuplicateCasesDuringCompletionWithoutRepeatingAcceptedCases(bool duplicate)
    {
        var llm = new Mock<IAnythingLLMService>();
        llm.SetupSequence(service => service.SendChatMessageAsync("approved", It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Proposal(["C1"]))
            .ReturnsAsync(ExistingProposal(duplicate ? ["C2", "C2"] : ["C1", "C2"]))
            .ReturnsAsync(ExistingProposal(["C2"]));

        var draft = await new TestPlanDraftService(llm.Object).GenerateAsync("approved", [Source("C1"), Source("C2")], _ => { }, default);

        CollectionAssert.AreEqual(new[] { "C1", "C2" }, draft.Assignments.Select(assignment => assignment.CaseKey).ToArray());
        Assert.AreEqual(1, draft.Plans.Count);
        Assert.AreEqual(1, draft.Groups.Count);
        llm.Verify(service => service.SendChatMessageAsync("approved", It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Exactly(3));
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Generation_CancellationDuringRecoveryProgressPreventsAnotherRequest(bool invalidResponse)
    {
        using var cts = new CancellationTokenSource();
        var llm = new Mock<IAnythingLLMService>();
        llm.Setup(service => service.SendChatMessageAsync("approved", It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Proposal(invalidResponse ? ["C1", "C1"] : ["C1"]));

        await Assert.ThrowsExceptionAsync<OperationCanceledException>(() =>
            new TestPlanDraftService(llm.Object).GenerateAsync("approved", [Source("C1"), Source("C2")],
                message => { if (message.Contains("AI omitted") || message.Contains("AI response rejected")) cts.Cancel(); }, cts.Token));

        llm.Verify(service => service.SendChatMessageAsync("approved", It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [TestMethod]
    public async Task Generation_RejectsOversizeCompletionPromptWithoutSendingIt()
    {
        var llm = new Mock<IAnythingLLMService>();
        llm.Setup(service => service.SendChatMessageAsync("approved", It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(JsonSerializer.Serialize(new
            {
                plans = new[]
                {
                    new { name = "Functional", objective = new string('x', TestPlanDraftService.MaxPromptCharacters),
                        prerequisites = "Review setup",
                        groups = new[] { new { name = "Warnings", rationale = "Shared behavior", caseKeys = new[] { "C1" } } } }
                }
            }));

        var error = await Assert.ThrowsExceptionAsync<InvalidDataException>(() =>
            new TestPlanDraftService(llm.Object).GenerateAsync("approved", [Source("C1"), Source("C2")], _ => { }, default));

        StringAssert.Contains(error.Message, "planning budget");
        llm.Verify(service => service.SendChatMessageAsync("approved", It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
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

    private static string ExistingProposal(string[] keys) => JsonSerializer.Serialize(new
    {
        plans = new[] { new { planKey = "P1", groups = new[] { new { groupKey = "G1", caseKeys = keys } } } }
    });
}
