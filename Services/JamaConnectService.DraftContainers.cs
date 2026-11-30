using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace TestCaseEditorApp.Services;

public partial class JamaConnectService
{
    public async Task<JamaContainerCreationOptions> GetDraftContainerCreationOptionsAsync(int projectId,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(projectId);
        await EnsureDraftAuthenticationAsync();
        var types = await ReadDraftPagesAsync($"projects/{projectId}/itemtypes", cancellationToken);
        var items = await ReadDraftPagesAsync($"items?project={projectId}", cancellationToken);
        var categories = types.ToDictionary(type => type.GetProperty("id").GetInt32(),
            type => GetStringProperty(type, "category"));
        var byId = items.ToDictionary(item => item.GetProperty("id").GetInt32());
        var parents = new List<JamaDraftOption> { new(0, "Project root") };
        parents.AddRange(items.Where(item =>
                categories.TryGetValue(GetIntProperty(item, "itemType") ?? -1, out var category) &&
                category is "COMPONENT" or "SET" or "SECTION")
            .Select(item => new JamaDraftOption(item.GetProperty("id").GetInt32(), GetDraftItemPath(item, byId),
                GetIntProperty(item, "childItemType"))));
        var kinds = new List<JamaContainerKind>();
        foreach (var type in types.Where(type => GetStringProperty(type, "category") is "SET" or "SECTION"))
        {
            var id = type.GetProperty("id").GetInt32();
            var category = GetStringProperty(type, "category")!;
            var definitions = await ReadSchemaFieldsAsync(id, cancellationToken);
            var required = definitions.Where(field => ReadSchemaBoolean(field, "required") == true &&
                ReadSchemaBoolean(field, "readOnly") != true).ToList();
            var extra = required.Where(field => GetStringProperty(field, "name") is not ("name" or "setKey")).ToList();
            if (extra.Count > 1 || extra.Any(field => GetStringProperty(field, "fieldType") != "LOOKUP"))
                throw new InvalidDataException($"Container type {id} requires additional fields that this creation screen cannot supply.");
            string? lookupName = null;
            var options = new List<JamaDraftOption>();
            if (extra.Count == 1)
            {
                lookupName = GetStringProperty(extra[0], "name");
                var picklistId = GetIntProperty(extra[0], "pickList");
                if (string.IsNullOrWhiteSpace(lookupName) || picklistId is not > 0)
                    throw new InvalidDataException($"Container type {id} has a required lookup without a readable picklist.");
                var lookup = await ReadDraftPagesAsync($"picklists/{picklistId}/options", cancellationToken);
                options.AddRange(lookup.Select(option => new JamaDraftOption(option.GetProperty("id").GetInt32(),
                    GetStringProperty(option, "name") ?? throw new InvalidDataException("A required picklist option has no name."))));
                if (options.Count == 0) throw new InvalidDataException($"Container type {id} has no available required lookup options.");
            }
            var lookupLabel = extra.Count == 1 ? GetStringProperty(extra[0], "label") : null;
            kinds.Add(new JamaContainerKind(id, GetStringProperty(type, "display") ?? category, category, lookupName, options, lookupLabel));
        }
        return new JamaContainerCreationOptions(parents, kinds);
    }

    public async Task<int> CreateDraftContainerAsync(JamaCreateContainerRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Name);
        if (request.ParentId < 0 || request.TestCaseTypeId <= 0)
            throw new InvalidOperationException("Choose a parent and Test Case type explicitly.");
        await ValidateStructuredTestCaseTypeAsync(request.ProjectId, request.TestCaseTypeId, cancellationToken);
        var options = await GetDraftContainerCreationOptionsAsync(request.ProjectId, cancellationToken);
        var parent = options.Parents.SingleOrDefault(option => option.Id == request.ParentId)
            ?? throw new InvalidOperationException("The selected parent no longer belongs to this project.");
        var kind = options.Kinds.SingleOrDefault(option => option.Id == request.ContainerTypeId)
            ?? throw new InvalidOperationException("The selected container type is no longer available.");
        if (parent.ChildItemType != null && parent.ChildItemType != request.TestCaseTypeId)
            throw new InvalidOperationException("The selected parent accepts a different item type.");
        if (kind.Category == "SET" && string.IsNullOrWhiteSpace(request.SetKey))
            throw new InvalidOperationException("A set key is required.");
        if (kind.RequiredLookupField != request.LookupField ||
            (kind.RequiredLookupField != null && !kind.RequiredLookupOptions.Any(option => option.Id == request.LookupOptionId)) ||
            (kind.RequiredLookupField == null && request.LookupOptionId != null))
            throw new InvalidOperationException("Choose a valid value for the required container field.");

        var fields = new Dictionary<string, object> { ["name"] = request.Name.Trim() };
        if (kind.Category == "SET") fields["setKey"] = request.SetKey!.Trim();
        if (kind.RequiredLookupField != null) fields[kind.RequiredLookupField] = request.LookupOptionId!.Value;
        var body = new Dictionary<string, object>
        {
            ["project"] = request.ProjectId, ["itemType"] = request.ContainerTypeId,
            ["childItemType"] = request.TestCaseTypeId, ["fields"] = fields
        };
        if (request.ParentId != 0) body["location"] = new { parent = request.ParentId };
        using var content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        using var response = await _httpClient.PostAsync($"{_baseUrl}/rest/v1/items", content, cancellationToken);
        await RequireDraftSuccessAsync(response, cancellationToken);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        var root = document.RootElement;
        var id = root.TryGetProperty("meta", out var meta) ? GetIntProperty(meta, "id") : null;
        id ??= GetIntProperty(root, "id");
        if (id is not > 0) throw new InvalidDataException("Jama did not return a created container ID. Inspect the selected parent before retrying.");
        return id.Value;
    }
}
