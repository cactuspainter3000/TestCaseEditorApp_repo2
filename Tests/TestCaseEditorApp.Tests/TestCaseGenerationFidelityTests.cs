using System.Reflection;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using TestCaseEditorApp.MVVM.Domains.TestCaseCreation.Models;
using TestCaseEditorApp.MVVM.Domains.TestCaseCreation.Services;
using TestCaseEditorApp.MVVM.Models;
using TestCaseEditorApp.Services;

namespace TestCaseEditorApp.Tests;

[TestClass]
public class TestCaseGenerationFidelityTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Prompts_IncludeBaselineAndSupportingMaterialWithoutSubstitutingAiOrPriorCases(bool batch)
    {
        var requirement = new Requirement
        {
            Item = "SOURCE-\"1", Name = "File integrity",
            Description = "The software shall verify file integrity.\nNOTE: Refer to the applicable process.",
            Rationale = "Protect the identified file",
            SourceDocumentName = @"C:\context-only\Specification.docx", SourceSection = "4.2",
            Tables = [new() { EditableTitle = "File types", Table = [["Type", "Binary"]] }],
            LooseContent = new()
            {
                Paragraphs = ["Process SPEC-42 is referenced; its contents are not supplied."],
                Tables = [new() { EditableTitle = "Configuration", Rows = [["Variant", "A"]] }],
                ExtractedImageTexts = [new()
                {
                    ImageSource = @"C:\image-only\reference.png", ExtractedText = "Image context",
                    Confidence = 0.8
                }]
            },
            ClarifyingQuestions = [new() { Text = "Which variant?", Answer = "A", MarkedAsAssumption = true }],
            Analysis = new() { ImprovedRequirement = "UNAPPROVED_AI_REWRITE" },
            EngineeringReview = new() { Intent = "EDITOR_ONLY_CONTENT" },
            GeneratedTestCases = [new() { TestCaseText = "PREVIOUS_CASE_CONTENT" }]
        };
        var other = new Requirement { Item = "SOURCE-2", Description = "Another obligation" };

        var prompt = Prompt(batch, requirement, other);

        using var source = JsonDocument.Parse(Between(prompt, "REQUIREMENT SOURCE DATA (JSON):", "END REQUIREMENT SOURCE DATA"));
        Assert.AreEqual(batch ? 2 : 1, source.RootElement.GetArrayLength());
        var input = source.RootElement[0];
        Assert.AreEqual(requirement.Item, input.GetProperty("Item").GetString());
        Assert.AreEqual(requirement.Description, input.GetProperty("Description").GetString());
        Assert.AreEqual(requirement.Rationale, input.GetProperty("Rationale").GetString());
        Assert.AreEqual("Specification.docx", input.GetProperty("SourceDocumentName").GetString());
        Assert.AreEqual("Binary", input.GetProperty("Tables")[0].GetProperty("Table")[0][1].GetString());
        var context = input.GetProperty("SupportingContext");
        Assert.AreEqual(requirement.LooseContent.Paragraphs[0], context.GetProperty("Paragraphs")[0].GetString());
        Assert.AreEqual("A", context.GetProperty("Tables")[0].GetProperty("Rows")[0][1].GetString());
        Assert.AreEqual("Image context", context.GetProperty("ImageText")[0].GetProperty("ExtractedText").GetString());
        Assert.IsTrue(input.GetProperty("RecordedQuestions")[0].GetProperty("MarkedAsAssumption").GetBoolean());
        foreach (var excluded in new[] { "context-only", "image-only", "UNAPPROVED_AI_REWRITE", "EDITOR_ONLY_CONTENT", "PREVIOUS_CASE_CONTENT" })
            Assert.IsFalse(prompt.Contains(excluded, StringComparison.Ordinal), $"Prompt leaked unrelated input: {excluded}");

        using var schema = JsonDocument.Parse(prompt[(prompt.IndexOf("RESPOND WITH JSON ONLY:", StringComparison.Ordinal) + "RESPOND WITH JSON ONLY:".Length)..]);
        var example = schema.RootElement.GetProperty("testCases")[0];
        Assert.IsTrue(example.TryGetProperty("notes", out _), "Case dependencies need a supported output field.");
        Assert.IsTrue(example.GetProperty("steps")[0].TryGetProperty("notes", out _), "Step source basis needs a supported output field.");
        CollectionAssert.AreEqual(batch ? new[] { requirement.Item, other.Item } : new[] { requirement.Item },
            example.GetProperty("coveredRequirementIds").EnumerateArray().Select(id => id.GetString()!).ToArray());
    }

    [TestMethod]
    public void IncompleteDraftNotes_SurviveResponseParsingMappingAndWorkspaceReload()
    {
        var requirement = new Requirement { Item = "SOURCE-1" };
        var candidate = new LLMTestCase
        {
            Id = "TC1", Title = "File integrity", Description = "Verify the identified file",
            CoveredRequirementIds = [requirement.Item],
            Notes = "INCOMPLETE DRAFT: Applicable process and independent expected CRC are needed.",
            Steps = [new()
            {
                StepNumber = 1, Action = "Compare the file CRC with the independent reference",
                ExpectedResult = "TBD - reference CRC and algorithm not supplied",
                Notes = "INCOMPLETE DRAFT: Source basis SOURCE-1; record the file identity and comparison evidence."
            }]
        };
        var response = JsonSerializer.Serialize(new { testCases = new[] { candidate } });

        var parsed = Parse(response, requirement).Single();
        requirement.GeneratedTestCases.Add(parsed.ToWorkspaceTestCase());
        var restored = JsonSerializer.Deserialize<Workspace>(
            JsonSerializer.Serialize(new Workspace { Requirements = [requirement] }))!.Requirements.Single();

        var savedCase = restored.GeneratedTestCases.Single();
        Assert.AreEqual("AI Draft", savedCase.Status);
        StringAssert.Contains(savedCase.TestCaseText, candidate.Notes);
        StringAssert.Contains(savedCase.Steps.Single().StepNotes, candidate.Steps.Single().Notes);
        Assert.AreEqual(candidate.Steps.Single().ExpectedResult, savedCase.Steps.Single().StepExpectedResult);
        Assert.AreEqual(string.Empty, restored.Description);
    }

    [TestMethod]
    [DataRow("missing")]
    [DataRow("unknown")]
    [DataRow("duplicate")]
    [DataRow("null")]
    public void ResponseWithInvalidRequirementLinks_IsRejectedWithoutGuessingOrPartialAcceptance(string kind)
    {
        var invalid = kind switch
        {
            "missing" => """{"id":"BAD"}""",
            "unknown" => """{"id":"BAD","coveredRequirementIds":["UNSUPPLIED"]}""",
            "duplicate" => """{"id":"BAD","coveredRequirementIds":["SOURCE-1","SOURCE-1"]}""",
            "null" => """{"id":"BAD","coveredRequirementIds":null}""",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
        var response = $$"""
            {"testCases":[{"id":"VALID","coveredRequirementIds":["SOURCE-1"]},{{invalid}}]}
            """;

        var parsed = Parse(response, new Requirement { Item = "SOURCE-1" });

        Assert.AreEqual(0, parsed.Count);
    }

    private static string Prompt(bool batch, Requirement requirement, Requirement other)
    {
        var method = typeof(TestCaseGenerationService).GetMethod(
            batch ? "CreateBatchGenerationPrompt" : "CreateSingleRequirementPrompt",
            BindingFlags.NonPublic | BindingFlags.Static);
        Assert.IsNotNull(method);
        return (string)method.Invoke(null, batch ? [new List<Requirement> { requirement, other }] : [requirement])!;
    }

    private static List<LLMTestCase> Parse(string response, Requirement requirement)
    {
        var service = new TestCaseGenerationService(NullLogger<TestCaseGenerationService>.Instance,
            new AnythingLLMService(apiKey: "test-only-placeholder"));
        var method = typeof(TestCaseGenerationService).GetMethod("ParseTestCasesFromResponse",
            BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.IsNotNull(method);
        return (List<LLMTestCase>)method.Invoke(service, [response, new[] { requirement }])!;
    }

    private static string Between(string text, string start, string end)
    {
        var first = text.IndexOf(start, StringComparison.Ordinal) + start.Length;
        var last = text.IndexOf(end, first, StringComparison.Ordinal);
        return text[first..last];
    }
}
