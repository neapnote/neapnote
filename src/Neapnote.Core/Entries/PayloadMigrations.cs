using System.Text.Json.Nodes;
using Neapnote.Core.Modules;

namespace Neapnote.Core.Entries;

/// <summary>Upgrades the JSON of <paramref name="Module"/> from <paramref name="FromVersion"/> to the next version.</summary>
internal sealed record PayloadMigration(ModuleId Module, int FromVersion, Func<JsonNode, JsonNode> Migrate);

/// <summary>
/// Registered payload migrations. When a payload changes incompatibly, raise
/// <see cref="ModuleDefinition.PayloadVersion"/> and add a step here.
/// </summary>
internal static class PayloadMigrations
{
    public static readonly IReadOnlyList<PayloadMigration> All =
    [
        new(ModuleId.Hydration, 1, SplitSufficient),
    ];

    /// <summary>
    /// One answer for fluids and salt becomes two. Yes meant both. No does not say which one fell short, so it
    /// becomes "not recorded" rather than a claim about either.
    /// </summary>
    private static JsonNode SplitSufficient(JsonNode node)
    {
        var payload = node.AsObject();
        var sufficient = payload["sufficient"]?.GetValue<bool>();
        payload.Remove("sufficient");
        if (sufficient == true)
        {
            payload["fluidSufficient"] = true;
            payload["saltSufficient"] = true;
        }

        return payload;
    }
}
