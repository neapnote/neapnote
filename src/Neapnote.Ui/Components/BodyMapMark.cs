namespace Neapnote.Ui.Components;

/// <summary>
/// How a region of the <see cref="BodyMap"/> is shown. <paramref name="Level"/> (0–10) picks the color on the
/// blue-to-red scale, <c>null</c> marks the region without an intensity. <paramref name="Description"/> is read out
/// with the region's name ("Left knee, moderate"), since the color alone carries no text.
/// </summary>
public sealed record BodyMapMark(int? Level, string? Description = null);
