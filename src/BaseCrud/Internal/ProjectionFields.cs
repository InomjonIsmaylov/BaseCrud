using System.Reflection;
using System.Text.Json.Serialization;

namespace BaseCrud.Internal;

/// <summary>
/// Fields a DTO projection (<c>e => new Dto { Name = e.Nav.Name, ... }</c>) assigns, with the entity
/// expression behind each one, so a client can filter and sort by the names it sees in the response.
/// </summary>
/// <remarks>
/// Only single values (text, numbers, dates, enums, ...) are included. Collections, nested objects and
/// members hidden from JSON with <c>[JsonIgnore]</c> are left out and stay unknown fields.
/// </remarks>
internal sealed class ProjectionFields
{
    private static readonly HashSet<Type> ScalarTypes =
    [
        typeof(string), typeof(decimal), typeof(Guid), typeof(DateTime), typeof(DateTimeOffset),
        typeof(DateOnly), typeof(TimeOnly), typeof(TimeSpan)
    ];

    private readonly Dictionary<string, Expression> _exact = new(StringComparer.Ordinal);

    // A null value marks a name that is ambiguous when case is ignored.
    private readonly Dictionary<string, Expression?> _ignoreCase = new(StringComparer.OrdinalIgnoreCase);

    public ProjectionFields(LambdaExpression projection)
    {
        if (projection.Body is not MemberInitExpression init)
            return;

        foreach (MemberAssignment assignment in init.Bindings.OfType<MemberAssignment>())
        {
            if (!IsScalar(assignment.Expression.Type) || IsHiddenFromJson(assignment.Member))
                continue;

            string name = assignment.Member.Name;
            _exact[name] = assignment.Expression;
            _ignoreCase[name] = _ignoreCase.ContainsKey(name) ? null : assignment.Expression;
        }
    }

    public Expression? Resolve(string name)
        => _exact.GetValueOrDefault(name) ?? _ignoreCase.GetValueOrDefault(name);

    private static bool IsScalar(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;

        return type.IsPrimitive || type.IsEnum || ScalarTypes.Contains(type);
    }

    private static bool IsHiddenFromJson(MemberInfo member)
        => member.GetCustomAttributes(inherit: true).Any(a =>
            a is JsonIgnoreAttribute { Condition: JsonIgnoreCondition.Always }
            || a.GetType().FullName == "Newtonsoft.Json.JsonIgnoreAttribute");
}
