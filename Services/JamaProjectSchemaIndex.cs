namespace TestCaseEditorApp.Services;

public sealed record JamaSchemaField(string Name, string? Label, string? Type, bool? Required, int? PicklistId,
    bool? ReadOnly = null, bool? ReadOnlyAllowApiOverwrite = null, string? TextType = null);
public sealed record JamaSchemaType(int Id, string? Name, string? Display, IReadOnlyList<JamaSchemaField> Fields,
    string? Category = null, string? TypeKey = null);
public sealed record JamaSchemaNode(int Id, int? ItemType, int? ChildItemType, int? ParentId);
public sealed record JamaSchemaRelationship(int Id, string? Name);
public sealed record JamaSchemaPicklistOption(int Id, string? Name, bool? IsDefault);
public sealed record JamaSchemaPicklist(int Id, IReadOnlyList<JamaSchemaPicklistOption> Options);
public sealed record JamaSchemaIssue(string Section, string Message);
public sealed record JamaTestingRead(string Route, bool Complete, int? Count);
public sealed record JamaTestingNode(string Kind, int Id, int? ParentId, int? ProjectId, int? ItemType,
    int? TestCaseId, int? TestCaseVersion, int? CurrentTestCaseVersion, bool? HasAssignee);
public sealed record JamaTestingInventory(
    IReadOnlyList<JamaTestingNode> Nodes,
    IReadOnlyList<JamaTestingRead> Reads,
    IReadOnlyDictionary<string, IReadOnlyList<string>> ObservedResponseShapes);
public sealed record JamaProjectSchemaIndex(
    int ProjectId,
    DateTime CapturedUtc,
    IReadOnlyList<JamaSchemaType> ItemTypes,
    IReadOnlyList<JamaSchemaNode> Structure,
    IReadOnlyList<JamaSchemaRelationship> RelationshipTypes,
    IReadOnlyList<JamaSchemaPicklist> Picklists,
    IReadOnlyDictionary<string, IReadOnlyList<string>> ObservedFieldShapes,
    IReadOnlyList<JamaSchemaIssue> Issues,
    JamaTestingInventory? Testing = null);
