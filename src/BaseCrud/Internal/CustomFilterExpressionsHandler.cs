using BaseCrud.Expressions.Filter;
using System.Collections.Concurrent;
using System.Data;
using System.Reflection;
using BaseCrud.Expressions;
using BaseCrud.Extensions;

namespace BaseCrud.Internal;

internal static class CustomFilterExpressionsHandler
{
    private static readonly ConcurrentDictionary<Type, Dictionary<PropertyInfo, HashSet<PredicateExpressionWith2Params>>> StoredExpressions = new();

    private static readonly ConcurrentDictionary<Type, Dictionary<string, RulePredicateExpression>> StoredRuleExpressions = new();

    private static readonly ConcurrentDictionary<Type, Dictionary<string, RulePredicateExpressionWithFilterParam>> StoredTypedRuleExpressions = new();

    private static readonly HashSet<Assembly> ScannedAssemblies = [];

    private static readonly Lock ScanLock = new();

    /// <summary>
    /// Scans the given assembly to register Custom filter expressions (<see cref="IFilterExpression{TEntity}"/>).
    /// </summary>
    /// <remarks>
    /// Registrations are process-wide, so several hosts in one process (e.g. integration tests) share them;
    /// an assembly that was already scanned is skipped.
    /// </remarks>
    public static void Scan(Assembly assembly)
    {
        lock (ScanLock)
        {
            if (ScannedAssemblies.Contains(assembly))
                return;

            ScanCore(assembly);

            ScannedAssemblies.Add(assembly);
        }
    }

    private static void ScanCore(Assembly assembly)
    {
        IEnumerable<(Type, Type)> filterExpressionTypes = assembly
            .GetImplementingTypeWithGenericArguments(typeof(IFilterExpression<>))
            .Select(tuple => (tuple.Item1, tuple.Item2[0]));

        (Type, Type)[] filterExpressionTypeArray =
            filterExpressionTypes as (Type, Type)[] ?? filterExpressionTypes.ToArray();

        var scanned = new Dictionary<Type, FilterExpressions>();

        foreach ((Type expressionType, Type entityType) in filterExpressionTypeArray)
        {
            if (scanned.ContainsKey(entityType) || StoredExpressions.ContainsKey(entityType))
                throw new InvalidOperationException(
                    $"Custom filter expressions for {entityType} are already registered; {expressionType} is a second " +
                    $"IFilterExpression<{entityType.Name}>. Define one per entity.");

            scanned[entityType] = GetFilterExpressions(expressionType, entityType);
        }

        foreach ((Type entityType, FilterExpressions expressions) in scanned)
        {
            StoredExpressions[entityType] = expressions.Predicates;
            StoredRuleExpressions[entityType] = expressions.Rules;
            StoredTypedRuleExpressions[entityType] = expressions.TypedRules;
        }
    }

    private sealed record FilterExpressions(
        Dictionary<PropertyInfo, HashSet<PredicateExpressionWith2Params>> Predicates,
        Dictionary<string, RulePredicateExpression> Rules,
        Dictionary<string, RulePredicateExpressionWithFilterParam> TypedRules);

    public static PredicateExpressionWith2Params? GetExpression(Type entityType, PropertyInfo prop, ExpressionConstraintsEnum condition)
    {
        if (!StoredExpressions.TryGetValue(entityType, out var dict))
            return null;

        return dict.TryGetValue(prop, out var hashSet)
            ? hashSet.FirstOrDefault(x => x.WhenEnum.Name == condition.Name)
            : null;
    }

    public static RulePredicateExpression? GetRule(Type entityType, string rule)
    {
        return !StoredRuleExpressions.TryGetValue(entityType, out var dict)
            ? null
            : dict.GetValueOrDefault(rule);
    }

    public static RulePredicateExpressionWithFilterParam? GetTypedRule(Type entityType, string rule)
    {
        return !StoredTypedRuleExpressions.TryGetValue(entityType, out var dict)
            ? null
            : dict.GetValueOrDefault(rule);
    }

    private static FilterExpressions GetFilterExpressions(Type expressionType, Type entityType)
    {
        dynamic? filterExpression = Activator.CreateInstance(expressionType);

        if (filterExpression is null)
            throw new InvalidExpressionException(
                $"Can not create an object of type {expressionType}. Filter expression class must have a parameterless constructor");

        var builder = new FilterExpressionBuilder(entityType);

        dynamic? filterExpressions = filterExpression.FilterExpressions(builder.GetInstance());

        if (filterExpressions is null)
            throw new InvalidExpressionException(
                $"FilterExpressions Property of {expressionType} must be a valid Function");

        Dictionary<PropertyInfo, HashSet<PredicateExpressionWith2Params>> predicateDictionary = filterExpressions.PredicateDictionary;
        Dictionary<string, RulePredicateExpression> ruleExpressions = filterExpressions.RuleExpressions;
        Dictionary<string, RulePredicateExpressionWithFilterParam> ruleTypedExpressions = filterExpressions.RuleTypedExpressions;

        return new FilterExpressions(predicateDictionary, ruleExpressions, ruleTypedExpressions);
    }
}