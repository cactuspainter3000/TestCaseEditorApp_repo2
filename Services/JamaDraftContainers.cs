namespace TestCaseEditorApp.Services;

public sealed record JamaContainerKind(int Id, string Name, string Category, string? RequiredLookupField,
    IReadOnlyList<JamaDraftOption> RequiredLookupOptions, string? RequiredLookupLabel = null)
{
    public override string ToString() => Name;
}

public sealed record JamaContainerCreationOptions(
    IReadOnlyList<JamaDraftOption> Parents,
    IReadOnlyList<JamaContainerKind> Kinds);

public sealed record JamaCreateContainerRequest(
    int ProjectId, int ParentId, int ContainerTypeId, int TestCaseTypeId,
    string Name, string? SetKey, string? LookupField, int? LookupOptionId);
