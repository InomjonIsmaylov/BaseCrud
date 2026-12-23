using System.Collections;
using System.Globalization;
using System.Text.Json;

namespace BaseCrud.Internal;

/// <summary>
/// Converts filter values as produced by JSON deserializers (boxed <see cref="long"/>/<see cref="double"/> from
/// Newtonsoft, <see cref="JsonElement"/> from System.Text.Json, strings, ...) to the type of the filtered member.
/// </summary>
internal static class FilterValueConverter
{
    public static bool TryConvert(object? value, Type targetType, out object? result)
    {
        Type underlying = Nullable.GetUnderlyingType(targetType) ?? targetType;

        if (value is JsonElement element)
            value = Unwrap(element);

        if (value is null)
        {
            result = null;

            return !targetType.IsValueType || underlying != targetType;
        }

        if (underlying.IsInstanceOfType(value))
        {
            result = value;

            return true;
        }

        try
        {
            result = ConvertNonNull(value, underlying);
        }
        catch (Exception e) when (e is FormatException or InvalidCastException or OverflowException or ArgumentException)
        {
            result = null;
        }

        return result is not null;
    }

    public static bool TryConvertMany(object? value, Type elementType, out Array result)
    {
        if (value is JsonElement element)
            value = Unwrap(element);

        result = Array.CreateInstance(elementType, 0);

        if (value is string or not IEnumerable)
            return false;

        List<object?> items = [];

        foreach (object? item in (IEnumerable)value)
        {
            if (!TryConvert(item, elementType, out object? converted))
                return false;

            items.Add(converted);
        }

        result = Array.CreateInstance(elementType, items.Count);

        for (var i = 0; i < items.Count; i++)
            result.SetValue(items[i], i);

        return true;
    }

    private static object? Unwrap(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Null or JsonValueKind.Undefined => null,
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.String => element.GetString(),
        JsonValueKind.Number => element.GetRawText(),
        JsonValueKind.Array => element.EnumerateArray().Select(Unwrap).ToList(),
        _ => element
    };

    private static object? ConvertNonNull(object value, Type type)
    {
        if (type == typeof(string))
            return value is IFormattable formattable
                ? formattable.ToString(null, CultureInfo.InvariantCulture)
                : value.ToString();

        if (type.IsEnum)
            return value switch
            {
                string s => Enum.TryParse(type, s, ignoreCase: true, out object? parsed) ? parsed : null,
                _ when IsIntegral(value.GetType()) => Enum.ToObject(type, value),
                _ => null
            };

        if (value is string text)
        {
            if (type == typeof(Guid))
                return Guid.TryParse(text, out Guid guid) ? guid : null;

            if (type == typeof(DateTimeOffset))
                return DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTimeOffset dto)
                    ? dto
                    : null;

            if (type == typeof(DateOnly))
                return DateOnly.TryParse(text, CultureInfo.InvariantCulture, out DateOnly date) ? date : null;

            if (type == typeof(TimeOnly))
                return TimeOnly.TryParse(text, CultureInfo.InvariantCulture, out TimeOnly time) ? time : null;

            if (type == typeof(TimeSpan))
                return TimeSpan.TryParse(text, CultureInfo.InvariantCulture, out TimeSpan span) ? span : null;

            if (type == typeof(DateTime))
                return DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime dt)
                    ? dt
                    : null;
        }

        if (IsComplex(type))
            return DeserializeObject(value, type);

        if (value is DateTime dateTime)
        {
            if (type == typeof(DateTimeOffset))
                return new DateTimeOffset(dateTime);

            if (type == typeof(DateOnly))
                return DateOnly.FromDateTime(dateTime);
        }

        if (value is not IConvertible)
            return null;

        // Convert.ChangeType rounds 1.5 to 2 for integral targets; a fractional value is a client error instead.
        if (IsIntegral(type) && !IsIntegral(value.GetType()))
        {
            decimal number = value is string s
                ? decimal.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture)
                : Convert.ToDecimal(value, CultureInfo.InvariantCulture);

            return number == decimal.Truncate(number)
                ? Convert.ChangeType(number, type, CultureInfo.InvariantCulture)
                : null;
        }

        return Convert.ChangeType(value, type, CultureInfo.InvariantCulture);
    }

    private static readonly JsonSerializerOptions ObjectOptions = new(JsonSerializerDefaults.Web);

    private static bool IsComplex(Type type)
        => !type.IsPrimitive && !type.IsEnum && type != typeof(decimal) && !typeof(IConvertible).IsAssignableFrom(type);

    /// <summary>
    /// Rule values that are JSON objects: <see cref="JsonElement"/> from System.Text.Json, or a Newtonsoft
    /// <c>JObject</c> (matched by name so the core does not depend on Newtonsoft), whose ToString() is its JSON.
    /// </summary>
    private static object? DeserializeObject(object value, Type type)
    {
        string? json = value switch
        {
            JsonElement { ValueKind: JsonValueKind.Object } element => element.GetRawText(),
            _ when value.GetType().FullName == "Newtonsoft.Json.Linq.JObject" => value.ToString(),
            _ => null
        };

        if (json is null)
            return null;

        try
        {
            return JsonSerializer.Deserialize(json, type, ObjectOptions);
        }
        catch (Exception e) when (e is JsonException or NotSupportedException)
        {
            return null;
        }
    }

    private static bool IsIntegral(Type type)
        => type == typeof(int) || type == typeof(long) || type == typeof(short) || type == typeof(byte)
           || type == typeof(uint) || type == typeof(ulong) || type == typeof(ushort) || type == typeof(sbyte);
}
