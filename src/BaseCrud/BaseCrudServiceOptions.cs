using System.Reflection;

namespace BaseCrud;

/// <summary>
/// Options for the BaseCrud service.
/// </summary>
public record BaseCrudServiceOptions
{
    /// <summary>
    ///     Assemblies to scan for custom filter expressions and DTO mappings.
    /// </summary>
    public required Assembly[] Assemblies { get; set; }

    /// <summary>
    /// Whether text filters of <c>GetAllAsync</c> ignore case (both sides are lower-cased). Off by default:
    /// the database decides, e.g. PostgreSQL is case-sensitive and SQL Server usually is not.
    /// A single service can override this with <c>IgnoreCaseInTextFilters</c>.
    /// </summary>
    public bool IgnoreCaseInTextFilters { get; set; }
}
