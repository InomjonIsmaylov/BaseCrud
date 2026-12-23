namespace BaseCrud.Errors.Keys;

public static partial class ErrorKeys
{
    public static partial class Validation
    {
        public static class Datatable
        {
            private const string DtPrefix = Prefix + "datatable.";

            // ReSharper disable once MemberHidesStaticFromOuterClass
            public const string Error = DtPrefix + "error";

            public const string RowsCountMustBeGreaterThanZero = DtPrefix + "rows-number-below-one";

            public const string FirstMustBeGreaterThanOrEqualToZero = DtPrefix + "first-number-below-one";

            public const string InvalidSortField = DtPrefix + "invalid-sort-field";

            public const string InvalidFilterField = DtPrefix + "invalid-filter-field";

            public const string InvalidFilterValue = DtPrefix + "invalid-filter-value";

            public const string InvalidMatchMode = DtPrefix + "invalid-match-mode";

            public const string InvalidRule = DtPrefix + "invalid-rule";
        }
    }
}