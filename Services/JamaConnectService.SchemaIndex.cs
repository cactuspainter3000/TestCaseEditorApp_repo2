using System.IO;
using System.Net.Http;
using System.Net;
using System.Text.Json;

namespace TestCaseEditorApp.Services;

public partial class JamaConnectService
{
    public async Task<JamaProjectSchemaIndex> GetProjectSchemaIndexAsync(int projectId, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(projectId);
        await EnsureDraftAuthenticationAsync();
        var types = await ReadDraftPagesAsync($"projects/{projectId}/itemtypes", cancellationToken);
        var items = await ReadDraftPagesAsync($"items?project={projectId}", cancellationToken);
        var relationships = await ReadDraftPagesAsync("relationshiptypes", cancellationToken);
        var issues = new List<JamaSchemaIssue>();
        var testing = await ReadTestingInventoryAsync(projectId, issues, cancellationToken);
        var schemaItems = items.Concat(testing.Items).ToList();
        var indexedTypes = new List<JamaSchemaType>();
        var typeIds = types.Select(type => type.GetProperty("id").GetInt32())
            .Concat(GetDraftProjectTypeIds(schemaItems)).Distinct();
        foreach (var id in typeIds)
        {
            var type = types.SingleOrDefault(type => GetIntProperty(type, "id") == id);
            if (type.ValueKind != JsonValueKind.Object)
            {
                try
                {
                    type = await ReadDraftTypeMetadataAsync(id, cancellationToken);
                }
                catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidDataException)
                {
                    issues.Add(new JamaSchemaIssue($"Item type {id} metadata", ex.Message));
                }
            }
            var fields = new List<JamaSchemaField>();
            try
            {
                var definitions = await ReadSchemaFieldsAsync(id, cancellationToken);
                foreach (var field in definitions)
                {
                    var name = GetStringProperty(field, "fieldName") ?? GetStringProperty(field, "name") ??
                        GetStringProperty(field, "apiName") ?? GetStringProperty(field, "key");
                    if (string.IsNullOrWhiteSpace(name))
                        throw new InvalidDataException($"Item type {id} has a field definition without an API name.");
                    var picklistId = GetIntProperty(field, "pickList") ?? GetIntProperty(field, "picklist") ??
                        GetIntProperty(field, "pickListId") ?? GetIntProperty(field, "picklistId");
                    if (picklistId == null && name.StartsWith("PL$", StringComparison.OrdinalIgnoreCase) &&
                        int.TryParse(name.AsSpan(3), out var parsedPicklistId))
                        picklistId = parsedPicklistId;
                    fields.Add(new JamaSchemaField(name, GetStringProperty(field, "label") ?? GetStringProperty(field, "display"),
                        GetStringProperty(field, "fieldType") ?? GetStringProperty(field, "dataType") ?? GetStringProperty(field, "type"),
                        ReadSchemaBoolean(field, "required") ?? ReadSchemaBoolean(field, "isRequired"),
                        picklistId, ReadSchemaBoolean(field, "readOnly"), ReadSchemaBoolean(field, "readOnlyAllowApiOverwrite"),
                        GetStringProperty(field, "textType")));
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidDataException)
            {
                issues.Add(new JamaSchemaIssue($"Item type {id} fields", ex.Message));
            }
            indexedTypes.Add(new JamaSchemaType(id, GetStringProperty(type, "name"), GetStringProperty(type, "display"), fields,
                GetStringProperty(type, "category"), GetStringProperty(type, "typeKey")));
        }

        var shapes = new Dictionary<string, HashSet<string>>();
        foreach (var item in schemaItems)
        {
            if (!item.TryGetProperty("fields", out var fields) || fields.ValueKind != JsonValueKind.Object) continue;
            var typeId = GetIntProperty(item, "itemType");
            foreach (var field in fields.EnumerateObject())
            {
                var key = $"{typeId?.ToString() ?? "unknown"}:{field.Name}";
                if (!shapes.TryGetValue(key, out var values)) shapes[key] = values = new HashSet<string>();
                CollectSchemaShape(field.Value, "$", values);
            }
        }

        var picklists = new List<JamaSchemaPicklist>();
        foreach (var id in indexedTypes.SelectMany(type => type.Fields).Select(field => field.PicklistId)
                     .Where(id => id is > 0).Select(id => id!.Value).Distinct())
        {
            try
            {
                var options = await ReadDraftPagesAsync($"picklists/{id}/options", cancellationToken);
                picklists.Add(new JamaSchemaPicklist(id, options.Select(option => new JamaSchemaPicklistOption(
                    option.GetProperty("id").GetInt32(), GetStringProperty(option, "name"),
                    ReadSchemaBoolean(option, "default") ?? ReadSchemaBoolean(option, "isDefault"))).ToList()));
            }
            catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidDataException)
            {
                issues.Add(new JamaSchemaIssue($"Picklist {id}", ex.Message));
            }
        }
        issues.Add(new JamaSchemaIssue("Relationship rules", "Project-specific relationship rules were not retrieved; relationship types alone do not prove a link is permitted."));
        return new JamaProjectSchemaIndex(projectId, DateTime.UtcNow, indexedTypes,
            items.Select(item => new JamaSchemaNode(item.GetProperty("id").GetInt32(), GetIntProperty(item, "itemType"),
                GetIntProperty(item, "childItemType"), GetSchemaParentId(item))).ToList(),
            relationships.Select(item => new JamaSchemaRelationship(item.GetProperty("id").GetInt32(), GetStringProperty(item, "name"))).ToList(),
            picklists,
            shapes.ToDictionary(pair => pair.Key, pair => (IReadOnlyList<string>)pair.Value.OrderBy(s => s).ToList()), issues,
            testing.Inventory);
    }

    private async Task<List<JsonElement>> ReadSchemaFieldsAsync(int itemTypeId, CancellationToken ct)
    {
        const int pageSize = 50;
        var fields = new List<JsonElement>();
        var pages = new HashSet<string>();
        while (true)
        {
            using var response = await _httpClient.GetAsync(
                $"{_baseUrl}/rest/v1/itemtypes/{itemTypeId}/fields?startAt={fields.Count}&maxResults={pageSize}", ct);
            if (fields.Count == 0 && response.StatusCode is HttpStatusCode.MethodNotAllowed or HttpStatusCode.NotFound or HttpStatusCode.NotImplemented)
                return await ReadEmbeddedSchemaFieldsAsync(itemTypeId, ct);
            response.EnsureSuccessStatusCode();
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            if (!doc.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
                throw new InvalidDataException("Field metadata response is not a list.");
            var count = data.GetArrayLength();
            if (count > 0 && !pages.Add(data.GetRawText()))
                throw new InvalidDataException("Field metadata pagination repeated a page.");
            fields.AddRange(data.EnumerateArray().Select(field => field.Clone()));
            if (doc.RootElement.TryGetProperty("meta", out var meta) &&
                meta.TryGetProperty("pageInfo", out var page) &&
                page.TryGetProperty("totalResults", out var total))
            {
                if (fields.Count >= total.GetInt32()) return fields;
                if (count == 0) throw new InvalidDataException("Field metadata pagination ended prematurely.");
            }
            else if (count < pageSize) return fields;
            if (fields.Count > 10000) throw new InvalidDataException("Field metadata pagination exceeded the safety limit.");
        }
    }

    private async Task<List<JsonElement>> ReadEmbeddedSchemaFieldsAsync(int itemTypeId, CancellationToken ct)
    {
        using var response = await _httpClient.GetAsync($"{_baseUrl}/rest/v1/itemtypes/{itemTypeId}", ct);
        response.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        if (!TryExtractFieldsPayloadFromItemType(doc.RootElement, out var fieldsJson))
            throw new InvalidDataException($"Item type {itemTypeId} did not expose field definitions in its metadata.");
        using var fields = JsonDocument.Parse(fieldsJson);
        return fields.RootElement.GetProperty("data").EnumerateArray().Select(field => field.Clone()).ToList();
    }

    private static bool? ReadSchemaBoolean(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? value.GetBoolean() : null;

    private static int? GetSchemaParentId(JsonElement item) =>
        item.TryGetProperty("location", out var location) && location.ValueKind == JsonValueKind.Object &&
        location.TryGetProperty("parent", out var parent) && parent.ValueKind == JsonValueKind.Object
            ? GetIntProperty(parent, "item") : null;

    private static void CollectSchemaShape(JsonElement value, string path, HashSet<string> shapes)
    {
        shapes.Add($"{path}: {value.ValueKind}");
        if (value.ValueKind == JsonValueKind.Object)
            foreach (var property in value.EnumerateObject())
                CollectSchemaShape(property.Value, $"{path}.{property.Name}", shapes);
        else if (value.ValueKind == JsonValueKind.Array)
            foreach (var entry in value.EnumerateArray())
                CollectSchemaShape(entry, $"{path}[]", shapes);
    }
}
