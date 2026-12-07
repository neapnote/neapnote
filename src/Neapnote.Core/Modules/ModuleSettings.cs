namespace Neapnote.Core.Modules;

/// <summary>Per-person configuration of one module.</summary>
public sealed record ModuleSettings(ModuleId Module, bool Enabled, int Order, DetailLevel DetailLevel)
{
    /// <summary>Built-in tags the person has hidden, per TagSet field.</summary>
    public HiddenCatalogTags HiddenTags { get; init; } = HiddenCatalogTags.None;

    /// <summary>
    /// All modules at the Minimal level: the onboarding suggestion first, in its order and enabled,
    /// then the rest in catalog order.
    /// </summary>
    public static IReadOnlyList<ModuleSettings> CreateDefaults() =>
        ModuleCatalog.Suggested
            .Concat(ModuleCatalog.All.Select(m => m.Id).Except(ModuleCatalog.Suggested))
            .Select((id, i) => new ModuleSettings(id, ModuleCatalog.EnabledByDefault.Contains(id), i, DetailLevel.Minimal))
            .ToList();

    /// <summary>
    /// Brings a stored or edited list into shape: the first entry per module wins, modules that are missing
    /// (e.g. added in a later version) come back with their defaults at the end, and orders are renumbered gap-free and levels that the module does not offer are lowered to the nearest one it does.
    /// </summary>
    public static IReadOnlyList<ModuleSettings> Normalize(IEnumerable<ModuleSettings> modules)
    {
        var known = modules
            .Where(m => Enum.IsDefined(m.Module))
            .DistinctBy(m => m.Module)
            .OrderBy(m => m.Order)
            .ToList();
        var missing = CreateDefaults().Where(d => known.All(m => m.Module != d.Module));

        return known.Concat(missing)
            .Select((m, i) => m with { Order = i, DetailLevel = ModuleCatalog.Get(m.Module).ClampLevel(m.DetailLevel) })
            .ToList();
    }

    /// <summary>True when the modules are in the default order (see <see cref="ResetOrder"/>).</summary>
    public static bool IsDefaultOrder(IEnumerable<ModuleSettings> modules) =>
        Normalize(modules).Select(m => m.Module).SequenceEqual(CreateDefaults().Select(m => m.Module));

    /// <summary>
    /// Puts the modules back into the default order (onboarding suggestion first, then catalog order).
    /// Everything else (enabled, level, hidden tags) stays as it is.
    /// </summary>
    public static IReadOnlyList<ModuleSettings> ResetOrder(IEnumerable<ModuleSettings> modules)
    {
        var current = Normalize(modules).ToDictionary(m => m.Module);
        return CreateDefaults().Select((d, i) => current[d.Module] with { Order = i }).ToList();
    }

    /// <summary>
    /// Moves a module by <paramref name="offset"/> places in the order (negative = up). The result is clamped to the
    /// ends of the list; an unknown module leaves the list unchanged.
    /// </summary>
    public static IReadOnlyList<ModuleSettings> Move(IEnumerable<ModuleSettings> modules, ModuleId module, int offset)
    {
        var list = Normalize(modules).ToList();
        var index = list.FindIndex(m => m.Module == module);
        if (index < 0)
        {
            return list;
        }

        var target = Math.Clamp(index + offset, 0, list.Count - 1);
        var moved = list[index];
        list.RemoveAt(index);
        list.Insert(target, moved);
        return Normalize(list.Select((m, i) => m with { Order = i }));
    }
}
