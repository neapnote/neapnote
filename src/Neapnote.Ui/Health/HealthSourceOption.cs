namespace Neapnote.Ui.Health;

/// <summary>An app that wrote data of a kind, with its display name and the days it has data on.</summary>
public sealed record HealthSourceOption(string Origin, string Name, int Days);
