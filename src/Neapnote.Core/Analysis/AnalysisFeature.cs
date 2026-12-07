using Neapnote.Core.Modules;

namespace Neapnote.Core.Analysis;

public enum FeatureOrigin
{
    Entry,
    Health,
}

/// <summary>
/// One value per day: a number (<see cref="Continuous"/>) or yes/no as 1/0. A day without the value is a gap, never 0.
/// </summary>
/// <param name="Key">
/// Stable key (later stored for "irrelevant"): <c>module.field</c>, <c>module.field:option</c> for a tag, phase or the
/// answer of a toggle, <c>hc.field</c> for Health Connect.
/// </param>
/// <param name="Module">The module the value belongs to; <c>null</c> for heart values (a switch, not a module).</param>
/// <param name="Field">The field key of the module, or the field of <c>HealthDay</c>.</param>
/// <param name="Option">Tag id, phase id or toggle answer (<c>yes</c>/<c>no</c>).</param>
/// <param name="Construct">Features measuring the same thing (own sleep duration and sleep from Health Connect) share it; they never form a pair.</param>
/// <param name="Lead">The module's Minimal field or a Health Connect lead value: first in line for pairs.</param>
public sealed record AnalysisFeature(
    string Key,
    ModuleId? Module,
    FeatureOrigin Origin,
    string Field,
    string? Option,
    bool Continuous,
    string Construct,
    bool Lead);

public enum ConditionCut
{
    /// <summary>The yes/no feature is yes.</summary>
    Present,

    /// <summary>The number is at or below <see cref="AnalysisCondition.Threshold"/> (lower quarter).</summary>
    Low,

    /// <summary>The number is at or above <see cref="AnalysisCondition.Threshold"/> (upper quarter).</summary>
    High,
}

/// <summary>A yes/no statement about a day: the basis of every hint.</summary>
public sealed record AnalysisCondition(AnalysisFeature Feature, ConditionCut Cut, double? Threshold)
{
    public string Key => Cut switch
    {
        ConditionCut.Low => Feature.Key + ".low",
        ConditionCut.High => Feature.Key + ".high",
        _ => Feature.Key,
    };
}
