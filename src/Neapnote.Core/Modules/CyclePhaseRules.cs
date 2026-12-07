namespace Neapnote.Core.Modules;

/// <summary>
/// Which cycle phases fit the answer to "menstruating". Yes leaves only the menstrual phase, no leaves the others,
/// not recorded leaves all (nothing is assumed).
/// </summary>
public static class CyclePhaseRules
{
    public const string Menstrual = "menstrual";

    public static bool Allows(bool? menstruating, string phase) => menstruating switch
    {
        true => phase == Menstrual,
        false => phase != Menstrual,
        null => true,
    };

    public static IReadOnlyList<CatalogItem> Allowed(bool? menstruating) =>
        ModuleCatalog.CyclePhases.Where(p => Allows(menstruating, p.Id)).ToList();
}
