using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Serialization;
using BaseCrud.Abstractions.Entities;
using BaseCrud.Entities;
using BaseCrud.Expressions;

namespace BaseCrud.PrimeNg;

public class PrimeTableMetaData : IDataTableMetaData
{
    [JsonPropertyName("first")]
    public int First { get; set; }

    [JsonPropertyName("rows")]
    [DefaultValue(10)]
    public int Rows { get; set; }

    [JsonPropertyName("filters")]
    public Dictionary<string, FilterMetadata> Filters { get; set => field = value ?? []; } = [];

    [JsonPropertyName("sortField")]
    [DefaultValue("id")]
    public string? SortField { get; set; }

    [JsonPropertyName("sortOrder")]
    [DefaultValue(1)]
    public int SortOrder { get; set; }

    [JsonPropertyName("globalFilter")]
    [DefaultValue("")]
    public string? GlobalFilter { get; set; }

    public override string ToString()
    {
        
        return JsonSerializer.Serialize(this);
    }

    [JsonIgnore]
    public PaginationMetaData PaginationMetaData => new(First, Rows);

    /// <summary>Filters with a known match mode; unknown ones are reported by <see cref="UnknownMatchModeFilters"/>.</summary>
    /// <remarks>Must not throw: MVC model validation enumerates public properties of bound models.</remarks>
    [JsonIgnore]
    public IEnumerable<FilterExpressionMetaData> FilterExpressionMetaData
    {
        get
        {
            foreach ((string @field, FilterMetadata filter) in ActivePropertyFilters)
            {
                if (PrimeNgExtensions.TryConvertToConstraintsEnum(filter.MatchMode, out ExpressionConstraintsEnum? constraint))
                    yield return new FilterExpressionMetaData(@field, constraint, filter.Value);
            }
        }
    }

    [JsonIgnore]
    public IEnumerable<(string Field, string MatchMode)> UnknownMatchModeFilters =>
        ActivePropertyFilters
            .Where(f => !PrimeNgExtensions.TryConvertToConstraintsEnum(f.Value.MatchMode, out _))
            .Select(f => (f.Key, f.Value.MatchMode!));

    [JsonIgnore]
    public IEnumerable<SortingExpressionMetaData> SortingExpressionMetaData =>
        string.IsNullOrEmpty(SortField)
            ? []
            : [new SortingExpressionMetaData(SortField, SortOrder == 1)];

    [JsonIgnore]
    public IEnumerable<GlobalFilterExpressionMetaData> GlobalFilterExpressionMetaData =>
        string.IsNullOrEmpty(GlobalFilter)
            ? []
            : [new GlobalFilterExpressionMetaData(GlobalFilter)];

    [JsonIgnore]
    public IEnumerable<string> Rules =>
        Filters
            .Where(x => x.Value is { MatchMode: RuleIdentifierName } && IsNullValue(x.Value.Value))
            .Select(x => x.Key);

    [JsonIgnore]
    public IEnumerable<(string, object)> RuleFilters =>
        Filters
            .Where(x => x.Value is { MatchMode: RuleIdentifierName } && !IsNullValue(x.Value.Value))
            .Select(x => (x.Key, x.Value.Value!));

    /// <summary>Property filters that carry a value; a null value is how PrimeNG reports a cleared filter.</summary>
    private IEnumerable<KeyValuePair<string, FilterMetadata>> ActivePropertyFilters =>
        Filters.Where(f => f.Value is not null
                           && f.Value.MatchMode != RuleIdentifierName
                           && !IsNullValue(f.Value.Value));

    private static bool IsNullValue(object? value)
        => value is null or JsonElement { ValueKind: JsonValueKind.Null or JsonValueKind.Undefined };

    [JsonIgnore]
    public const string RuleIdentifierName = "rule";
}