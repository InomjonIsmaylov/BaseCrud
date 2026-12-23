using System.Diagnostics.CodeAnalysis;
using BaseCrud.Expressions;

namespace BaseCrud.PrimeNg;

public class PrimeNgExtensions
{
    /// <summary>Unknown match modes fall back to <see cref="ExpressionConstraintsEnum.Equals"/>.</summary>
    public static ExpressionConstraintsEnum ConvertToConstraintsEnum(string constraint)
        => TryConvertToConstraintsEnum(constraint, out ExpressionConstraintsEnum? result)
            ? result
            : ExpressionConstraintsEnum.Equals;

    /// <summary>
    /// Maps a PrimeNG match mode to a constraint. A missing (null) match mode means equals;
    /// an unrecognized one returns <see langword="false"/>.
    /// </summary>
    public static bool TryConvertToConstraintsEnum(
        string? matchMode,
        [NotNullWhen(true)] out ExpressionConstraintsEnum? constraint)
    {
        constraint = matchMode switch
        {
            null or "equals" or "is" => ExpressionConstraintsEnum.Equals,
            "notEquals" or "isNot" => ExpressionConstraintsEnum.NotEquals,
            "dateIs" => ExpressionConstraintsEnum.DateIs,
            "dateIsNot" => ExpressionConstraintsEnum.DateIsNot,
            "startsWith" => ExpressionConstraintsEnum.StartsWith,
            "contains" => ExpressionConstraintsEnum.Contains,
            "endsWith" => ExpressionConstraintsEnum.EndsWith,
            "in" => ExpressionConstraintsEnum.In,
            "notIn" => ExpressionConstraintsEnum.NotIn,
            "lessThan" or "lt" => ExpressionConstraintsEnum.LessThan,
            "lessThanOrEqual" or "lte" => ExpressionConstraintsEnum.LessThanOrEqual,
            "greaterThan" or "gt" => ExpressionConstraintsEnum.GreaterThan,
            "greaterThanOrEqual" or "gte" => ExpressionConstraintsEnum.GreaterThanOrEqual,
            "after" => ExpressionConstraintsEnum.After,
            "before" => ExpressionConstraintsEnum.Before,
            "dateAfter" => ExpressionConstraintsEnum.DateAfter,
            "dateBefore" => ExpressionConstraintsEnum.DateBefore,
            _ => null
        };

        return constraint is not null;
    }
}