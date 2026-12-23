using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using BaseCrud.Internal;

namespace BaseCrud.Expressions;

public class ExpressionBuilder<TEntity>
{
    private readonly ParameterExpression _parameterExpression = Expression.Parameter(typeof(TEntity), "e");

    private readonly Type _entityType = typeof(TEntity);

    public Expression<Func<TEntity, bool>> BuildFilterExpression(
        string propertyName,
        ExpressionConstraintsEnum constraint,
        object? filterValue)
    {
        ArgumentNullException.ThrowIfNull(filterValue, nameof(filterValue));

        PropertyInfo prop = ResolvePropertyOrThrow(propertyName);

        // ReSharper disable once ConvertIfStatementToReturnStatement
        if (CustomPropertyFilteringDefined(prop, filterValue, constraint, out Expression<Func<TEntity, bool>>? result))
        {
            return result;
        }

        return DefaultPropertyFiltering(prop, constraint, filterValue);
    }

    /// <summary>
    /// Resolves a field name to a public instance property of <typeparamref name="TEntity"/>, ignoring case.
    /// An exact-case match wins; a name matching several properties only case-insensitively does not resolve.
    /// </summary>
    public bool TryResolveProperty(string propertyName, [NotNullWhen(true)] out PropertyInfo? property)
    {
        property = PropertyNameResolver.Resolve(_entityType, propertyName);

        return property is not null;
    }

    /// <summary>Whether a value-less rule named <paramref name="ruleName"/> is registered for <typeparamref name="TEntity"/>.</summary>
    public bool HasRule(string ruleName)
        => CustomFilterExpressionsHandler.GetRule(_entityType, ruleName) is not null;

    /// <summary>Whether a rule taking a filter value named <paramref name="ruleName"/> is registered for <typeparamref name="TEntity"/>.</summary>
    public bool HasRuleFilter(string ruleName)
        => CustomFilterExpressionsHandler.GetTypedRule(_entityType, ruleName) is not null;

    private PropertyInfo ResolvePropertyOrThrow(string propertyName)
        => TryResolveProperty(propertyName, out PropertyInfo? property)
            ? property
            : throw new ArgumentException($"Property {propertyName} not found in {typeof(TEntity).Name}");

    public Expression<Func<TEntity, bool>> BuildRuleExpression(string ruleName)
    {
        RulePredicateExpression? rule = CustomFilterExpressionsHandler.GetRule(_entityType, ruleName);

        if (rule is null)
            throw new InvalidOperationException(
                $"Rule with the name {ruleName} not defined for an entity of type {_entityType.Name}");

        Expression<Func<TEntity, bool>> actual = Expression.Lambda<Func<TEntity, bool>>(
            rule.Body,
            rule.EntityParam
        );

        return actual;
    }

    public Expression<Func<TEntity, bool>> BuildRuleFilterExpression(string ruleName, object? filterValue)
    {
        ArgumentNullException.ThrowIfNull(filterValue, nameof(filterValue));
        
        RulePredicateExpressionWithFilterParam? ruleTyped =
            CustomFilterExpressionsHandler.GetTypedRule(_entityType, ruleName);

        if (ruleTyped is null)
            throw new InvalidOperationException(
                $"Rule filter with the name {ruleName} not defined for an entity of type {_entityType.Name}");

        ConstantExpression filterExpression = ConvertedConstant(filterValue, ruleTyped.FilterParam.Type, $"rule filter {ruleName}");

        return Inline(ruleTyped.Body, ruleTyped.EntityParam, ruleTyped.FilterParam, filterExpression);
    }

    /// <remarks>
    /// Inlines the predicate instead of using <see cref="Expression.Invoke(Expression, Expression[])"/>:
    /// EF Core cannot translate member access on an invoked lambda's parameter (e.g. <c>range.From</c>).
    /// </remarks>
    private Expression<Func<TEntity, bool>> Inline(
        Expression body,
        ParameterExpression entityParam,
        ParameterExpression filterParam,
        ConstantExpression filterValue)
    {
        Expression inlined = new ParameterReplacer(new Dictionary<ParameterExpression, Expression>
        {
            [entityParam] = _parameterExpression,
            [filterParam] = filterValue
        }).Visit(body);

        return Expression.Lambda<Func<TEntity, bool>>(inlined, _parameterExpression);
    }

    private sealed class ParameterReplacer(Dictionary<ParameterExpression, Expression> replacements) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node)
            => replacements.GetValueOrDefault(node) ?? base.VisitParameter(node);
    }

    public Expression<Func<TEntity, object>> BuildSortExpression(string propertyName)
    {
        MemberExpression property = Expression.Property(_parameterExpression, ResolvePropertyOrThrow(propertyName));

        return Expression.Lambda<Func<TEntity, object>>(Expression.Convert(property, typeof(object)), _parameterExpression);
    }

    private bool CustomPropertyFilteringDefined(
        PropertyInfo prop,
        object filterValue,
        ExpressionConstraintsEnum constraint,
        [NotNullWhen(true)] out Expression<Func<TEntity, bool>>? result
    )
    {
        PredicateExpressionWith2Params? expressionWith2Params =
            CustomFilterExpressionsHandler.GetExpression(_entityType, prop, constraint);

        if (expressionWith2Params is null)
        {
            result = null;

            return false;
        }

        ConstantExpression filterExpression =
            ConvertedConstant(filterValue, expressionWith2Params.FilterParam.Type, $"property {prop.Name}");

        result = Inline(
            expressionWith2Params.Body,
            expressionWith2Params.EntityParam,
            expressionWith2Params.FilterParam,
            filterExpression);

        return true;
    }

    private Expression<Func<TEntity, bool>> DefaultPropertyFiltering(PropertyInfo prop, ExpressionConstraintsEnum constraint,
        object filterValue)
    {
        MemberExpression property = Expression.Property(_parameterExpression, prop);

        Type type = prop.PropertyType;

        ConstantExpression Constant() => ConvertedConstant(filterValue, type, $"property {prop.Name}");

        Expression expression;

        try
        {
            switch (constraint.Name)
            {
                case nameof(ExpressionConstraintsEnum.StartsWith):
                    expression = Expression.Call(property, "StartsWith", null, Constant());
                    break;
                case nameof(ExpressionConstraintsEnum.EndsWith):
                    expression = Expression.Call(property, "EndsWith", null, Constant());
                    break;
                case nameof(ExpressionConstraintsEnum.Contains):
                    expression = Expression.Call(property, "Contains", null, Constant());
                    break;
                case nameof(ExpressionConstraintsEnum.Equals):
                    expression = Expression.Equal(property, Constant());
                    break;
                case nameof(ExpressionConstraintsEnum.NotEquals):
                    expression = Expression.NotEqual(property, Constant());
                    break;
                case nameof(ExpressionConstraintsEnum.GreaterThan):
                    expression = Expression.GreaterThan(property, Constant());
                    break;
                case nameof(ExpressionConstraintsEnum.GreaterThanOrEqual):
                    expression = Expression.GreaterThanOrEqual(property, Constant());
                    break;
                case nameof(ExpressionConstraintsEnum.LessThan):
                    expression = Expression.LessThan(property, Constant());
                    break;
                case nameof(ExpressionConstraintsEnum.LessThanOrEqual):
                    expression = Expression.LessThanOrEqual(property, Constant());
                    break;
                case nameof(ExpressionConstraintsEnum.In):
                    expression = InExpression(property, prop, filterValue);
                    break;
                case nameof(ExpressionConstraintsEnum.NotIn):
                    expression = Expression.Not(InExpression(property, prop, filterValue));
                    break;
                case nameof(ExpressionConstraintsEnum.IsNull):
                    expression = Expression.Equal(property, NullConstant(type));
                    break;
                case nameof(ExpressionConstraintsEnum.IsNotNull):
                    expression = Expression.NotEqual(property, NullConstant(type));
                    break;
                case nameof(ExpressionConstraintsEnum.IsEmpty):
                    expression = Expression.Call(typeof(string), "IsNullOrEmpty", null, property);
                    break;
                case nameof(ExpressionConstraintsEnum.IsNotEmpty):
                    expression = Expression.Not(Expression.Call(typeof(string), "IsNullOrEmpty", null, property));
                    break;
                case nameof(ExpressionConstraintsEnum.After):
                    expression = Expression.GreaterThan(property, Constant());
                    break;
                case nameof(ExpressionConstraintsEnum.Before):
                    expression = Expression.LessThan(property, Constant());
                    break;
                case nameof(ExpressionConstraintsEnum.DateIs):
                {
                    (ConstantExpression start, ConstantExpression? next) = DateDayRange(Constant(), prop, constraint);
                    expression = next is null
                        ? Expression.GreaterThanOrEqual(property, start)
                        : Expression.AndAlso(
                            Expression.GreaterThanOrEqual(property, start),
                            Expression.LessThan(property, next));
                    break;
                }
                case nameof(ExpressionConstraintsEnum.DateIsNot):
                {
                    (ConstantExpression start, ConstantExpression? next) = DateDayRange(Constant(), prop, constraint);
                    bool nullable = Nullable.GetUnderlyingType(type) is not null;
                    Expression outsideRange = next is null
                        ? Expression.LessThan(property, start)
                        : Expression.OrElse(
                            Expression.LessThan(property, start),
                            Expression.GreaterThanOrEqual(property, next));
                    expression = nullable
                        ? Expression.OrElse(Expression.Equal(property, NullConstant(type)), outsideRange)
                        : outsideRange;
                    break;
                }
                case nameof(ExpressionConstraintsEnum.DateBefore):
                {
                    (ConstantExpression start, _) = DateDayRange(Constant(), prop, constraint);
                    expression = Expression.LessThan(property, start);
                    break;
                }
                case nameof(ExpressionConstraintsEnum.DateAfter):
                {
                    (_, ConstantExpression? next) = DateDayRange(Constant(), prop, constraint);
                    expression = next is null
                        ? Expression.Constant(false)
                        : Expression.GreaterThanOrEqual(property, next);
                    break;
                }
                default:
                    throw new ArgumentOutOfRangeException(nameof(constraint), constraint, null);
            }
        }
        catch (Exception e) when (e is InvalidOperationException
                                      or ArgumentException and not InvalidFilterValueException and not ArgumentOutOfRangeException)
        {
            throw new InvalidFilterValueException(
                $"Match mode {constraint.Name} is not applicable to property {prop.Name} of type {type.Name}", e);
        }

        return Expression.Lambda<Func<TEntity, bool>>(expression, _parameterExpression);
    }

    private static MethodCallExpression InExpression(MemberExpression property, PropertyInfo prop, object filterValue)
    {
        if (!FilterValueConverter.TryConvertMany(filterValue, prop.PropertyType, out Array values))
            throw new InvalidFilterValueException(
                $"Filter value for property {prop.Name} must be a list of {prop.PropertyType.Name} values");

        return Expression.Call(
            typeof(Enumerable), nameof(Enumerable.Contains), [prop.PropertyType],
            Expression.Constant(values), property);
    }

    private static ConstantExpression NullConstant(Type type)
        => !type.IsValueType || Nullable.GetUnderlyingType(type) is not null
            ? Expression.Constant(null, type)
            : Expression.Constant(null);

    private static ConstantExpression ConvertedConstant(object? filterValue, Type type, string target)
        => FilterValueConverter.TryConvert(filterValue, type, out object? converted)
            ? Expression.Constant(converted, type)
            : throw new InvalidFilterValueException(
                $"Filter value '{filterValue}' for {target} can not be converted to {type.Name}");

    private static (ConstantExpression Start, ConstantExpression? Next) DateDayRange(
        ConstantExpression valueConstant,
        PropertyInfo prop,
        ExpressionConstraintsEnum constraint)
    {
        Type propertyType = prop.PropertyType;
        Type underlying = Nullable.GetUnderlyingType(propertyType) ?? propertyType;
        object? raw = valueConstant.Value
                      ?? throw new InvalidFilterValueException(
                          $"Filter value for property {prop.Name} can not be converted to {propertyType.Name}");

        if (underlying == typeof(DateTime))
        {
            DateTime start = ((DateTime)raw).Date;
            DateTime? next = start == DateTime.MaxValue.Date ? null : start.AddDays(1);

            return (
                Expression.Constant(start, propertyType),
                next is null ? null : Expression.Constant(next, propertyType));
        }

        if (underlying == typeof(DateTimeOffset))
        {
            DateTimeOffset value = (DateTimeOffset)raw;
            DateTimeOffset start;
            try
            {
                start = new DateTimeOffset(value.Date, value.Offset);
            }
            catch (ArgumentOutOfRangeException)
            {
                throw new InvalidFilterValueException(
                    $"Filter value '{value}' for property {prop.Name} is out of range");
            }

            DateTimeOffset? next = start.Date == DateTime.MaxValue.Date ? null : start.AddDays(1);

            return (
                Expression.Constant(start, propertyType),
                next is null ? null : Expression.Constant(next, propertyType));
        }

        if (underlying == typeof(DateOnly))
        {
            DateOnly start = (DateOnly)raw;
            DateOnly? next = start == DateOnly.MaxValue ? null : start.AddDays(1);

            return (
                Expression.Constant(start, propertyType),
                next is null ? null : Expression.Constant(next, propertyType));
        }

        throw new InvalidFilterValueException(
            $"Match mode {constraint.Name} is not applicable to property {prop.Name} of type {propertyType.Name}");
    }
}