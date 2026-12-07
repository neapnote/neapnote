namespace Neapnote.Core.Settings;

public enum FontChoice
{
    /// <summary>Soft and calm. The default; its value must stay 0 so that stored settings without a font get it.</summary>
    Nunito = 0,
    /// <summary>Atkinson Hyperlegible Next: maximum legibility.</summary>
    Atkinson = 1,
    Figtree = 2,
}
