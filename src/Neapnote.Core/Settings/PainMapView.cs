namespace Neapnote.Core.Settings;

/// <summary>How the pain card shows the regions; remembered so that someone who prefers the list keeps it.</summary>
public enum PainMapView
{
    /// <summary>The front of the body map. The default; its value must stay 0 so that stored settings without it get it.</summary>
    Front = 0,

    Back = 1,

    /// <summary>The regions as an accessible list instead of the map.</summary>
    List = 2,
}
