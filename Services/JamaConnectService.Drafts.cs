using System.Net;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace TestCaseEditorApp.Services;

public sealed record JamaRequirementTreeItem(int Id, int? ParentId, string Name);

public partial class JamaConnectService
{
    private readonly SemaphoreSlim _draftTokenRefreshLock = new(1, 1);

    public JamaConnectService(string baseUrl, string apiToken, HttpClient httpClient) : this(baseUrl, apiToken)
    {
        _httpClient.Dispose();
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _accessToken = apiToken;
        _httpClient.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", apiToken);
    }

    public JamaConnectService(string baseUrl, string clientId, string clientSecret, HttpClient httpClient)
        : this(baseUrl, clientId, clientSecret, true)
    {
        _httpClient.Dispose();
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
    }

    public async Task<JamaDraftOptions> GetDraftPublicationOptionsAsync(
        int projectId, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(projectId);
        await EnsureDraftAuthenticationAsync();
        var items = await ReadDraftPagesAsync($"items?project={projectId}", cancellationToken);
        var types = await ReadDraftProjectTypesAsync(projectId, cancellationToken, items);
        var relationships = await ReadDraftPagesAsync("relationshiptypes", cancellationToken);
        var caseTypes = types.Where(type =>
                string.Equals(GetStringProperty(type, "category"), "TEST_CASE", StringComparison.OrdinalIgnoreCase))
            .Select(type => new JamaDraftOption(type.GetProperty("id").GetInt32(),
                GetStringProperty(type, "display") ?? "Unnamed case type")).ToList();
        var byId = items.ToDictionary(item => item.GetProperty("id").GetInt32());
        var containers = items.Where(item => item.TryGetProperty("childItemType", out var child) &&
                child.TryGetInt32(out var id) &&
                caseTypes.Any(type => type.Id == id))
            .Select(item => new JamaDraftOption(item.GetProperty("id").GetInt32(),
                GetDraftItemPath(item, byId),
                item.GetProperty("childItemType").GetInt32())).ToList();
        return new JamaDraftOptions(caseTypes, containers, relationships.Select(type =>
            new JamaDraftOption(type.GetProperty("id").GetInt32(), GetStringProperty(type, "name") ?? "Unnamed relationship")).ToList());
    }

    public async Task<IReadOnlyList<JamaRequirementTreeItem>> GetRequirementTreeItemsAsync(
        int projectId, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(projectId);
        await EnsureDraftAuthenticationAsync();
        var items = await ReadDraftPagesAsync($"items?project={projectId}", cancellationToken);
        return items.Select(item =>
        {
            var id = item.GetProperty("id").GetInt32();
            var name = item.TryGetProperty("fields", out var fields) && fields.ValueKind == JsonValueKind.Object
                ? GetStringProperty(fields, "name") : null;
            return new JamaRequirementTreeItem(id, GetSchemaParentId(item),
                string.IsNullOrWhiteSpace(name) ? $"Item {id}" : name);
        }).ToList();
    }

    private async Task<List<JsonElement>> ReadDraftProjectTypesAsync(int projectId, CancellationToken ct,
        IReadOnlyList<JsonElement>? projectItems = null)
    {
        var types = await ReadDraftPagesAsync($"projects/{projectId}/itemtypes", ct);
        for (var index = 0; index < types.Count; index++)
        {
            if (!string.IsNullOrWhiteSpace(GetStringProperty(types[index], "category"))) continue;
            types[index] = await ReadDraftTypeMetadataAsync(types[index].GetProperty("id").GetInt32(), ct);
        }
        if (projectItems != null)
        {
            var knownIds = types.Select(type => type.GetProperty("id").GetInt32()).ToHashSet();
            foreach (var id in GetDraftProjectTypeIds(projectItems).Where(id => !knownIds.Contains(id)))
                types.Add(await ReadDraftTypeMetadataAsync(id, ct));
        }
        return types;
    }

    private static IEnumerable<int> GetDraftProjectTypeIds(IReadOnlyList<JsonElement> items) =>
        items.SelectMany(item => new[] { GetIntProperty(item, "itemType"), GetIntProperty(item, "childItemType") })
            .OfType<int>().Where(id => id > 0).Distinct();

    private async Task<JsonElement> ReadDraftTypeMetadataAsync(int id, CancellationToken ct)
    {
        using var response = await GetDraftReadResponseAsync($"itemtypes/{id}", ct);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        if (!document.RootElement.TryGetProperty("data", out var detail) ||
            detail.ValueKind != JsonValueKind.Object || GetIntProperty(detail, "id") != id)
            throw new InvalidDataException($"Jama returned invalid metadata for item type {id}.");
        return detail.Clone();
    }

    private static string GetDraftItemPath(JsonElement item, IReadOnlyDictionary<int, JsonElement> byId)
    {
        var names = new List<string>();
        var seen = new HashSet<int>();
        while (true)
        {
            var id = item.GetProperty("id").GetInt32();
            if (!seen.Add(id)) throw new InvalidDataException("Jama returned a cyclic project hierarchy.");
            var name = item.TryGetProperty("fields", out var fields) ? GetStringProperty(fields, "name") : null;
            names.Add(string.IsNullOrWhiteSpace(name) ? $"Item {id}" : name);
            var parent = GetSchemaParentId(item);
            if (parent == null) break;
            if (!byId.TryGetValue(parent.Value, out item))
                throw new InvalidDataException("Jama project hierarchy is incomplete; reload destinations.");
        }
        names.Reverse();
        return string.Join(" > ", names);
    }

    public async Task ValidateStructuredTestCaseTypeAsync(int projectId, int itemTypeId, CancellationToken cancellationToken = default)
    {
        await EnsureDraftAuthenticationAsync();
        var types = await ReadDraftProjectTypesAsync(projectId, cancellationToken);
        var type = types.SingleOrDefault(type => GetIntProperty(type, "id") == itemTypeId);
        if (type.ValueKind != JsonValueKind.Object)
        {
            var items = await ReadDraftPagesAsync($"items?project={projectId}", cancellationToken);
            if (GetDraftProjectTypeIds(items).Contains(itemTypeId))
                type = await ReadDraftTypeMetadataAsync(itemTypeId, cancellationToken);
        }
        if (type.ValueKind != JsonValueKind.Object ||
            !string.Equals(GetStringProperty(type, "category"), "TEST_CASE", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The selected item type is not a Jama Test Case in this project.");
        var fields = await ReadSchemaFieldsAsync(itemTypeId, cancellationToken);
        var stepField = fields.SingleOrDefault(field =>
            GetStringProperty(field, "name") == "testCaseSteps" &&
            GetStringProperty(field, "fieldType") == "STEPS");
        if (stepField.ValueKind != JsonValueKind.Object || ReadSchemaBoolean(stepField, "readOnly") != false)
            throw new InvalidOperationException("The selected Test Case type does not expose a writable structured Steps field.");
    }

    public async Task<int> CreateStructuredDraftTestCaseAsync(int projectId, int containerId, int itemTypeId,
        string name, string description, IReadOnlyList<JamaDraftStep> steps, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(steps);
        if (steps.Count == 0 || steps.Any(step => string.IsNullOrWhiteSpace(step.Action) || string.IsNullOrWhiteSpace(step.ExpectedResult)))
            throw new InvalidDataException("A Test Case requires structured steps with an action and expected result.");
        await ValidateStructuredTestCaseTypeAsync(projectId, itemTypeId, cancellationToken);
        await ValidateDraftDestinationAsync(projectId, containerId, itemTypeId, [], cancellationToken);
        var body = new
        {
            project = projectId, itemType = itemTypeId, location = new { parent = containerId },
            fields = new
            {
                name,
                description = $"<pre>{WebUtility.HtmlEncode(description)}</pre>",
                testCaseSteps = steps.Select(step => new
                {
                    action = WebUtility.HtmlEncode(step.Action),
                    expectedResult = WebUtility.HtmlEncode(step.ExpectedResult),
                    notes = WebUtility.HtmlEncode(step.Notes)
                })
            }
        };
        using var content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        using var response = await _httpClient.PostAsync($"{_baseUrl}/rest/v1/items", content, cancellationToken);
        await RequireDraftSuccessAsync(response, cancellationToken);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        var root = document.RootElement;
        var id = root.TryGetProperty("meta", out var meta) ? GetIntProperty(meta, "id") : null;
        id ??= GetIntProperty(root, "id");
        if (id is not > 0) throw new InvalidDataException("Jama did not return a created item ID. Inspect the destination before retrying.");
        return id.Value;
    }

    public async Task ValidateExistingDraftTestCaseAsync(int projectId, int containerId, int itemTypeId,
        int testCaseId, CancellationToken cancellationToken = default)
    {
        await EnsureDraftAuthenticationAsync();
        var item = await ReadDraftItemAsync(testCaseId, cancellationToken);
        if (GetIntProperty(item, "project") != projectId || GetIntProperty(item, "itemType") != itemTypeId ||
            GetSchemaParentId(item) != containerId)
            throw new InvalidOperationException("The previously created Jama item does not match the previewed Test Case type and destination. Inspect it before resuming.");
    }

    public async Task ValidateDraftDestinationAsync(int projectId, int containerId, int itemTypeId,
        IReadOnlyList<int> requirementIds, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(projectId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(containerId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(itemTypeId);
        await EnsureDraftAuthenticationAsync();
        var container = await ReadDraftItemAsync(containerId, cancellationToken);
        if (GetIntProperty(container, "project") != projectId ||
            GetIntProperty(container, "childItemType") != itemTypeId)
            throw new InvalidOperationException("The selected set no longer belongs to this project or accepts this item type.");
        foreach (var id in requirementIds.Distinct())
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id);
            var requirement = await ReadDraftItemAsync(id, cancellationToken);
            if (GetIntProperty(requirement, "project") != projectId)
                throw new InvalidOperationException($"Requirement item {id} does not belong to the selected Jama project.");
        }
    }

    public async Task<int> CreateDraftTestCaseAsync(int projectId, int containerId, int itemTypeId,
        string name, string description, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        await ValidateDraftDestinationAsync(projectId, containerId, itemTypeId, [], cancellationToken);
        var body = new
        {
            project = projectId, itemType = itemTypeId, location = new { parent = containerId },
            fields = new
            {
                name,
                description = $"<pre>{WebUtility.HtmlEncode(description)}</pre>"
            }
        };
        using var content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        // Never retry a creation or fall back to another destination.
        using var response = await _httpClient.PostAsync($"{_baseUrl}/rest/v1/items", content, cancellationToken);
        await RequireDraftSuccessAsync(response, cancellationToken);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        var root = document.RootElement;
        var id = root.TryGetProperty("meta", out var meta) ? GetIntProperty(meta, "id") : null;
        id ??= GetIntProperty(root, "id");
        if (id is not > 0)
            throw new InvalidDataException("Jama did not return a created item ID. Inspect the destination before retrying.");
        return id.Value;
    }

    public async Task LinkDraftTestCaseAsync(int projectId, int requirementId, int testCaseId,
        int relationshipTypeId, CancellationToken cancellationToken = default)
    {
        await EnsureDraftAuthenticationAsync();
        foreach (var id in new[] { requirementId, testCaseId })
        {
            var item = await ReadDraftItemAsync(id, cancellationToken);
            if (GetIntProperty(item, "project") != projectId)
                throw new InvalidOperationException("Cannot create a relationship across different Jama projects.");
        }
        var types = await ReadDraftPagesAsync("relationshiptypes", cancellationToken);
        if (!types.Any(type => GetIntProperty(type, "id") == relationshipTypeId))
            throw new InvalidOperationException("The selected relationship type is no longer available.");
        var existing = await ReadDraftPagesAsync($"items/{requirementId}/downstreamrelationships", cancellationToken);
        if (existing.Any(link => GetIntProperty(link, "toItem") == testCaseId &&
            GetIntProperty(link, "relationshipType") == relationshipTypeId))
            return;
        using var content = new StringContent(JsonSerializer.Serialize(new
        {
            fromItem = requirementId, toItem = testCaseId, relationshipType = relationshipTypeId
        }), Encoding.UTF8, "application/json");
        using var response = await _httpClient.PostAsync($"{_baseUrl}/rest/v1/relationships", content, cancellationToken);
        await RequireDraftSuccessAsync(response, cancellationToken);
    }

    private async Task<JsonElement> ReadDraftItemAsync(int itemId, CancellationToken ct)
    {
        using var response = await _httpClient.GetAsync($"{_baseUrl}/rest/v1/items/{itemId}", ct);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        return document.RootElement.GetProperty("data").Clone();
    }

    private async Task EnsureDraftAuthenticationAsync()
    {
        if (!await EnsureAccessTokenAsync())
            throw new InvalidOperationException("Jama authentication failed. No draft changes were attempted.");
    }

    private static async Task RequireDraftSuccessAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (!response.IsSuccessStatusCode)
        {
            var detail = await response.Content.ReadAsStringAsync(ct);
            throw new HttpRequestException($"Jama returned {(int)response.StatusCode} ({response.ReasonPhrase}): {detail}");
        }
    }

    private async Task<List<JsonElement>> ReadDraftPagesAsync(string route, CancellationToken ct)
    {
        var result = new List<JsonElement>();
        var seenIds = new HashSet<int>();
        const int pageSize = 50;
        while (true)
        {
            var separator = route.Contains('?') ? '&' : '?';
            using var response = await GetDraftReadResponseAsync(
                $"{route}{separator}startAt={result.Count}&maxResults={pageSize}", ct);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            if (document.RootElement.ValueKind != JsonValueKind.Object ||
                !document.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
                throw new InvalidDataException($"Jama returned a non-list response for {route}.");
            var count = data.GetArrayLength();
            foreach (var item in data.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("id", out var id) ||
                    id.ValueKind != JsonValueKind.Number || !id.TryGetInt32(out var itemId) || itemId <= 0)
                    throw new InvalidDataException($"Jama returned an invalid item ID for {route}.");
                if (!seenIds.Add(itemId))
                    throw new InvalidDataException("Jama returned repeated pages or duplicate item IDs.");
                result.Add(item.Clone());
            }
            if (document.RootElement.TryGetProperty("meta", out var meta) &&
                meta.ValueKind == JsonValueKind.Object &&
                meta.TryGetProperty("pageInfo", out var info) && info.ValueKind == JsonValueKind.Object &&
                info.TryGetProperty("totalResults", out var total))
            {
                if (total.ValueKind != JsonValueKind.Number || !total.TryGetInt32(out var totalCount) || totalCount < result.Count)
                    throw new InvalidDataException($"Jama returned invalid pagination totals for {route}.");
                if (result.Count == totalCount) return result;
                if (count == 0) throw new InvalidDataException("Jama pagination ended before all results were returned.");
            }
            else if (count < pageSize) return result;
        }
    }

    private async Task<HttpResponseMessage> GetDraftReadResponseAsync(string route, CancellationToken ct)
    {
        var token = _accessToken;
        var response = await _httpClient.GetAsync($"{_baseUrl}/rest/v1/{route}", ct);
        if (response.StatusCode == HttpStatusCode.Unauthorized && _isOAuth)
        {
            response.Dispose();
            await _draftTokenRefreshLock.WaitAsync(ct);
            try
            {
                if (string.IsNullOrEmpty(_accessToken) || _accessToken == token)
                {
                    if (!await RefreshExpiredTokenAsync())
                        throw new HttpRequestException(
                            $"Jama authorization refresh failed while reading {route}.", null, HttpStatusCode.Unauthorized);
                }
            }
            finally { _draftTokenRefreshLock.Release(); }
            response = await _httpClient.GetAsync($"{_baseUrl}/rest/v1/{route}", ct);
        }
        if (!response.IsSuccessStatusCode)
        {
            var status = response.StatusCode;
            response.Dispose();
            throw new HttpRequestException($"Jama returned {(int)status} ({status}) while reading {route}.", null, status);
        }
        return response;
    }
}
