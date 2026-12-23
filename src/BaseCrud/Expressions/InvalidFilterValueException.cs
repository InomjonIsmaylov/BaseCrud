namespace BaseCrud.Expressions;

/// <summary>
/// Thrown when a filter value can not be converted to the type of the filtered property, or the match mode
/// is not applicable to that type (e.g. <c>startsWith</c> on a number). This is a client error.
/// </summary>
public sealed class InvalidFilterValueException(string message, Exception? innerException = null)
    : ArgumentException(message, innerException);
