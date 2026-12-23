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

    private static readonly Event[] DayEvents =
    [
        new() { Day = new DateOnly(2026, 3, 4), At = new DateTimeOffset(2026, 3, 4, 23, 0, 0, TimeSpan.Zero) },
        new() { Day = new DateOnly(2026, 3, 5), At = new DateTimeOffset(2026, 3, 5, 0, 30, 0, TimeSpan.Zero) },
        new() { Day = new DateOnly(2026, 3, 5), At = new DateTimeOffset(2026, 3, 5, 23, 30, 0, TimeSpan.Zero) },
        new() { Day = new DateOnly(2026, 3, 6), At = new DateTimeOffset(2026, 3, 6, 1, 0, 0, TimeSpan.Zero) }
    ];

    private DateTimeOffset[] Moments(string matchMode, string value)
        => _events.BuildFilterExpression(DayEvents.AsQueryable(), Meta.Filter("at", matchMode, value))
            .Select(e => e.At)
            .ToArray();

    private DateOnly[] Days(string matchMode, string value)
        => _events.BuildFilterExpression(DayEvents.AsQueryable(), Meta.Filter("day", matchMode, value))
            .Select(e => e.Day)
            .ToArray();

    [Fact]
    public void DateIs_on_DateTimeOffset_matches_the_utc_calendar_day()
        => Assert.Equal(
            [new DateTimeOffset(2026, 3, 5, 0, 30, 0, TimeSpan.Zero), new DateTimeOffset(2026, 3, 5, 23, 30, 0, TimeSpan.Zero)],
            Moments("dateIs", "2026-03-05"));

    [Fact]
    public void DateBefore_on_DateTimeOffset_is_before_the_utc_calendar_day()
        => Assert.Equal([new DateTimeOffset(2026, 3, 4, 23, 0, 0, TimeSpan.Zero)], Moments("dateBefore", "2026-03-05"));

    [Fact]
    public void DateAfter_on_DateTimeOffset_is_after_the_utc_calendar_day()
        => Assert.Equal([new DateTimeOffset(2026, 3, 6, 1, 0, 0, TimeSpan.Zero)], Moments("dateAfter", "2026-03-05"));

    [Fact]
    public void DateIs_on_DateTimeOffset_treats_an_unspecified_DateTime_as_utc()
        => Assert.Equal(
            [new DateTimeOffset(2026, 3, 5, 0, 30, 0, TimeSpan.Zero), new DateTimeOffset(2026, 3, 5, 23, 30, 0, TimeSpan.Zero)],
            _events.BuildFilterExpression(DayEvents.AsQueryable(), Meta.Filter("at", "dateIs", new DateTime(2026, 3, 5)))
                .Select(e => e.At)
                .ToArray());

    [Fact]
    public void DateIs_on_DateTimeOffset_keeps_an_explicit_offset()
        => Assert.Equal(
            [new DateTimeOffset(2026, 3, 4, 23, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 3, 5, 0, 30, 0, TimeSpan.Zero)],
            Moments("dateIs", "2026-03-05T12:00:00+02:00"));

    [Fact]
    public void DateIs_on_DateTimeOffset_rejects_a_day_starting_before_MinValue()
        => Assert.Throws<InvalidFilterValueException>(() => Moments("dateIs", "0001-01-01T06:00:00+05:00"));

    [Fact]
    public void DateIs_on_DateOnly_matches_the_day()
        => Assert.Equal([new DateOnly(2026, 3, 5), new DateOnly(2026, 3, 5)], Days("dateIs", "2026-03-05"));

    [Fact]
    public void DateBefore_on_DateOnly_is_before_the_day()
        => Assert.Equal([new DateOnly(2026, 3, 4)], Days("dateBefore", "2026-03-05"));

    [Fact]
    public void DateAfter_on_DateOnly_is_after_the_day()
        => Assert.Equal([new DateOnly(2026, 3, 6)], Days("dateAfter", "2026-03-05"));
}
