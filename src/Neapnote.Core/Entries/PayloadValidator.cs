using Neapnote.Core.Modules;

namespace Neapnote.Core.Entries;

/// <summary>
/// Collects the paths of invalid fields. Values are never recorded, so the result is safe to log.
/// </summary>
internal sealed class PayloadValidator
{
    private readonly List<string> invalidFields = [];

    public IReadOnlyList<string> InvalidFields => invalidFields;

    public void Range(string path, int? value, ValueRange range)
    {
        if (value is { } v && !range.Contains(v))
        {
            invalidFields.Add(path);
        }
    }

    public void MaxLength(string path, string? value, int maxLength)
    {
        if (value is not null && value.Length > maxLength)
        {
            invalidFields.Add(path);
        }
    }

    /// <summary>Records the path when a rule that only the caller can check is broken.</summary>
    public void Rule(string path, bool valid)
    {
        if (!valid)
        {
            invalidFields.Add(path);
        }
    }

    public void Required(string path, object? value)
    {
        if (value is null)
        {
            invalidFields.Add(path);
        }
    }

    public void Utc(string path, DateTimeOffset? value)
    {
        if (value is { } v && v.Offset != TimeSpan.Zero)
        {
            invalidFields.Add(path);
        }
    }

    public void NotBefore(string path, DateTimeOffset? value, DateTimeOffset? earliest)
    {
        if (value is { } v && earliest is { } e && v < e)
        {
            invalidFields.Add(path);
        }
    }

    public void Choice(string path, string? value, IReadOnlyList<CatalogItem> options)
    {
        if (value is not null && !options.Any(o => o.Id == value))
        {
            invalidFields.Add(path);
        }
    }

    /// <summary>Checks a list of tag ids: valid format, no duplicates.</summary>
    public void TagIds(string path, IReadOnlyList<string>? ids)
    {
        if (ids is null)
        {
            return;
        }

        if (ids.Any(id => !Modules.TagIds.IsValid(id)) || ids.Distinct(StringComparer.Ordinal).Count() != ids.Count)
        {
            invalidFields.Add(path);
        }
    }

    /// <summary>Checks the ids of list items (format, no duplicates), then validates each item.</summary>
    public void Items<T>(string path, IReadOnlyList<T>? items, Func<T, string> id, Func<string, bool> isValidId,
        Action<PayloadValidator, string, T> validateItem)
    {
        if (items is null)
        {
            return;
        }

        var ids = items.Select(id).ToList();
        if (ids.Any(i => !isValidId(i)) || ids.Distinct(StringComparer.Ordinal).Count() != ids.Count)
        {
            invalidFields.Add(path);
        }

        for (var i = 0; i < items.Count; i++)
        {
            validateItem(this, $"{path}[{i}]", items[i]);
        }
    }
}
