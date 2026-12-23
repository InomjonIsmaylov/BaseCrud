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

        LambdaExpression actual = Expression.Lambda(
            ruleTyped.Body,
            ruleTyped.EntityParam,
            ruleTyped.FilterParam
        );

        Expression<Func<TEntity, bool>> predicate = Expression.Lambda<Func<TEntity, bool>>
        (
            Expression.Invoke(actual, _parameterExpression, filterExpression),
            _parameterExpression
        );

        return predicate;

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

        LambdaExpression actual = Expression.Lambda(
            expressionWith2Params.Body,
            expressionWith2Params.EntityParam,
            expressionWith2Params.FilterParam
        );

        ConstantExpression filterExpression =
            ConvertedConstant(filterValue, expressionWith2Params.FilterParam.Type, $"property {prop.Name}");

        Expression<Func<TEntity, bool>> predicate = Expression.Lambda<Func<TEntity, bool>>
        (
            Expression.Invoke(actual, _parameterExpression, filterExpression),
            _parameterExpression
        );

        result = predicate;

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
            expression = constraint.Name switch
            {
                nameof(ExpressionConstraintsEnum.StartsWith) => Expression.Call(property, "StartsWith", null, Constant()),
                nameof(ExpressionConstraintsEnum.EndsWith) => Expression.Call(property, "EndsWith", null, Constant()),
                nameof(ExpressionConstraintsEnum.Contains) => Expression.Call(property, "Contains", null, Constant()),
                nameof(ExpressionConstraintsEnum.Equals) => Expression.Equal(property, Constant()),
                nameof(ExpressionConstraintsEnum.NotEquals) => Expression.NotEqual(property, Constant()),
                nameof(ExpressionConstraintsEnum.GreaterThan) => Expression.GreaterThan(property, Constant()),
                nameof(ExpressionConstraintsEnum.GreaterThanOrEqual) => Expression.GreaterThanOrEqual(property, Constant()),
                nameof(ExpressionConstraintsEnum.LessThan) => Expression.LessThan(property, Constant()),
                nameof(ExpressionConstraintsEnum.LessThanOrEqual) => Expression.LessThanOrEqual(property, Constant()),
                nameof(ExpressionConstraintsEnum.In) => InExpression(property, prop, filterValue),
                nameof(ExpressionConstraintsEnum.NotIn) => Expression.Not(InExpression(property, prop, filterValue)),
                nameof(ExpressionConstraintsEnum.IsNull) => Expression.Equal(property, NullConstant(type)),
                nameof(ExpressionConstraintsEnum.IsNotNull) => Expression.NotEqual(property, NullConstant(type)),
                nameof(ExpressionConstraintsEnum.IsEmpty) => Expression.Call(typeof(string), "IsNullOrEmpty", null, property),
                nameof(ExpressionConstraintsEnum.IsNotEmpty) => Expression.Not(Expression.Call(typeof(string), "IsNullOrEmpty", null, property)),
                nameof(ExpressionConstraintsEnum.After) => Expression.GreaterThan(property, Constant()),
                nameof(ExpressionConstraintsEnum.Before) => Expression.LessThan(property, Constant()),
                nameof(ExpressionConstraintsEnum.DateIs) => DateIsExpression(property, prop, Constant, constraint),
                nameof(ExpressionConstraintsEnum.DateIsNot) => Expression.Not(DateIsExpression(property, prop, Constant, constraint)),
                nameof(ExpressionConstraintsEnum.DateBefore) => DateBeforeExpression(property, prop, Constant, constraint),
                nameof(ExpressionConstraintsEnum.DateAfter) => DateAfterExpression(property, prop, Constant, constraint),
                _ => throw new ArgumentOutOfRangeException(nameof(constraint), constraint, null)
            };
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

    private static BinaryExpression DateIsExpression(
        MemberExpression property,
        PropertyInfo prop,
        Func<ConstantExpression> constantFactory,
        ExpressionConstraintsEnum constraint)
    {
        (ConstantExpression start, ConstantExpression next) = DateDayRange(constantFactory(), prop, constraint);

        return Expression.AndAlso(
            Expression.GreaterThanOrEqual(property, start),
            Expression.LessThan(property, next));
    }

    private static BinaryExpression DateBeforeExpression(
        MemberExpression property,
        PropertyInfo prop,
        Func<ConstantExpression> constantFactory,
        ExpressionConstraintsEnum constraint)
    {
        (ConstantExpression start, _) = DateDayRange(constantFactory(), prop, constraint);

        return Expression.LessThan(property, start);
    }

    private static BinaryExpression DateAfterExpression(
        MemberExpression property,
        PropertyInfo prop,
        Func<ConstantExpression> constantFactory,
        ExpressionConstraintsEnum constraint)
    {
        (_, ConstantExpression next) = DateDayRange(constantFactory(), prop, constraint);

        return Expression.GreaterThanOrEqual(property, next);
    }

    private static (ConstantExpression Start, ConstantExpression Next) DateDayRange(
        ConstantExpression valueConstant,
        PropertyInfo prop,
        ExpressionConstraintsEnum constraint)
    {
        Type propertyType = prop.PropertyType;
        Type underlying = Nullable.GetUnderlyingType(propertyType) ?? propertyType;
        object? raw = valueConstant.Value
                      ?? throw new InvalidFilterValueException(
                          $"Filter value for property {prop.Name} can not be converted to {propertyType.Name}");

        object startValue;
        object nextValue;

        if (underlying == typeof(DateTime))
        {
            DateTime start = ((DateTime)raw).Date;
            DateTime next = start.AddDays(1);
            startValue = propertyType == underlying ? start : (DateTime?)start;
            nextValue = propertyType == underlying ? next : (DateTime?)next;
        }
        else if (underlying == typeof(DateTimeOffset))
        {
            DateTimeOffset value = (DateTimeOffset)raw;
            DateTimeOffset start = new(value.Date, value.Offset);
            DateTimeOffset next = start.AddDays(1);
            startValue = propertyType == underlying ? start : (DateTimeOffset?)start;
            nextValue = propertyType == underlying ? next : (DateTimeOffset?)next;
        }
        else if (underlying == typeof(DateOnly))
        {
            DateOnly start = (DateOnly)raw;
            DateOnly next = start.AddDays(1);
            startValue = propertyType == underlying ? start : (DateOnly?)start;
            nextValue = propertyType == underlying ? next : (DateOnly?)next;
        }
        else
        {
            throw new InvalidFilterValueException(
                $"Match mode {constraint.Name} is not applicable to property {prop.Name} of type {propertyType.Name}");
        }

        return (Expression.Constant(startValue, propertyType), Expression.Constant(nextValue, propertyType));
    }
}