using System.Reflection;
using System.Runtime.CompilerServices;
using Neapnote.Core.Entries;

namespace Neapnote.Core.Tests.Entries;

/// <summary>
/// Loaded entries are shared between callers without copies (<c>ModuleEntryService</c>, <c>HistoryService</c>), so
/// nothing reachable from an entry may be changeable: only init-only properties, no public fields, and collections
/// only as read-only interfaces.
/// </summary>
public class EntryImmutabilityTests
{
    private const BindingFlags Flags = BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly;

    /// <summary>The entry, every payload, and every record type reachable from their properties.</summary>
    private static readonly IReadOnlyList<Type> Reachable = FindReachable();

    public static TheoryData<Type> EntryTypes()
    {
        var data = new TheoryData<Type>();
        foreach (var type in Reachable)
        {
            data.Add(type);
        }

        return data;
    }

    private static List<Type> FindReachable()
    {
        var found = new List<Type>();
        var pending = new Queue<Type>(typeof(Entry).Assembly.GetTypes()
            .Where(t => t == typeof(Entry) || typeof(ModulePayload).IsAssignableFrom(t)));
        while (pending.TryDequeue(out var type))
        {
            if (found.Contains(type))
            {
                continue;
            }

            found.Add(type);
            foreach (var property in type.GetProperties(Flags))
            {
                var element = Element(property.PropertyType);
                if (element.Assembly == typeof(Entry).Assembly && element is { IsClass: true })
                {
                    pending.Enqueue(element);
                }
            }
        }

        return found;
    }

    private static Type Element(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        return type.IsGenericType ? Element(type.GetGenericArguments()[0]) : type;
    }

    [Fact]
    public void The_check_finds_the_payloads_and_their_items()
    {
        var types = Reachable;

        Assert.Contains(typeof(Entry), types);
        Assert.Contains(typeof(ModulePayload), types);
        Assert.Contains(typeof(SymptomsPayload), types);
        Assert.Contains(typeof(SymptomItem), types);
    }

    [Theory]
    [MemberData(nameof(EntryTypes))]
    public void Values_can_only_be_set_on_creation(Type type)
    {
        Assert.Empty(type.GetFields(Flags));
        foreach (var property in type.GetProperties(Flags))
        {
            if (property.SetMethod is { IsPublic: true } setter)
            {
                Assert.True(
                    setter.ReturnParameter.GetRequiredCustomModifiers().Contains(typeof(IsExternalInit)),
                    $"{type.Name}.{property.Name} has a setter that is not init-only.");
            }

            Assert.True(IsUnchangeable(property.PropertyType), $"{type.Name}.{property.Name} can be changed.");
        }
    }

    private static bool IsUnchangeable(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (type.IsPrimitive || type.IsEnum || type == typeof(string) || type == typeof(decimal)
            || type == typeof(Guid) || type == typeof(DateOnly) || type == typeof(TimeOnly)
            || type == typeof(DateTimeOffset) || type == typeof(TimeSpan))
        {
            return true;
        }

        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IReadOnlyList<>))
        {
            return IsUnchangeable(type.GetGenericArguments()[0]);
        }

        // Reachable records are checked by their own row.
        return Reachable.Contains(type);
    }
}
