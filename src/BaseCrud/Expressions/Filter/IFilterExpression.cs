namespace BaseCrud.Expressions.Filter;

public interface IFilterExpression<TEntity>
{
    Func<FilterExpressions<TEntity>, FilterExpressions<TEntity>> FilterExpressions { get; }
}