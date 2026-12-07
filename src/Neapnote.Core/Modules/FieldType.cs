namespace Neapnote.Core.Modules;

public enum FieldType
{
    /// <summary>Slider 0–10.</summary>
    Scale,

    /// <summary>Five steps, stored as 1–5.</summary>
    EmojiScale,

    Toggle,

    /// <summary>Multiple choice from a catalog plus custom tags.</summary>
    TagSet,

    /// <summary>Single choice from a fixed catalog.</summary>
    Choice,

    /// <summary>Body regions with intensity and kind.</summary>
    BodyMap,

    /// <summary>A duration in minutes.</summary>
    Duration,

    Number,

    /// <summary>An instant in UTC.</summary>
    Timestamp,

    Text,
}
