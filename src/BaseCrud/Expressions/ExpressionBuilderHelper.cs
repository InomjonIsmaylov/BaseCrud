using BaseCrud.Entities;

namespace BaseCrud.Expressions;

public static class ExpressionBuilderHelper
{
    public static IQueryable<TEntity> BuildFilterExpression<TEntity>(
        this ExpressionBuilder<TEntity> expressionBuilder,
        IQueryable<TEntity> queryable,
        IDataTableMetaData dataTableMeta)
    {
        if (dataTableMeta.UnknownMatchModeFilters.FirstOrDefault() is { Field: not null } unknown)
            throw new InvalidFilterValueException(
                $"Unknown match mode '{unknown.MatchMode}' for filter '{unknown.Field}'");

        foreach (FilterExpressionMetaData filter in dataTableMeta.FilterExpressionMetaData)
            queryable = queryable.Where(
                expressionBuilder.BuildFilterExpression(filter.PropertyName, filter.Constraint, filter.Value));

        foreach (string rule in dataTableMeta.Rules)
            queryable = queryable.Where(expressionBuilder.BuildRuleExpression(rule));

        foreach ((string ruleName, object filterValue) in dataTableMeta.RuleFilters)
            queryable = queryable.Where(expressionBuilder.BuildRuleFilterExpression(ruleName, filterValue));

        return queryable;
    }

    public static IQueryable<TEntity> BuildSortingExpression<TEntity>(
        this ExpressionBuilder<TEntity> expressionBuilder,
        IQueryable<TEntity> query,
        IEnumerable<SortingExpressionMetaData> sortingExpressionMetaData)
    {
        SortingExpressionMetaData[] sortingExpressionArgs = sortingExpressionMetaData as SortingExpressionMetaData[]
                                                            ?? sortingExpressionMetaData.ToArray();

        foreach ((string? original, bool _) in sortingExpressionArgs)
        {
            if (!expressionBuilder.TryResolveProperty(original, out _))
                throw new ArgumentException($"Property {original} not found in {typeof(TEntity).Name}");
        }

        if (sortingExpressionArgs.Length == 0)
            return query;

        SortingExpressionMetaData first = sortingExpressionArgs.First();

        Expression<Func<TEntity, object>> resultExpression = expressionBuilder.BuildSortExpression(first.PropertyName);

        IOrderedQueryable<TEntity> sortedQuery = first.Ascending
            ? query.OrderBy(resultExpression)
            : query.OrderByDescending(resultExpression);

        sortedQuery = sortingExpressionArgs.Skip(1)
            .Aggregate(sortedQuery, (current, sort) =>
                sort.Ascending
                    ? current.ThenBy(expressionBuilder.BuildSortExpression(sort.PropertyName))
                    : current.ThenByDescending(expressionBuilder.BuildSortExpression(sort.PropertyName))
            );

        return sortedQuery;
    }

    public static Expression<Func<TEntity, bool>> And<TEntity>(
        this Expression<Func<TEntity, bool>> left,
        Expression<Func<TEntity, bool>> right)
    {
        ParameterExpression parameter = Expression.Parameter(typeof(TEntity), "e");

        Expression body = Expression.AndAlso(
            new ParameterReplacer(left.Parameters[0], parameter).Visit(left.Body),
            new ParameterReplacer(right.Parameters[0], parameter).Visit(right.Body));

        return Expression.Lambda<Func<TEntity, bool>>(body, parameter);
    }

    private sealed class ParameterReplacer(ParameterExpression from, ParameterExpression to) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node)
            => node == from ? to : base.VisitParameter(node);
    }
}
