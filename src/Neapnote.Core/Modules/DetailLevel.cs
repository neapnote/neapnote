namespace Neapnote.Core.Modules;

/// <summary>
/// How many fields a module shows. Higher levels always include the fields of lower levels.
/// </summary>
public enum DetailLevel
{
    Minimal = 0,
    Standard = 1,
    Detailed = 2,
}
