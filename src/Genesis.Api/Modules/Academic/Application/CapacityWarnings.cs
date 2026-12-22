using System.Text.Json;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Academic.Domain;
using Genesis.Api.Modules.Spaces.Public;
using Genesis.Contracts.Academic;

namespace Genesis.Api.Modules.Academic.Application;

/// <summary>
/// The capacity warning of the offering checks (D-26): a section whose expected size is larger than the largest active, physical,
/// not events-only room of the types its component allows cannot be held in one room. It is a hint with the ways out, never a
/// refusal. The sections and the audience share it.
/// </summary>
internal sealed class CapacityWarnings(IRoomService rooms)
{
    // The largest room per set of room types, read once per request: an offering's components share few sets, and an Academic
    // request does not change rooms (code review WR-A-05).
    private readonly Dictionary<string, int?> _largest = new(StringComparer.Ordinal);

    /// <summary>The ways out the warning suggests.</summary>
    public static IReadOnlyList<string> Suggestions { get; } = ["split_section", "virtual_room"];

    /// <summary>The capacity of the largest active, physical, not events-only room of the component's types; null when there is none.</summary>
    public async Task<int?> LargestAsync(IUnitOfWorkScope scope, OfferingComponent component, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(component);

        var key = string.Join(',', component.RoomTypes.Order(StringComparer.Ordinal));
        if (!_largest.TryGetValue(key, out var largest))
        {
            largest = await rooms.LargestEligibleCapacityAsync(scope, component.RoomTypes, ct);
            _largest[key] = largest;
        }

        return largest;
    }

    /// <summary>The warnings of <paramref name="sections"/> of <paramref name="component"/>, by section id; a section without a warning has no entry.</summary>
    public async Task<Dictionary<Guid, IReadOnlyList<WarningDto>>> ForSectionsAsync(
        IUnitOfWorkScope scope,
        OfferingComponent component,
        IReadOnlyCollection<ComponentSection> sections,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(component);
        ArgumentNullException.ThrowIfNull(sections);

        var warnings = new Dictionary<Guid, IReadOnlyList<WarningDto>>();
        if (sections.Count == 0)
        {
            return warnings;
        }

        var largest = await LargestAsync(scope, component, ct);
        foreach (var section in sections)
        {
            if (Evaluate(section.Label, section.ExpectedSize, largest) is { } warning)
            {
                warnings[section.Id] = [warning];
            }
        }

        return warnings;
    }

    /// <summary>
    /// The warning for a section of <paramref name="expectedSize"/> students when the largest room that fits the component holds
    /// <paramref name="largestRoom"/>; null when it fits, or when no room of those types exists (nothing to compare with).
    /// </summary>
    public static WarningDto? Evaluate(string sectionLabel, int expectedSize, int? largestRoom)
    {
        if (largestRoom is not { } largest || expectedSize <= largest)
        {
            return null;
        }

        var data = JsonSerializer.SerializeToElement(
            new { sectionLabel, expectedSize, largestRoom = largest, suggestions = Suggestions },
            JsonSerializerOptions.Web);
        return new WarningDto(
            ErrorCodes.AcademicSectionCapacityExceeded,
            $"The section has {expectedSize} students and the largest room of the allowed types holds {largest}; split the section or use a virtual room.",
            data);
    }
}
