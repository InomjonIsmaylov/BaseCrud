using System.Collections.Concurrent;
using System.Reflection;

namespace BaseCrud.Internal;

/// <summary>
/// Resolves client-supplied field names (e.g. camelCase JSON names) to public instance properties,
/// ignoring case. An exact-case match always wins; a name that matches several properties only
/// case-insensitively is treated as unresolvable.
/// </summary>
internal static class PropertyNameResolver
{
    // Keyed by type only, so the cache size is bounded by the entity types in use rather than by
    // arbitrary names sent by clients.
    private static readonly ConcurrentDictionary<Type, PropertyLookup> Lookups = new();

    public static PropertyInfo? Resolve(Type type, string name)
        => Lookups.GetOrAdd(type, static t => new PropertyLookup(t)).Resolve(name);

    private sealed class PropertyLookup
    {
        private readonly Dictionary<string, PropertyInfo> _exact = new(StringComparer.Ordinal);

        // A null value marks a name that is ambiguous when case is ignored.
        private readonly Dictionary<string, PropertyInfo?> _ignoreCase = new(StringComparer.OrdinalIgnoreCase);

        public PropertyLookup(Type type)
        {
            foreach (PropertyInfo property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                // A property hidden with `new` is returned alongside the hiding one; keep the most derived.
                if (_exact.TryGetValue(property.Name, out PropertyInfo? existing)
                    && !property.DeclaringType!.IsSubclassOf(existing.DeclaringType!))
                    continue;

                _exact[property.Name] = property;
            }

            foreach (PropertyInfo property in _exact.Values)
            {
                _ignoreCase[property.Name] = _ignoreCase.ContainsKey(property.Name) ? null : property;
            }
        }

        public PropertyInfo? Resolve(string name)
            => _exact.TryGetValue(name, out PropertyInfo? exact)
                ? exact
                : _ignoreCase.GetValueOrDefault(name);
    }
}
