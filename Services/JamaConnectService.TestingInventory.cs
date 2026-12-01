using System.IO;
using System.Net.Http;
using System.Text.Json;

namespace TestCaseEditorApp.Services;

public partial class JamaConnectService
{
    private async Task<(JamaTestingInventory Inventory, List<JsonElement> Items)> ReadTestingInventoryAsync(
        int projectId, List<JamaSchemaIssue> issues, CancellationToken ct)
    {
        var nodes = new List<JamaTestingNode>();
        var reads = new List<JamaTestingRead>();
        var shapes = new Dictionary<string, HashSet<string>>();
        var items = new List<JsonElement>();

        async Task<List<JsonElement>> ReadAsync(string route, string kind, int? parentId, bool requireProject)
        {
            try
            {
                var results = await ReadDraftPagesAsync(route, ct);
                if (requireProject && results.Any(item => GetIntProperty(item, "project") != projectId))
                    throw new InvalidDataException("Testing response contains an unexpected or missing project ID.");
                var responseShapes = new HashSet<string>();
                foreach (var item in results) CollectSchemaShape(item, "$", responseShapes);
                if (!shapes.TryGetValue(kind, out var observed))
                    shapes[kind] = observed = new HashSet<string>();
                observed.UnionWith(responseShapes);
                foreach (var item in results)
                {
                    var fields = item.TryGetProperty("fields", out var value) && value.ValueKind == JsonValueKind.Object
                        ? value : default;
                    var assignee = GetIntProperty(item, "assignedTo") ?? GetIntProperty(fields, "assignedTo");
                    nodes.Add(new JamaTestingNode(kind, item.GetProperty("id").GetInt32(), parentId,
                        GetIntProperty(item, "project"), GetIntProperty(item, "itemType"),
                        kind == "Run" ? GetIntProperty(fields, "testCase") : null,
                        GetIntProperty(item, "testCaseVersionNumber"), GetIntProperty(item, "testCaseCurrentVersionNumber"),
                        assignee.HasValue ? assignee.Value > 0 : null));
                    if (kind != "Group") items.Add(item);
                }
                reads.Add(new JamaTestingRead(route, true, results.Count));
                return results;
            }
            catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidDataException)
            {
                reads.Add(new JamaTestingRead(route, false, null));
                issues.Add(new JamaSchemaIssue($"Testing GET {route}", ex.Message));
                return [];
            }
        }

        var plans = await ReadAsync($"testplans?project={projectId}", "Plan", null, true);
        foreach (var plan in plans)
        {
            ct.ThrowIfCancellationRequested();
            var planId = plan.GetProperty("id").GetInt32();
            var groups = await ReadAsync($"testplans/{planId}/testgroups", "Group", planId, false);
            foreach (var group in groups)
            {
                var groupId = group.GetProperty("id").GetInt32();
                await ReadAsync($"testplans/{planId}/testgroups/{groupId}/testcases", "GroupCase", groupId, false);
            }
            var cycles = await ReadAsync($"testplans/{planId}/testcycles", "Cycle", planId, true);
            foreach (var cycle in cycles)
                await ReadAsync($"testcycles/{cycle.GetProperty("id").GetInt32()}/testruns", "Run",
                    cycle.GetProperty("id").GetInt32(), true);
        }
        issues.Add(new JamaSchemaIssue("Testing write capabilities",
            "Read access and existing data do not establish create permissions or the installed API's request contracts. " +
            "Plan placement/folder discovery and eligible assignees are not verified; no user directory was exported. " +
            "Required fields are indexed only for discovered item types. No plans, cycles, or runs were created."));
        return (new JamaTestingInventory(nodes, reads,
            shapes.ToDictionary(pair => pair.Key, pair => (IReadOnlyList<string>)pair.Value.OrderBy(shape => shape).ToList())), items);
    }
}
