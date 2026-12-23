using BaseCrud.Expressions;

namespace BaseCrud.Tests;

/// <summary>Values that a deserializer already parsed (e.g. Newtonsoft turns ISO strings into DateTime).</summary>
public class FilterValueTypeTests
{
    public sealed class Event
    {
        public DateOnly Day { get; set; }

        public DateTimeOffset At { get; set; }

        public Guid Code { get; set; }

        public TimeSpan Length { get; set; }
    }

    private static readonly Event[] Events =
    [
        new() { Day = new DateOnly(2026, 1, 1), At = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), Code = Guid.Parse("11111111-1111-1111-1111-111111111111"), Length = TimeSpan.FromMinutes(5) },
        new() { Day = new DateOnly(2026, 2, 1), At = new DateTimeOffset(2026, 2, 1, 0, 0, 0, TimeSpan.Zero), Code = Guid.Parse("22222222-2222-2222-2222-222222222222"), Length = TimeSpan.FromMinutes(10) }
    ];

    private readonly ExpressionBuilder<Event> _events = new();

    private int Count(string field, string matchMode, object value)
        => _events.BuildFilterExpression(Events.AsQueryable(), Meta.Filter(field, matchMode, value)).Count();

    [Fact]
    public void DateTime_value_filters_DateOnly_property()
        => Assert.Equal(1, Count("day", "equals", new DateTime(2026, 2, 1)));

    [Fact]
    public void DateTime_value_filters_DateTimeOffset_property()
        => Assert.Equal(1, Count("at", "greaterThan", new DateTime(2026, 1, 15, 0, 0, 0, DateTimeKind.Utc)));

    [Fact]
    public void String_value_filters_Guid_property()
        => Assert.Equal(1, Count("code", "equals", "22222222-2222-2222-2222-222222222222"));

    [Fact]
    public void String_value_filters_TimeSpan_property()
        => Assert.Equal(1, Count("length", "lessThan", "00:07:00"));
}
