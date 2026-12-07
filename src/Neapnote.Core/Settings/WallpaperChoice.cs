namespace Neapnote.Core.Settings;

public enum WallpaperChoice
{
    /// <summary>The plain background. The default; its value must stay 0 so that stored settings without it get it.</summary>
    None = 0,

    /// <summary>A soft indigo gradient.</summary>
    Dusk = 1,

    /// <summary>A soft sage gradient.</summary>
    Mist = 2,

    /// <summary>A soft sand-rose gradient.</summary>
    Dawn = 3,

    /// <summary>The person's own picture, stored encrypted apart from the preferences (<see cref="WallpaperImageStore"/>).</summary>
    Custom = 4,
}
