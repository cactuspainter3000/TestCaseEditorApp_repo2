using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using TestCaseEditorApp.Services;

namespace TestCaseEditorApp.Tests;

[TestClass]
public class JamaDraftPublicationTests
{
    [TestMethod]
    [DataRow("/items")]
    [DataRow("/itemtypes/42")]
    [DataRow("/relationshiptypes")]
    public async Task Discovery_RefreshesExpiredOAuthOnceAndRetriesOnlyFailedRead(string expiredPath)
    {
        var tokens = 0;
        var failedReads = 0;
        var handler = new DraftHandler(request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/oauth/token"))
                return Json(new { access_token = ++tokens == 1 ? "old-test-token" : "new-test-token" });
            if (path.EndsWith(expiredPath) && request.Headers.Authorization?.Parameter == "old-test-token")
            {
                failedReads++;
                return new HttpResponseMessage(HttpStatusCode.Unauthorized);
            }
            if (path.EndsWith("/projects/42/itemtypes"))
                return Json(new { data = new[] { new { id = 42, display = "Test Case" } } });
            if (path.EndsWith("/itemtypes/42"))
                return Json(new { data = new { id = 42, display = "Test Case", category = "TEST_CASE" } });
            if (path.EndsWith("/items"))
                return Json(new { data = new[] { new { id = 501, childItemType = 42, fields = new { name = "Cases" } } } });
            return Json(new { data = new[] { new { id = 7, name = "traces" } } });
        });
        var service = new JamaConnectService("https://jama.invalid", "test-client", "test-secret", new HttpClient(handler));

        var result = await service.GetDraftPublicationOptionsAsync(42);

        Assert.AreEqual(2, tokens);
        Assert.AreEqual(1, failedReads);
        Assert.AreEqual(42, result.ItemTypes.Single().Id);
        Assert.AreEqual(501, result.Containers.Single().Id);
        Assert.AreEqual(2, handler.Calls.Count(call => call.Method == HttpMethod.Post));
    }

    [TestMethod]
    public async Task Discovery_RepeatedUnauthorizedReportsRouteWithoutRetryingAgain()
    {
        var tokens = 0;
        var handler = new DraftHandler(request =>
            request.RequestUri!.AbsolutePath.EndsWith("/oauth/token")
                ? Json(new { access_token = $"test-token-{++tokens}" })
                : new HttpResponseMessage(HttpStatusCode.Unauthorized));
        var service = new JamaConnectService("https://jama.invalid", "test-client", "test-secret", new HttpClient(handler));

        var error = await Assert.ThrowsExceptionAsync<HttpRequestException>(() => service.GetDraftPublicationOptionsAsync(42));

        Assert.AreEqual(HttpStatusCode.Unauthorized, error.StatusCode);
        StringAssert.Contains(error.Message, "items?project=42");
        Assert.AreEqual(2, tokens);
        Assert.AreEqual(2, handler.Calls.Count(call => call.Method == HttpMethod.Get));
    }

    [TestMethod]
    public async Task Discovery_FailedOAuthRefreshStopsAndReportsError()
    {
        var tokens = 0;
        var handler = new DraftHandler(request =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/oauth/token"))
                return ++tokens == 1
                    ? Json(new { access_token = "old-test-token" })
                    : new HttpResponseMessage(HttpStatusCode.Forbidden);
            return new HttpResponseMessage(HttpStatusCode.Unauthorized);
        });
        var service = new JamaConnectService("https://jama.invalid", "test-client", "test-secret", new HttpClient(handler));

        var error = await Assert.ThrowsExceptionAsync<HttpRequestException>(() => service.GetDraftPublicationOptionsAsync(42));

        Assert.AreEqual(HttpStatusCode.Unauthorized, error.StatusCode);
        StringAssert.Contains(error.Message, "authorization refresh failed");
        Assert.AreEqual(2, tokens);
        Assert.AreEqual(1, handler.Calls.Count(call => call.Method == HttpMethod.Get));
    }

    [TestMethod]
    public async Task Discovery_NonOAuthUnauthorizedDoesNotAttemptRefresh()
    {
        var handler = new DraftHandler(_ => new HttpResponseMessage(HttpStatusCode.Unauthorized));

        var error = await Assert.ThrowsExceptionAsync<HttpRequestException>(() => Service(handler).GetDraftPublicationOptionsAsync(42));

        Assert.AreEqual(HttpStatusCode.Unauthorized, error.StatusCode);
        StringAssert.Contains(error.Message, "items?project=42");
        Assert.AreEqual(1, handler.Calls.Count);
        Assert.AreEqual(HttpMethod.Get, handler.Calls.Single().Method);
    }

    [TestMethod]
    public async Task RequirementTree_ReadsProjectNamesAndParentLinksWithoutWriting()
    {
        var handler = new DraftHandler(request =>
        {
            StringAssert.Contains(request.RequestUri!.Query, "project=42");
            return Json(new
            {
                data = new object[]
                {
                    new { id = 1, fields = new { name = "Software" } },
                    new { id = 2, fields = new { name = "Functional Test" }, location = new { parent = new { item = 1 } } },
                    new { id = 123, fields = new { name = "Requirement" }, location = new { parent = new { item = 2 } } }
                }
            });
        });

        var items = await Service(handler).GetRequirementTreeItemsAsync(42);

        Assert.AreEqual(3, items.Count);
        Assert.AreEqual(new JamaRequirementTreeItem(2, 1, "Functional Test"), items[1]);
        Assert.AreEqual(2, items[2].ParentId);
        Assert.IsTrue(handler.Calls.All(call => call.Method == HttpMethod.Get));
    }

    [DataTestMethod]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(true, true)]
    public async Task DiscoveryAndSchema_IncludeProjectReferencedTypesMissingFromCatalog(bool hasCases, bool hasCaseSet)
    {
        var handler = new DraftHandler(request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/projects/42/itemtypes"))
                return Json(new { data = new[]
                {
                    new { id = 55, display = "Folder", category = "SECTION" },
                    new { id = 194, display = "Verification Case", category = "CORE" }
                } });
            if (path.EndsWith("/itemtypes/42"))
                return Json(new { data = new { id = 42, display = "Test Case", category = "TEST_CASE" } });
            if (path.EndsWith("/itemtypes/42/fields"))
                return Json(new { data = new[] { new { name = "testCaseSteps", fieldType = "STEPS", readOnly = false } } });
            if (path.EndsWith("/itemtypes/55/fields"))
                return Json(new { data = new[] { new { name = "name", fieldType = "STRING", required = true, readOnly = false } } });
            if (path.EndsWith("/items"))
            {
                var items = new List<object>
                {
                    new { id = 502, itemType = 55, childItemType = 194, fields = new { name = "Verification" } }
                };
                if (hasCases) items.Add(new { id = 100, itemType = 42, fields = new { name = "Existing case" } });
                if (hasCaseSet) items.Add(new { id = 501, itemType = 55, childItemType = 42, fields = new { name = "Cases" } });
                return Json(new { data = items });
            }
            return Json(new { data = Array.Empty<object>() });
        });
        var service = Service(handler);

        var options = await service.GetDraftPublicationOptionsAsync(42);
        await service.ValidateStructuredTestCaseTypeAsync(42, 42);
        var creationOptions = await service.GetDraftContainerCreationOptionsAsync(42);
        var index = await service.GetProjectSchemaIndexAsync(42);

        Assert.AreEqual(42, options.ItemTypes.Single().Id);
        Assert.AreEqual(hasCaseSet ? 1 : 0, options.Containers.Count);
        Assert.IsTrue(options.Containers.All(container => container.Id == 501));
        Assert.AreEqual(55, creationOptions.Kinds.Single().Id);
        var indexedCaseType = index.ItemTypes.Single(type => type.Id == 42);
        Assert.AreEqual("TEST_CASE", indexedCaseType.Category);
        Assert.AreEqual("STEPS", indexedCaseType.Fields.Single().Type);
        Assert.IsFalse(index.Issues.Any(issue => issue.Section.StartsWith("Item type 42")));
        Assert.IsTrue(handler.Calls.All(call => call.Method == HttpMethod.Get));
    }

    [TestMethod]
    public async Task StructuredCase_RejectsUnlistedTypeWithoutProjectEvidence()
    {
        var handler = new DraftHandler(request =>
        {
            Assert.IsFalse(request.RequestUri!.AbsolutePath.EndsWith("/itemtypes/99"));
            return Json(new { data = Array.Empty<object>() });
        });

        await Assert.ThrowsExceptionAsync<InvalidOperationException>(() =>
            Service(handler).ValidateStructuredTestCaseTypeAsync(42, 99));

        Assert.IsTrue(handler.Calls.All(call => call.Method == HttpMethod.Get));
    }

    [TestMethod]
    public async Task SchemaIndex_ReportsMetadataFailureForUnlistedReferencedType()
    {
        var handler = new DraftHandler(request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/items"))
                return Json(new { data = new[] { new { id = 501, childItemType = 42 } } });
            if (path.EndsWith("/itemtypes/42") || path.EndsWith("/itemtypes/42/fields"))
                return new HttpResponseMessage(HttpStatusCode.Forbidden);
            return Json(new { data = Array.Empty<object>() });
        });
        var service = Service(handler);

        await Assert.ThrowsExceptionAsync<HttpRequestException>(() => service.GetDraftPublicationOptionsAsync(42));
        var index = await service.GetProjectSchemaIndexAsync(42);

        Assert.AreEqual(42, index.ItemTypes.Single().Id);
        Assert.IsTrue(index.Issues.Any(issue => issue.Section == "Item type 42 metadata"));
        Assert.IsTrue(index.Issues.Any(issue => issue.Section == "Item type 42 fields"));
        Assert.IsTrue(handler.Calls.All(call => call.Method == HttpMethod.Get));
    }

    [TestMethod]
    public async Task Discovery_ResolvesMissingCategoriesForDestinationsPreflightAndContainerCreation()
    {
        var handler = new DraftHandler(request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/projects/42/itemtypes"))
                return Json(new { data = new[]
                {
                    new { id = 42, display = "Test Case" },
                    new { id = 194, display = "Verification Case" },
                    new { id = 55, display = "Folder" }
                } });
            if (path.EndsWith("/itemtypes/42"))
                return Json(new { data = new { id = 42, display = "Test Case", category = "TEST_CASE" } });
            if (path.EndsWith("/itemtypes/194"))
                return Json(new { data = new { id = 194, display = "Verification Case", category = (string?)null } });
            if (path.EndsWith("/itemtypes/55"))
                return Json(new { data = new { id = 55, display = "Folder", category = "SECTION" } });
            if (path.EndsWith("/itemtypes/42/fields"))
                return Json(new { data = new[] { new { name = "testCaseSteps", fieldType = "STEPS", readOnly = false } } });
            if (path.EndsWith("/itemtypes/55/fields"))
                return Json(new { data = new[] { new { name = "name", fieldType = "STRING", required = true, readOnly = false } } });
            if (path.EndsWith("/relationshiptypes"))
                return Json(new { data = new[] { new { id = 7, name = "traces" } } });
            return Json(new { data = new[]
            {
                new { id = 501, itemType = 55, childItemType = 42, fields = new { name = "Cases" } },
                new { id = 502, itemType = 55, childItemType = 194, fields = new { name = "Verification" } }
            } });
        });
        var service = Service(handler);

        var options = await service.GetDraftPublicationOptionsAsync(42);
        await service.ValidateStructuredTestCaseTypeAsync(42, 42);
        var creationOptions = await service.GetDraftContainerCreationOptionsAsync(42);

        Assert.AreEqual(42, options.ItemTypes.Single().Id);
        Assert.AreEqual(501, options.Containers.Single().Id);
        Assert.AreEqual(7, options.RelationshipTypes.Single().Id);
        Assert.AreEqual(55, creationOptions.Kinds.Single().Id);
        Assert.IsTrue(creationOptions.Parents.Any(parent => parent.Id == 501));
        Assert.IsTrue(handler.Calls.All(call => call.Method == HttpMethod.Get));
    }

    [TestMethod]
    public async Task Discovery_ReportsInaccessibleTypeMetadataInsteadOfReturningEmptyOptions()
    {
        var handler = new DraftHandler(request =>
            request.RequestUri!.AbsolutePath.EndsWith("/projects/42/itemtypes")
                ? Json(new { data = new[] { new { id = 42, display = "Test Case" } } })
                : new HttpResponseMessage(HttpStatusCode.Forbidden));

        await Assert.ThrowsExceptionAsync<HttpRequestException>(() => Service(handler).GetDraftPublicationOptionsAsync(42));
        Assert.IsTrue(handler.Calls.All(call => call.Method == HttpMethod.Get));
    }

    [TestMethod]
    public async Task SchemaIndex_UsesEmbeddedItemTypeFieldsWhenFieldEndpointReturns405()
    {
        var handler = new DraftHandler(request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/projects/42/itemtypes"))
                return Json(new { data = new[] { new { id = 42, display = "Test Case", category = "TEST_CASE", typeKey = "TC" } } });
            if (path.EndsWith("/itemtypes/42/fields"))
                return new HttpResponseMessage(HttpStatusCode.MethodNotAllowed);
            if (path.EndsWith("/itemtypes/42"))
                return Json(new { data = new { fields = new[]
                {
                    new { name = "testCaseSteps", label = "Steps", fieldType = "STEPS", required = true, readOnly = false, pickList = (int?)null },
                    new { name = "status", label = "Status", fieldType = "LOOKUP", required = false, readOnly = false, pickList = (int?)8 }
                } } });
            if (path.EndsWith("/picklists/8/options"))
                return Json(new { data = new[] { new { id = 9, name = "Draft" } } });
            return Json(new { data = Array.Empty<object>() });
        });

        var index = await Service(handler).GetProjectSchemaIndexAsync(42);

        var type = index.ItemTypes.Single();
        Assert.AreEqual("TEST_CASE", type.Category);
        Assert.AreEqual("STEPS", type.Fields.Single(field => field.Name == "testCaseSteps").Type);
        Assert.AreEqual(true, type.Fields.Single(field => field.Name == "testCaseSteps").Required);
        Assert.AreEqual(false, type.Fields.Single(field => field.Name == "testCaseSteps").ReadOnly);
        Assert.AreEqual("Draft", index.Picklists.Single().Options.Single().Name);
        Assert.IsFalse(index.Issues.Any(issue => issue.Section == "Item type 42 fields"));
        Assert.IsTrue(handler.Calls.All(call => call.Method == HttpMethod.Get));
    }

    [TestMethod]
    public async Task SchemaIndex_ReportsMissingEmbeddedFieldsWithoutClaimingCompleteMetadata()
    {
        var handler = new DraftHandler(request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/projects/42/itemtypes"))
                return Json(new { data = new[] { new { id = 42, display = "Test Case" } } });
            if (path.EndsWith("/itemtypes/42/fields"))
                return new HttpResponseMessage(HttpStatusCode.MethodNotAllowed);
            if (path.EndsWith("/itemtypes/42")) return Json(new { data = new { id = 42 } });
            return Json(new { data = Array.Empty<object>() });
        });

        var index = await Service(handler).GetProjectSchemaIndexAsync(42);

        Assert.AreEqual(0, index.ItemTypes.Single().Fields.Count);
        Assert.IsTrue(index.Issues.Any(issue => issue.Section == "Item type 42 fields"));
    }

    [TestMethod]
    public async Task SchemaIndex_CollectsProjectMetadataAndShapesWithoutItemValuesOrWrites()
    {
        var handler = new DraftHandler(request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/projects/42/itemtypes"))
                return Json(new { data = new[] { new { id = 5, name = "testcase", display = "Test Case" }, new { id = 6, name = "requirement", display = "Requirement" } } });
            if (path.EndsWith("/itemtypes/5/fields"))
                return Json(new { data = new[]
                {
                    new { fieldName = "steps", label = "Steps", fieldType = "TABLE", required = true, pickList = (int?)null },
                    new { fieldName = "status", label = "Status", fieldType = "LOOKUP", required = false, pickList = (int?)8 }
                } });
            if (path.EndsWith("/picklists/8/options"))
                return Json(new { data = new[] { new { id = 9, name = "Draft", isDefault = true } } });
            if (path.EndsWith("/itemtypes/6/fields"))
                return new HttpResponseMessage(HttpStatusCode.Forbidden);
            if (path.EndsWith("/relationshiptypes"))
                return Json(new { data = new[] { new { id = 7, name = "traces" } } });
            return Json(new { data = new[] { new
            {
                id = 123, itemType = 5, childItemType = 5, location = new { parent = new { item = 50 } },
                fields = new { name = "PRIVATE NAME", steps = new[] { new { action = "PRIVATE ACTION", expected = "PRIVATE RESULT" } } }
            } } });
        });

        var index = await Service(handler).GetProjectSchemaIndexAsync(42);

        Assert.AreEqual("steps", index.ItemTypes.Single(type => type.Id == 5).Fields.First().Name);
        Assert.AreEqual("Draft", index.Picklists.Single().Options.Single().Name);
        Assert.AreEqual(50, index.Structure.Single().ParentId);
        CollectionAssert.Contains(index.ObservedFieldShapes["5:steps"].ToArray(), "$[].action: String");
        Assert.IsTrue(index.Issues.Any(issue => issue.Section == "Item type 6 fields"));
        Assert.IsTrue(index.Issues.Any(issue => issue.Section == "Relationship rules"));
        var json = JsonSerializer.Serialize(index);
        Assert.IsFalse(json.Contains("PRIVATE", StringComparison.Ordinal));
        Assert.IsTrue(handler.Calls.All(call => call.Method == HttpMethod.Get));
    }

    [TestMethod]
    public async Task Discovery_ReadsProjectTypesAndCompatibleSetsAcrossPagesWithoutWrites()
    {
        var handler = new DraftHandler(request =>
        {
            var url = request.RequestUri!.PathAndQuery;
            if (url.Contains("itemtypes"))
                return Json(new { data = new[] { new { id = 194, display = "Test Case", category = "TEST_CASE" }, new { id = 193, display = "Verification Case", category = "CORE" } } });
            if (url.Contains("relationshiptypes"))
                return Json(new { data = new[] { new { id = 7, name = "Verifies" } } });
            if (url.Contains("startAt=0"))
                return Json(new
                {
                    data = Enumerable.Range(1, 50).Select(id => new { id, fields = new { name = $"Requirement {id}" } }),
                    meta = new { pageInfo = new { totalResults = 51 } }
                });
            return Json(new
            {
                data = new[] { new { id = 501, documentKey = "DEMO-SET-1", childItemType = 194, fields = new { name = "Verification" } } },
                meta = new { pageInfo = new { totalResults = 51 } }
            });
        });
        var options = await Service(handler).GetDraftPublicationOptionsAsync(42);
        Assert.AreEqual(194, options.ItemTypes.Single().Id);
        Assert.AreEqual(501, options.Containers.Single().Id);
        Assert.AreEqual(7, options.RelationshipTypes.Single().Id);
        Assert.IsTrue(handler.Calls.All(call => call.Method == HttpMethod.Get));
    }

    [TestMethod]
    public async Task ContainerCreation_CreatesExplicitFolderAtSelectedRoot()
    {
        var handler = new DraftHandler(request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (request.Method == HttpMethod.Post) return Json(new { meta = new { id = 778 } });
            if (path.EndsWith("/projects/42/itemtypes"))
                return Json(new { data = new[]
                {
                    new { id = 42, category = "TEST_CASE", display = "Test Case" },
                    new { id = 55, category = "SECTION", display = "Folder" }
                } });
            if (path.EndsWith("/itemtypes/42/fields"))
                return Json(new { data = new[] { new { name = "testCaseSteps", fieldType = "STEPS", readOnly = false } } });
            if (path.EndsWith("/itemtypes/55/fields"))
                return Json(new { data = new[] { new { name = "name", fieldType = "STRING", required = true, readOnly = false } } });
            return Json(new { data = Array.Empty<object>() });
        });

        var result = await Service(handler).CreateDraftContainerAsync(
            new JamaCreateContainerRequest(42, 0, 55, 42, "Folder", null, null, null));

        Assert.AreEqual(778, result);
        using var body = JsonDocument.Parse(handler.Calls.Single(call => call.Method == HttpMethod.Post).Body!);
        Assert.IsFalse(body.RootElement.TryGetProperty("location", out _));
        Assert.AreEqual(55, body.RootElement.GetProperty("itemType").GetInt32());
        Assert.AreEqual("Folder", body.RootElement.GetProperty("fields").GetProperty("name").GetString());
    }

    [TestMethod]
    public async Task ContainerCreation_RequiresExplicitLookupAndUsesChosenProjectParentAndType()
    {
        var handler = new DraftHandler(request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (request.Method == HttpMethod.Post) return Json(new { meta = new { id = 777 } });
            if (path.EndsWith("/projects/42/itemtypes"))
                return Json(new { data = new[]
                {
                    new { id = 42, category = "TEST_CASE", display = "Test Case" },
                    new { id = 53, category = "COMPONENT", display = "Component" },
                    new { id = 54, category = "SET", display = "Set" }
                } });
            if (path.EndsWith("/itemtypes/42/fields"))
                return Json(new { data = new[] { new { name = "testCaseSteps", fieldType = "STEPS", readOnly = false } } });
            if (path.EndsWith("/itemtypes/54/fields"))
                return Json(new { data = new[]
                {
                    new { name = "name", fieldType = "STRING", required = true, readOnly = false, pickList = (int?)null },
                    new { name = "setKey", fieldType = "STRING", required = true, readOnly = false, pickList = (int?)null },
                    new { name = "export", fieldType = "LOOKUP", required = true, readOnly = false, pickList = (int?)8 }
                } });
            if (path.EndsWith("/picklists/8/options"))
                return Json(new { data = new[] { new { id = 9, name = "Option" } } });
            return Json(new { data = new[] { new { id = 2, itemType = 53, fields = new { name = "System" } } } });
        });
        var service = Service(handler);
        var options = await service.GetDraftContainerCreationOptionsAsync(42);
        Assert.AreEqual("System", options.Parents.Single(parent => parent.Id == 2).Name);
        Assert.AreEqual("export", options.Kinds.Single().RequiredLookupField);
        var missing = new JamaCreateContainerRequest(42, 2, 54, 42, "Cases", "CASE", "export", null);
        await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => service.CreateDraftContainerAsync(missing));
        Assert.IsTrue(handler.Calls.All(call => call.Method == HttpMethod.Get));

        var valid = missing with { LookupOptionId = 9 };
        Assert.AreEqual(777, await service.CreateDraftContainerAsync(valid));
        using var body = JsonDocument.Parse(handler.Calls.Single(call => call.Method == HttpMethod.Post).Body!);
        Assert.AreEqual(2, body.RootElement.GetProperty("location").GetProperty("parent").GetInt32());
        Assert.AreEqual(42, body.RootElement.GetProperty("childItemType").GetInt32());
        Assert.AreEqual("CASE", body.RootElement.GetProperty("fields").GetProperty("setKey").GetString());
        Assert.AreEqual(9, body.RootElement.GetProperty("fields").GetProperty("export").GetInt32());
    }

    [TestMethod]
    public async Task Discovery_ShowsProjectPathAndExcludesVerificationCases()
    {
        var handler = new DraftHandler(request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/itemtypes"))
                return Json(new { data = new[]
                {
                    new { id = 42, display = "Test Case", category = "TEST_CASE" },
                    new { id = 194, display = "Verification Case", category = "CORE" }
                } });
            if (path.EndsWith("/relationshiptypes")) return Json(new { data = Array.Empty<object>() });
            return Json(new { data = new object[]
            {
                new { id = 1, fields = new { name = "System" } },
                new { id = 2, childItemType = 42, fields = new { name = "Cases" }, location = new { parent = new { item = 1 } } },
                new { id = 3, childItemType = 194, fields = new { name = "Verification" }, location = new { parent = new { item = 1 } } }
            } });
        });

        var options = await Service(handler).GetDraftPublicationOptionsAsync(42);

        Assert.AreEqual(42, options.ItemTypes.Single().Id);
        Assert.AreEqual("System > Cases", options.Containers.Single().Name);
    }

    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task StructuredCase_WritesStepsToSelectedTestCaseTypeAndSelectedDestination(bool listedInCatalog)
    {
        var handler = new DraftHandler(request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (request.Method == HttpMethod.Post) return Json(new { meta = new { id = 900 } });
            if (path.EndsWith("/projects/42/itemtypes"))
                return Json(new { data = listedInCatalog ? new[] { new { id = 42, category = "TEST_CASE" } } : [] });
            if (path.EndsWith("/items"))
                return Json(new { data = new[] { new { id = 501, project = 42, childItemType = 42 } } });
            if (path.EndsWith("/itemtypes/42"))
                return Json(new { data = new { id = 42, category = "TEST_CASE" } });
            if (path.EndsWith("/itemtypes/42/fields"))
                return Json(new { data = new[] { new { name = "testCaseSteps", fieldType = "STEPS", readOnly = false } } });
            return Json(new { data = new { id = 501, project = 42, childItemType = 42 } });
        });
        var service = Service(handler);
        Assert.AreEqual(900, await service.CreateStructuredDraftTestCaseAsync(42, 501, 42, "Verify",
            "Description", [new("Set A < B", "Show result", "Notes")]));

        using var body = JsonDocument.Parse(handler.Calls.Single(call => call.Method == HttpMethod.Post).Body!);
        Assert.AreEqual(42, body.RootElement.GetProperty("itemType").GetInt32());
        Assert.AreEqual(501, body.RootElement.GetProperty("location").GetProperty("parent").GetInt32());
        var step = body.RootElement.GetProperty("fields").GetProperty("testCaseSteps")[0];
        Assert.AreEqual("Set A &lt; B", step.GetProperty("action").GetString());
        Assert.AreEqual("Show result", step.GetProperty("expectedResult").GetString());
        Assert.AreEqual("Notes", step.GetProperty("notes").GetString());
    }

    [TestMethod]
    public async Task StructuredCase_RejectsVerificationCaseWithoutCreatingItem()
    {
        var handler = new DraftHandler(_ => Json(new { data = new[] { new { id = 194, category = "CORE" } } }));
        await Assert.ThrowsExceptionAsync<InvalidOperationException>(() =>
            Service(handler).CreateStructuredDraftTestCaseAsync(42, 501, 194, "Verify", "Text",
                [new("Act", "Expect", "")]));
        Assert.IsTrue(handler.Calls.All(call => call.Method == HttpMethod.Get));
    }

    [TestMethod]
    [DataRow(42, 194, 501)]
    [DataRow(42, 42, 502)]
    [DataRow(99, 42, 501)]
    public async Task ExistingDraft_RejectsWrongTypeProjectOrDestination(int project, int itemType, int parent)
    {
        var handler = new DraftHandler(_ => Json(new
        {
            data = new { project, itemType, location = new { parent = new { item = parent } } }
        }));
        await Assert.ThrowsExceptionAsync<InvalidOperationException>(() =>
            Service(handler).ValidateExistingDraftTestCaseAsync(42, 501, 42, 900));
        Assert.IsTrue(handler.Calls.All(call => call.Method == HttpMethod.Get));
    }

    [TestMethod]
    public async Task StructuredCase_RejectsReadOnlyStepsWithoutCreatingItem()
    {
        var handler = new DraftHandler(request => request.RequestUri!.AbsolutePath.EndsWith("/itemtypes/42/fields")
            ? Json(new { data = new[] { new { name = "testCaseSteps", fieldType = "STEPS", readOnly = true } } })
            : Json(new { data = new[] { new { id = 42, category = "TEST_CASE" } } }));
        await Assert.ThrowsExceptionAsync<InvalidOperationException>(() =>
            Service(handler).CreateStructuredDraftTestCaseAsync(42, 501, 42, "Verify", "Text",
                [new("Act", "Expect", "")]));
        Assert.IsTrue(handler.Calls.All(call => call.Method == HttpMethod.Get));
    }

    [TestMethod]
    [DataRow(42, 193)]
    [DataRow(99, 194)]
    public async Task Creation_RejectsIncompatibleDestinationWithoutWrites(int project, int childItemType)
    {
        var handler = new DraftHandler(_ => Json(new
        {
            data = new { id = 501, project, childItemType, fields = new { name = "Other set", childItemType = 194 } }
        }));

        await Assert.ThrowsExceptionAsync<InvalidOperationException>(() =>
            Service(handler).CreateDraftTestCaseAsync(42, 501, 194, "Draft", "Draft text"));

        Assert.IsTrue(handler.Calls.All(call => call.Method == HttpMethod.Get));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task Creation_UsesOnlyExplicitDestinationAndNeverFallsBackOrRetries(bool accepted)
    {
        var handler = new DraftHandler(request =>
        {
            if (request.Method == HttpMethod.Get)
                return Json(new { data = new { id = 501, project = 42, childItemType = 194, fields = new { name = "Verification" } } });
            return accepted ? Json(new { meta = new { id = 900 } }) : new HttpResponseMessage(HttpStatusCode.BadRequest);
        });
        var service = Service(handler);
        if (accepted)
            Assert.AreEqual(900, await service.CreateDraftTestCaseAsync(42, 501, 194, "[AI DRAFT] Warning", "A < B"));
        else
            await Assert.ThrowsExceptionAsync<HttpRequestException>(() =>
                service.CreateDraftTestCaseAsync(42, 501, 194, "[AI DRAFT] Warning", "A < B"));
        var post = handler.Calls.Single(call => call.Method == HttpMethod.Post);
        using var body = JsonDocument.Parse(post.Body!);
        Assert.AreEqual(501, body.RootElement.GetProperty("location").GetProperty("parent").GetInt32());
        Assert.AreEqual(194, body.RootElement.GetProperty("itemType").GetInt32());
        StringAssert.Contains(body.RootElement.GetProperty("fields").GetProperty("description").GetString()!, "A &lt; B");
    }

    [TestMethod]
    public async Task Preflight_RejectsCrossProjectRequirementBeforeAnyWrite()
    {
        var handler = new DraftHandler(request =>
            request.RequestUri!.AbsolutePath.EndsWith("/501")
                ? Json(new { data = new { id = 501, project = 42, childItemType = 194, fields = new { name = "Verification" } } })
                : Json(new { data = new { id = 123, project = 99 } }));
        await Assert.ThrowsExceptionAsync<InvalidOperationException>(() =>
            Service(handler).ValidateDraftDestinationAsync(42, 501, 194, [123]));
        Assert.IsTrue(handler.Calls.All(call => call.Method == HttpMethod.Get));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task Linking_UsesExplicitDirectionAndAvoidsRecreatingExistingLink(bool existing)
    {
        var handler = new DraftHandler(request =>
        {
            var url = request.RequestUri!.AbsolutePath;
            if (request.Method == HttpMethod.Post) return Json(new { meta = new { id = 1000 } });
            if (url.EndsWith("relationshiptypes")) return Json(new { data = new[] { new { id = 7, name = "Verifies" } } });
            if (url.EndsWith("downstreamrelationships"))
                return existing ? Json(new { data = new[] { new { id = 1000, fromItem = 123, toItem = 900, relationshipType = 7 } } })
                    : Json(new { data = Array.Empty<object>() });
            return Json(new { data = new { id = 123, project = 42 } });
        });
        await Service(handler).LinkDraftTestCaseAsync(42, 123, 900, 7);
        Assert.AreEqual(existing ? 0 : 1, handler.Calls.Count(call => call.Method == HttpMethod.Post));
        if (!existing)
        {
            using var body = JsonDocument.Parse(handler.Calls.Single(call => call.Method == HttpMethod.Post).Body!);
            Assert.AreEqual(123, body.RootElement.GetProperty("fromItem").GetInt32());
            Assert.AreEqual(900, body.RootElement.GetProperty("toItem").GetInt32());
        }
    }

    [TestMethod]
    public async Task Creation_WithoutConfirmedIdFailsExplicitly()
    {
        var handler = new DraftHandler(request => request.Method == HttpMethod.Get
            ? Json(new { data = new { project = 42, childItemType = 194, fields = new { name = "Verification" } } })
            : Json(new { meta = new { status = "Created" } }));
        await Assert.ThrowsExceptionAsync<System.IO.InvalidDataException>(() =>
            Service(handler).CreateDraftTestCaseAsync(42, 501, 194, "Draft", "Draft text"));
        Assert.AreEqual(1, handler.Calls.Count(call => call.Method == HttpMethod.Post));
    }

    private static JamaConnectService Service(DraftHandler handler) =>
        new("https://jama.invalid", "fake-test-token", new HttpClient(handler));

    private static HttpResponseMessage Json(object value) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(JsonSerializer.Serialize(value), Encoding.UTF8, "application/json")
    };

    private sealed class DraftHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<(HttpMethod Method, string? Body)> Calls { get; } = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls.Add((request.Method, request.Content == null ? null : await request.Content.ReadAsStringAsync(cancellationToken)));
            return respond(request);
        }
    }
}
