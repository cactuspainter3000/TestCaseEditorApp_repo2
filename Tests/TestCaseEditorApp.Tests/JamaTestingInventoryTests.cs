using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using TestCaseEditorApp.Services;

namespace TestCaseEditorApp.Tests;

[TestClass]
public class JamaTestingInventoryTests
{
    [TestMethod]
    public async Task Export_IndexesTestingHierarchyMetadataAndVersionsWithoutContentOrUserDirectory()
    {
        var handler = new InventoryHandler(request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/testplans"))
                return Json(new { data = new[] { new { id = 100, project = 9, itemType = 61, fields = new { name = "PRIVATE PLAN" } } } });
            if (path.EndsWith("/testplans/100/testgroups"))
                return Json(new { data = new[] { new { id = 200, name = "PRIVATE GROUP", assignedTo = 987654 } } });
            if (path.EndsWith("/testgroups/200/testcases"))
                return Json(new { data = new[] { new { id = 300, project = 77, itemType = 42, fields = new { name = "PRIVATE CASE" } } } });
            if (path.EndsWith("/testplans/100/testcycles"))
                return Json(new { data = new[] { new { id = 400, project = 9, itemType = 62, fields = new { name = "PRIVATE CYCLE" } } } });
            if (path.EndsWith("/testcycles/400/testruns"))
                return Json(new { data = new[] { new
                {
                    id = 500, project = 9, itemType = 63, testCaseVersionNumber = 2, testCaseCurrentVersionNumber = 3,
                    fields = new { testCase = 300, assignedTo = 987654, actualResult = "PRIVATE RESULT" }
                } } });
            if (path.EndsWith("/itemtypes/61") || path.EndsWith("/itemtypes/62") || path.EndsWith("/itemtypes/63") ||
                path.EndsWith("/itemtypes/42"))
            {
                var id = int.Parse(path.Split('/').Last());
                return Json(new { data = new { id, display = "Testing type", category = "TESTING" } });
            }
            if (path.EndsWith("/itemtypes/62/fields"))
                return Json(new { data = new[] { new { name = "startDate", fieldType = "DATE", required = true, readOnly = false } } });
            if (path.EndsWith("/itemtypes/63/fields"))
                return Json(new { data = new[] { new { name = "status", fieldType = "LOOKUP", pickList = 8, required = true, readOnly = false } } });
            if (path.EndsWith("/picklists/8/options"))
                return Json(new { data = new[] { new { id = 1, name = "Not Run" } } });
            return Json(new { data = Array.Empty<object>() });
        });

        var index = await Service(handler).GetProjectSchemaIndexAsync(9);

        var inventory = index.Testing!;
        Assert.AreEqual(5, inventory.Nodes.Count);
        Assert.AreEqual(100, inventory.Nodes.Single(node => node.Kind == "Group").ParentId);
        Assert.AreEqual(true, inventory.Nodes.Single(node => node.Kind == "Group").HasAssignee);
        Assert.AreEqual(200, inventory.Nodes.Single(node => node.Kind == "GroupCase").ParentId);
        Assert.AreEqual(77, inventory.Nodes.Single(node => node.Kind == "GroupCase").ProjectId);
        Assert.AreEqual(100, inventory.Nodes.Single(node => node.Kind == "Cycle").ParentId);
        var run = inventory.Nodes.Single(node => node.Kind == "Run");
        Assert.AreEqual(400, run.ParentId);
        Assert.AreEqual(300, run.TestCaseId);
        Assert.AreEqual(2, run.TestCaseVersion);
        Assert.AreEqual(3, run.CurrentTestCaseVersion);
        Assert.IsTrue(inventory.Reads.All(read => read.Complete && read.Count == 1));
        CollectionAssert.Contains(inventory.ObservedResponseShapes["Run"].ToArray(), "$.fields.actualResult: String");
        Assert.AreEqual(true, index.ItemTypes.Single(type => type.Id == 62).Fields.Single().Required);
        Assert.AreEqual("Not Run", index.Picklists.Single().Options.Single().Name);
        Assert.IsFalse(index.Issues.Any(issue => issue.Section.StartsWith("Testing GET")));
        var serialized = JsonSerializer.Serialize(index);
        Assert.IsFalse(serialized.Contains("PRIVATE"));
        Assert.IsFalse(serialized.Contains("987654"));
        Assert.IsFalse(handler.Paths.Any(path => path.Contains("/users")));
        Assert.IsTrue(handler.Methods.All(method => method == HttpMethod.Get));
    }

    [TestMethod]
    public async Task Export_ReadsAllPlanPagesAndDistinguishesFailedGroupsFromEmptyCycles()
    {
        var handler = new InventoryHandler(request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/testplans"))
                return Json(new
                {
                    data = request.RequestUri.Query.Contains("startAt=0")
                        ? Enumerable.Range(1, 50).Select(id => new { id, project = 9 })
                        : [new { id = 51, project = 9 }],
                    meta = new { pageInfo = new { totalResults = 51 } }
                });
            if (path.EndsWith("/testplans/1/testgroups"))
                return new HttpResponseMessage(HttpStatusCode.Forbidden);
            return Json(new { data = Array.Empty<object>() });
        });

        var index = await Service(handler).GetProjectSchemaIndexAsync(9);

        Assert.AreEqual(51, index.Testing!.Nodes.Count);
        Assert.AreEqual(51, index.Testing.Reads.Single(read => read.Route == "testplans?project=9").Count);
        var failed = index.Testing.Reads.Single(read => read.Route == "testplans/1/testgroups");
        Assert.IsFalse(failed.Complete);
        Assert.IsNull(failed.Count);
        Assert.IsTrue(index.Testing.Reads.Any(read => read.Route == "testplans/1/testcycles" && read.Complete && read.Count == 0));
        Assert.IsTrue(index.Testing.Reads.Any(read => read.Route == "testplans/51/testgroups"));
        Assert.IsTrue(index.Issues.Any(issue => issue.Section == "Testing GET testplans/1/testgroups"));
    }

    [DataTestMethod]
    [DataRow("forbidden")]
    [DataRow("malformed")]
    [DataRow("wrong-project")]
    [DataRow("repeated-page")]
    public async Task Export_ReportsUnavailableOrInvalidTestingWithoutClaimingEmptySuccess(string failure)
    {
        var handler = new InventoryHandler(request =>
        {
            if (!request.RequestUri!.AbsolutePath.EndsWith("/testplans"))
                return Json(new { data = Array.Empty<object>() });
            return failure switch
            {
                "forbidden" => new HttpResponseMessage(HttpStatusCode.Forbidden),
                "malformed" => Json(new { unexpected = "PRIVATE" }),
                "wrong-project" => Json(new { data = new[] { new { id = 100, project = 99 } } }),
                _ => Json(new { data = new[] { new { id = 100, project = 9 } }, meta = new { pageInfo = new { totalResults = 2 } } })
            };
        });

        var index = await Service(handler).GetProjectSchemaIndexAsync(9);

        Assert.AreEqual(0, index.Testing!.Nodes.Count);
        Assert.IsFalse(index.Testing.Reads.Single().Complete);
        Assert.IsNull(index.Testing.Reads.Single().Count);
        Assert.IsTrue(index.Issues.Any(issue => issue.Section == "Testing GET testplans?project=9"));
        Assert.IsFalse(handler.Paths.Any(path => path.Contains("/testgroups")));
    }

    [TestMethod]
    public async Task Export_PropagatesCancellationWithoutReturningPartialInventory()
    {
        using var cancellation = new CancellationTokenSource();
        var handler = new InventoryHandler(request =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/testplans"))
            {
                cancellation.Cancel();
                cancellation.Token.ThrowIfCancellationRequested();
            }
            return Json(new { data = Array.Empty<object>() });
        });

        await Assert.ThrowsExceptionAsync<OperationCanceledException>(() =>
            Service(handler).GetProjectSchemaIndexAsync(9, cancellation.Token));
    }

    private static JamaConnectService Service(InventoryHandler handler) =>
        new("https://jama.invalid", "synthetic-token", new HttpClient(handler));

    private static HttpResponseMessage Json(object value) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(JsonSerializer.Serialize(value), Encoding.UTF8, "application/json")
    };

    private sealed class InventoryHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<string> Paths { get; } = [];
        public List<HttpMethod> Methods { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Paths.Add(request.RequestUri!.AbsolutePath);
            Methods.Add(request.Method);
            return Task.FromResult(respond(request));
        }
    }
}
