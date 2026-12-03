using BaseCrud.Entities;

namespace Tester;

/// <summary>
/// Intentionally has no <c>IDtoMapping&lt;Model, UnmappedDto&gt;</c> so registry lookups fail.
/// </summary>
public sealed class UnmappedDto : IDataTransferObject<Model>
{
    public int Id { get; set; }
    public string? Name { get; set; }
}