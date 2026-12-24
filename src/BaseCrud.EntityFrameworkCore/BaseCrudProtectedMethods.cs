using BaseCrud.Abstractions.Expressions;
using BaseCrud.Expressions;
using BaseCrud.Extensions;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using BaseCrud.Errors;
using BaseCrud.Errors.Keys;

namespace BaseCrud.EntityFrameworkCore;

/// <summary>
///     Provides basic implementation for Crud Operations of <typeparamref name="TEntity" />
/// </summary>
/// <typeparam name="TEntity">Type that represents Database Entity</typeparam>
/// <typeparam name="TDto">DataTransferObjectType that maps the entity</typeparam>
/// <typeparam name="TDtoFull">
///     DataTransferObjectType that maps the entity more detailed (Can be the same as
///     <typeparamref name="TDto" />)
/// </typeparam>
/// <typeparam name="TKey">key property type</typeparam>
/// <typeparam name="TUserKey">
///     Type of the User (<see cref="IUserProfile{T}"/>) key value
///     (e.g. <see cref="Guid"/>, <see cref="int"/>, <see cref="long"/> ...)
/// </typeparam>
public abstract partial class BaseCrudService<TEntity, TDto, TDtoFull, TKey, TUserKey>
{
    protected readonly DbContext DbContext;
    protected readonly IDtoMappingRegistry MappingRegistry;
    protected readonly IQueryable<TEntity> QueryableOfActive;
    protected readonly IQueryable<TEntity> QueryableOfUntrackedActive;
    protected readonly DbSet<TEntity> Set;
    protected static readonly ExpressionBuilder<TEntity> ExpressionBuilder = new();

    /// <summary>
    /// Whether text filters ignore case. Defaults to <see cref="BaseCrudServiceOptions.IgnoreCaseInTextFilters"/>;
    /// override to decide for one service.
    /// </summary>
    protected virtual bool IgnoreCaseInTextFilters => BaseCrudEntry.Options?.IgnoreCaseInTextFilters ?? false;

    protected BaseCrudService(
        DbContext dbContext,
        IDtoMappingRegistry mappingRegistry
    )
    {
        MappingRegistry = mappingRegistry;

        DbContext = dbContext;

        Set = DbContext.Set<TEntity>();

        QueryableOfActive = Set.Where(e => e.Active);

        QueryableOfUntrackedActive = QueryableOfActive.AsNoTracking();
    }

    /// <exception cref="OperationCanceledException" />
    protected async Task<ServiceResult<(int totalCount, IEnumerable<TResult> data)>> HandleGetAllQueryAsync<TResult>(
        IDataTableMetaData dataTableMeta,
        IUserProfile<TUserKey>? userProfile,
        CancellationToken cancellationToken,
        Func<CrudActionContext<TEntity, TKey, TUserKey>, ValueTask<IQueryable<TEntity>>>? customAction = null)
        where TResult : class, IDataTransferObject<TEntity, TKey>
    {
        if (dataTableMeta.PaginationMetaData.Rows <= 0)
            return BadRequest(
                new DataTableValidationServiceError(
                    "Rows must be greater than 0",
                    ErrorKey: ErrorKeys.Validation.Datatable.RowsCountMustBeGreaterThanZero)
            );

        if (dataTableMeta.PaginationMetaData.First < 0)
            return BadRequest(
                new DataTableValidationServiceError(
                    "First must be greater than or equal to 0",
                    ErrorKey: ErrorKeys.Validation.Datatable.FirstMustBeGreaterThanOrEqualToZero)
            );

        if (dataTableMeta.UnknownMatchModeFilters.FirstOrDefault() is { Field: not null } unknown)
            return BadRequest(
                new DataTableValidationServiceError(
                    $"Unknown match mode '{unknown.MatchMode}' for filter '{unknown.Field}'",
                    ErrorKey: ErrorKeys.Validation.Datatable.InvalidMatchMode)
            );

        // Entity properties plus the fields of the requested DTO, i.e. the names the client sees in the response.
        var expressionBuilder = new ExpressionBuilder<TEntity>(
            MappingRegistry.Get<TEntity, TResult, TKey>().SelectExpression)
        {
            IgnoreCase = IgnoreCaseInTextFilters
        };

        foreach (SortingExpressionMetaData sort in dataTableMeta.SortingExpressionMetaData)
        {
            if (!expressionBuilder.HasField(sort.PropertyName))
                return BadRequest(
                    new DataTableValidationServiceError(
                        $"Unknown sort field '{sort.PropertyName}'",
                        ErrorKey: ErrorKeys.Validation.Datatable.InvalidSortField)
                );
        }

        foreach (FilterExpressionMetaData filter in dataTableMeta.FilterExpressionMetaData)
        {
            if (!expressionBuilder.HasField(filter.PropertyName))
                return BadRequest(
                    new DataTableValidationServiceError(
                        $"Unknown filter field '{filter.PropertyName}'",
                        ErrorKey: ErrorKeys.Validation.Datatable.InvalidFilterField)
                );
        }

        foreach (string rule in dataTableMeta.Rules)
        {
            if (!ExpressionBuilder.HasRule(rule))
                return BadRequest(
                    new DataTableValidationServiceError(
                        $"Unknown rule '{rule}'",
                        ErrorKey: ErrorKeys.Validation.Datatable.InvalidRule)
                );
        }

        foreach ((string rule, object _) in dataTableMeta.RuleFilters)
        {
            if (!ExpressionBuilder.HasRuleFilter(rule))
                return BadRequest(
                    new DataTableValidationServiceError(
                        $"Unknown rule '{rule}' for a rule with a value",
                        ErrorKey: ErrorKeys.Validation.Datatable.InvalidRule)
                );
        }

        IQueryable<TEntity> query;

        try
        {
            query = GetQuery(dataTableMeta, expressionBuilder);
        }
        catch (InvalidFilterValueException e)
        {
            return BadRequest(
                new DataTableValidationServiceError(
                    e.Message,
                    ErrorKey: ErrorKeys.Validation.Datatable.InvalidFilterValue)
            );
        }

        query = HandleGlobalFilter(dataTableMeta, query);

        if (customAction != null)
            query = await customAction(
                new CrudActionContext<TEntity, TKey, TUserKey>(
                    query,
                    userProfile,
                    dataTableMeta,
                    cancellationToken
                )
            );

        int totalCount = await query.CountAsync(cancellationToken);

        List<TResult> data = await RetrieveDataAsync<TResult>(dataTableMeta, query, cancellationToken);

        return (totalCount, data);
    }

    protected Task<ServiceResult<(int totalCount, IEnumerable<TDto> data)>> HandleGetAllQueryAsync(
        IDataTableMetaData dataTableMeta,
        IUserProfile<TUserKey>? userProfile,
        CancellationToken cancellationToken,
        Func<CrudActionContext<TEntity, TKey, TUserKey>, ValueTask<IQueryable<TEntity>>>? customAction = null)
        => HandleGetAllQueryAsync<TDto>(dataTableMeta, userProfile, cancellationToken, customAction);

    protected IQueryable<TEntity> GetQuery(IDataTableMetaData dataTableMeta)
        => GetQuery(
            dataTableMeta,
            IgnoreCaseInTextFilters ? new ExpressionBuilder<TEntity> { IgnoreCase = true } : ExpressionBuilder);

    /// <param name="dataTableMeta">Filters and sorting to apply</param>
    /// <param name="expressionBuilder">Decides which field names can be used</param>
    protected IQueryable<TEntity> GetQuery(
        IDataTableMetaData dataTableMeta,
        ExpressionBuilder<TEntity> expressionBuilder)
    {
        IQueryable<TEntity> query = QueryableOfUntrackedActive;

        query = expressionBuilder.BuildFilterExpression(query, dataTableMeta);

        query = expressionBuilder.BuildSortingExpression(query, dataTableMeta.SortingExpressionMetaData);

        // Skip/Take without OrderBy is nondeterministic. Prefer the caller sort when present;
        // always finish with Id so equal/null keys page stably.
        if (dataTableMeta.SortingExpressionMetaData.Any())
            return ((IOrderedQueryable<TEntity>)query).ThenBy(entity => entity.Id);

        return query.OrderBy(entity => entity.Id);
    }

    /// <exception cref="OperationCanceledException" />
    protected Task<List<TResult>> RetrieveDataAsync<TResult>(
        IDataTableMetaData dataTableMeta,
        IQueryable<TEntity> query,
        CancellationToken cancellationToken
    )
        where TResult : class, IDataTransferObject<TEntity, TKey>
    {
        PaginationMetaData paginationMeta = dataTableMeta.PaginationMetaData;

        query = query
            .Skip(paginationMeta.First)
            .Take(paginationMeta.Rows);

        IQueryable<TResult> queryableOfSelected = HandleSelection<TResult>(query);

        return queryableOfSelected.ToListAsync(cancellationToken);
    }

    protected Task<List<TDto>> RetrieveDataAsync(
        IDataTableMetaData dataTableMeta,
        IQueryable<TEntity> query,
        CancellationToken cancellationToken
    )
        => RetrieveDataAsync<TDto>(dataTableMeta, query, cancellationToken);

    protected IQueryable<TEntity> HandleGlobalFilter(
        IDataTableMetaData dataTableMeta,
        IQueryable<TEntity> query)
    {
        if (!dataTableMeta.GlobalFilterExpressionMetaData.Any())
            return query;

        if (GlobalFilterExpression.Value is not { } globalFilterInstance)
            return query;

        return dataTableMeta.GlobalFilterExpressionMetaData
            .Aggregate(query, (current, g) =>
                current.Where(
                    globalFilterInstance.GlobalSearchExpression(g.SearchString)
                )
            );
    }

    /// <remarks>Looked up in the entity's assembly, once per closed service type.</remarks>
    private static readonly Lazy<IGlobalFilterExpression<TEntity, TKey>?> GlobalFilterExpression = new(() =>
    {
        Type? globalFilter = typeof(TEntity).Assembly
            .GetTypesAssignableFromInterface(typeof(IGlobalFilterExpression<TEntity, TKey>))
            .FirstOrDefault(t => !t.IsAbstract);

        return globalFilter is null
            ? null
            : (IGlobalFilterExpression<TEntity, TKey>?)Activator.CreateInstance(globalFilter);
    });

    protected IQueryable<TResult> HandleSelection<TResult>(IQueryable<TEntity> query)
        where TResult : class, IDataTransferObject<TEntity, TKey>
    {
        var mapping = MappingRegistry.Get<TEntity, TResult, TKey>();
        return query.Select(mapping.SelectExpression);
    }

    protected IQueryable<TDto> HandleSelection(IQueryable<TEntity> query)
        => HandleSelection<TDto>(query);

    protected static ServiceResult CheckInsertValidity(TKey id)
        => id switch
        {
            Guid guid when guid != Guid.Empty
                => BadRequest(new IdValidationServiceError(
                    "Entry with Id value other than GUID.EMPTY can not be inserted into the database",
                    ErrorKey: ErrorKeys.Validation.Id.EmptyGuid)),
            int intId when intId != 0
                => BadRequest(new IdValidationServiceError(
                    "Entry with Id value other than zero can not be inserted into the database",
                    ErrorKey: ErrorKeys.Validation.Id.ShouldBeZero)),
            _ => id.Equals(default)
                ? ServiceResult.NoContent()
                : BadRequest(
                    new IdValidationServiceError(
                        "Entry with Id value other than default can not be inserted into the database",
                        ErrorKey: ErrorKeys.Validation.Id.ShouldBeDefault
                    )
                )
        };

    /// <exception cref="DbUpdateException" />
    /// <exception cref="OperationCanceledException" />
    protected async Task<ServiceResult> CheckUpdateValidityAsync(TKey id, CancellationToken cancellationToken = default)
    {
        if (id is 0)
            return BadRequest(
                new IdValidationServiceError("Entry with Id value zero can not be updated in the database",
                    ErrorKey: ErrorKeys.Validation.Id.ShouldNotBeZero)
            );

        if (id.Equals(default))
            return ServiceResult.BadRequest(
                new IdValidationServiceError(ErrorKey: ErrorKeys.Validation.Id.ShouldNotBeDefault));

        var model = await Set
                        .Where(e => e.Id.Equals(id))
                        .Select(e => new { e.Active })
                        .FirstOrDefaultAsync(cancellationToken);

        if (model is null)
            return NotFound(new NotFoundServiceError());

        if (!model.Active)
            return ServiceResult.BadRequest(
                new DatabaseUpdateError(
                    ErrorMessage: "Entity to update has been deactivated",
                    ErrorKey: ErrorKeys.Database.EntityDeactivated
                )
            );

        return ServiceResult.NoContent();
    }

    /// <exception cref="DbUpdateException" />
    /// <exception cref="DbUpdateConcurrencyException" />
    /// <exception cref="OperationCanceledException" />
    protected async Task<bool> HandleSaveChangesAsync(CancellationToken cancellationToken = default)
    {
        int count = await DbContext.SaveChangesAsync(cancellationToken);

        return count > 0;
    }

    /// <exception cref="DbUpdateException" />
    /// <exception cref="DbUpdateConcurrencyException" />
    /// <exception cref="OperationCanceledException" />
    protected async Task<ServiceResult<EntityEntry<TEntity>>> HandleUpdateAsync(TEntity entity, CancellationToken cancellationToken = default)
    {
        Set.Entry(entity).State = EntityState.Detached;

        EntityEntry<TEntity> result = Set.Update(entity);

        bool saved = await HandleSaveChangesAsync(cancellationToken);

        if (saved)
            return result;

        return ServiceResult.BadRequest(
            new DatabaseUpdateError(
                ErrorMessage: "Update operation succeeded but database did not change",
                ErrorKey: ErrorKeys.Database.EntitiesToChange
            )
        );

    }

    /// <exception cref="DbUpdateException" />
    /// <exception cref="DbUpdateConcurrencyException" />
    /// <exception cref="OperationCanceledException" />
    protected async Task<ServiceResult<TEntity>> HandleInsertAsync(TEntity mapped, CancellationToken cancellationToken = default)
    {
        EntityEntry<TEntity> entry = Set.Add(mapped);

        bool saved = await HandleSaveChangesAsync(cancellationToken);

        if (saved)
            return entry.Entity;

        return ServiceResult.BadRequest(
            new DatabaseInsertError(
                ErrorMessage: "Update operation succeeded but database did not change",
                ErrorKey: ErrorKeys.Database.EntitiesToChange
            )
        );
    }

    public void Dispose()
    {
        DbContext.Dispose();

        GC.SuppressFinalize(this);
    }
}