using System.Globalization;
using System.Text.Json;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Academic.Public;
using Genesis.Api.Modules.Exchange.Readers;
using Genesis.Api.Modules.Exchange.Templates;
using Genesis.Api.Modules.Spaces.Public;
using Genesis.Contracts.Spaces;

namespace Genesis.Api.Modules.Exchange.Application.Handlers;

/// <summary>
/// The <c>rooms</c> import: a row is a room, identified by its building code and number. It creates or changes the room through
/// <see cref="IRoomService"/>, the same commands and validators as <c>POST /rooms</c> and <c>PATCH /rooms/{id}</c>. A column left
/// empty keeps the room's current value (the API's absent member), so a sparse file never erases data. The one entity an import
/// creates besides the rooms is a building, and only when the commit says so.
/// </summary>
internal sealed class RoomRowHandler(IRoomService rooms, ICurriculumService academic) : IRowHandler
{
    private const string BuildingMissing = "building-missing";

    public string Kind => ImportKinds.Rooms;

    public string NaturalKey(ImportRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row["building_code"] is { } code && row["number"] is { } number ? $"{code.ToUpperInvariant()}/{number}" : string.Empty;
    }

    public IEnumerable<string> DependsOn(ImportRow row) => [];

    public async Task<RowOutcome> ApplyAsync(IUnitOfWorkScope scope, ImportRow row, ImportContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(context);

        var issues = new List<RowIssue>();
        var code = CellParsing.Required(row, "building_code", issues)?.ToUpperInvariant();
        var number = CellParsing.Required(row, "number", issues);
        var floor = CellParsing.RequiredInteger(row, "floor", issues);
        var roomType = CellParsing.Required(row, "room_type", issues)?.ToLowerInvariant();
        var capacity = CellParsing.OptionalInteger(row, "capacity", issues);
        var policy = row["booking_policy"]?.ToLowerInvariant();
        var features = ParseFeatures(row["features"], issues);
        if (issues.Count > 0)
        {
            return RowOutcome.Error(issues);
        }

        Guid? facultyId = null;
        string? facultyCode = row["priority_faculty"]?.ToUpperInvariant();
        if (facultyCode is not null)
        {
            var faculty = await academic.FindFacultyByCodeAsync(scope, facultyCode, ct);
            if (faculty is null)
            {
                return RowOutcome.Error(new RowIssue(
                    "priority_faculty", ImportSeverity.Error, ErrorCodes.ExchangeImportReferenceNotFound, $"The faculty '{facultyCode}' does not exist.", Value: facultyCode));
            }

            facultyId = faculty.Faculty.Id;
        }

        var wanted = new Wanted(code!, number!, row["name"], floor!.Value, capacity, roomType!, features, facultyId, facultyCode, policy);
        var existing = await rooms.FindByNaturalKeyAsync(scope, wanted.BuildingCode, wanted.Number, ct);
        return existing is null
            ? await CreateAsync(scope, wanted, context, ct)
            : await UpdateAsync(scope, existing.Room, wanted, ct);
    }

    private async Task<RowOutcome> CreateAsync(IUnitOfWorkScope scope, Wanted wanted, ImportContext context, CancellationToken ct)
    {
        var state = context.State<RunState>();
        var warnings = new List<RowIssue>();
        string? signature = null;
        var createdBuilding = false;

        var building = await rooms.FindBuildingByCodeAsync(scope, wanted.BuildingCode, ct);
        if (building is null)
        {
            signature = BuildingMissing;
            if (!context.CreateMissingBuildings)
            {
                return RowOutcome.Error(
                    new RowIssue(
                        "building_code",
                        ImportSeverity.Error,
                        ErrorCodes.ExchangeImportReferenceNotFound,
                        $"The building '{wanted.BuildingCode}' does not exist.",
                        "Add the building first, or confirm that missing buildings are created.",
                        wanted.BuildingCode),
                    signature);
            }

            var created = await rooms.CreateBuildingAsync(scope, new BuildingCreate(wanted.BuildingCode, wanted.BuildingCode), ct);
            if (!created.IsSuccess)
            {
                return RowOutcome.Error(CellParsing.FromSpaces(created.Failure, ColumnOf), signature);
            }

            building = created.Value;
            state.NewBuildings.Add(wanted.BuildingCode);
            createdBuilding = true;
            warnings.Add(new RowIssue(
                "building_code",
                ImportSeverity.Warning,
                ErrorCodes.ExchangeImportBuildingCreated,
                $"The building '{wanted.BuildingCode}' does not exist and is created with its code as its name.",
                Value: wanted.BuildingCode));
        }
        else if (state.NewBuildings.Contains(wanted.BuildingCode))
        {
            signature = BuildingMissing;
        }

        var result = await rooms.CreateAsync(
            scope,
            new RoomCreate(
                building.Building.Id,
                wanted.Number,
                wanted.RoomType,
                wanted.Floor,
                wanted.Capacity,
                wanted.Name,
                wanted.Features?.Element,
                wanted.FacultyId,
                wanted.Policy ?? "open"),
            ct);
        if (!result.IsSuccess)
        {
            if (createdBuilding)
            {
                // The pipeline rolls the row back, building included.
                state.NewBuildings.Remove(wanted.BuildingCode);
            }

            return RowOutcome.Error(CellParsing.FromSpaces(result.Failure, ColumnOf), signature);
        }

        return RowOutcome.Created(result.Value.Room.Id, NewColumns(wanted), warnings, signature);
    }

    private async Task<RowOutcome> UpdateAsync(IUnitOfWorkScope scope, RoomDto current, Wanted wanted, CancellationToken ct)
    {
        var changes = new List<ColumnChange>();
        string? name = null;
        int? floor = null;
        int? capacity = null;
        string? roomType = null;
        JsonElement? features = null;
        Guid? facultyId = null;
        string? policy = null;

        if (wanted.Name is not null && wanted.Name != current.Name)
        {
            name = wanted.Name;
            changes.Add(new("name", current.Name, wanted.Name));
        }

        if (wanted.Floor != current.Floor)
        {
            floor = wanted.Floor;
            changes.Add(new("floor", Text(current.Floor), Text(wanted.Floor)));
        }

        if (wanted.Capacity is { } wantedCapacity && wantedCapacity != current.Capacity)
        {
            capacity = wantedCapacity;
            changes.Add(new("capacity", Text(current.Capacity), Text(wantedCapacity)));
        }

        if (wanted.RoomType != current.RoomType)
        {
            roomType = wanted.RoomType;
            changes.Add(new("room_type", current.RoomType, wanted.RoomType));
        }

        if (wanted.Features is { } wantedFeatures && wantedFeatures.Rendered != Render(current.Features))
        {
            features = wantedFeatures.Element;
            changes.Add(new("features", Render(current.Features), wantedFeatures.Rendered));
        }

        if (wanted.FacultyId is { } wantedFaculty && wantedFaculty != current.PriorityFacultyId)
        {
            facultyId = wantedFaculty;
            changes.Add(new("priority_faculty", await FacultyCodeAsync(scope, current.PriorityFacultyId, ct), wanted.FacultyCode));
        }

        if (wanted.Policy is { } wantedPolicy && wantedPolicy != current.BookingPolicy)
        {
            policy = wantedPolicy;
            changes.Add(new("booking_policy", current.BookingPolicy, wantedPolicy));
        }

        if (changes.Count == 0)
        {
            return RowOutcome.Unchanged(current.Id);
        }

        var result = await rooms.UpdateAsync(
            scope, current.Id, new RoomPatch(null, name, floor, capacity, roomType, features, facultyId, policy), ct);
        return result.IsSuccess
            ? RowOutcome.Updated(current.Id, changes)
            : RowOutcome.Error(CellParsing.FromSpaces(result.Failure, ColumnOf));
    }

    private async Task<string?> FacultyCodeAsync(IUnitOfWorkScope scope, Guid? id, CancellationToken ct) =>
        id is { } facultyId && await academic.FindFacultyAsync(scope, facultyId, ct) is { } faculty ? faculty.Faculty.ShortCode : null;

    private static List<ColumnChange> NewColumns(Wanted wanted)
    {
        var columns = new List<ColumnChange>
        {
            new("building_code", null, wanted.BuildingCode),
            new("number", null, wanted.Number),
        };
        AddIfSet(columns, "name", wanted.Name);
        columns.Add(new("floor", null, Text(wanted.Floor)));
        AddIfSet(columns, "capacity", wanted.Capacity is { } capacity ? Text(capacity) : null);
        columns.Add(new("room_type", null, wanted.RoomType));
        AddIfSet(columns, "features", wanted.Features?.Rendered);
        AddIfSet(columns, "priority_faculty", wanted.FacultyCode);
        AddIfSet(columns, "booking_policy", wanted.Policy);
        return columns;
    }

    private static void AddIfSet(List<ColumnChange> columns, string column, string? value)
    {
        if (value is not null)
        {
            columns.Add(new(column, null, value));
        }
    }

    private static string Text(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string? Text(int? value) => value?.ToString(CultureInfo.InvariantCulture);

    // The template column a field of the room commands belongs to.
    private static string? ColumnOf(string field) => field.Split('.')[0] switch
    {
        "number" => "number",
        "name" => "name",
        "floor" => "floor",
        "capacity" => "capacity",
        "roomType" => "room_type",
        "features" => "features",
        "priorityFacultyId" => "priority_faculty",
        "bookingPolicy" => "booking_policy",
        "buildingId" or "code" => "building_code",
        _ => null,
    };

    // Parses `key=value,key=value`; true and false are booleans, whole numbers are numbers, anything else is text. The room
    // service checks the keys and the types against the feature catalog.
    private static ParsedFeatures? ParseFeatures(string? text, List<RowIssue> issues)
    {
        if (text is null)
        {
            return null;
        }

        var values = new SortedDictionary<string, object>(StringComparer.Ordinal);
        foreach (var part in text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = part.IndexOf('=', StringComparison.Ordinal);
            var key = separator > 0 ? part[..separator].Trim() : string.Empty;
            if (key.Length == 0 || separator == part.Length - 1)
            {
                issues.Add(new RowIssue("features", ImportSeverity.Error, ErrorCodes.ValidationFailed, $"'{part}' is not a key=value pair.", Value: part));
                continue;
            }

            if (!values.TryAdd(key, FeatureValue(part[(separator + 1)..].Trim())))
            {
                issues.Add(new RowIssue("features", ImportSeverity.Error, ErrorCodes.ValidationFailed, $"The feature '{key}' appears more than once.", Value: key));
            }
        }

        if (values.Count == 0 && issues.All(i => i.Column != "features"))
        {
            issues.Add(new RowIssue("features", ImportSeverity.Error, ErrorCodes.ValidationFailed, "The features hold no key=value pair.", Value: text));
        }

        return new ParsedFeatures(
            JsonSerializer.SerializeToElement(values),
            string.Join(',', values.Select(v => $"{v.Key}={RenderValue(v.Value)}")));
    }

    private static object FeatureValue(string text)
    {
        if (text.Equals("true", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (text.Equals("false", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : text;
    }

    private static string RenderValue(object value) => value switch
    {
        bool flag => flag ? "true" : "false",
        int number => number.ToString(CultureInfo.InvariantCulture),
        _ => value.ToString() ?? string.Empty,
    };

    // The features of a stored room in the same `key=value,…` form, ordered by key.
    private static string Render(JsonElement features) =>
        features.ValueKind == JsonValueKind.Object
            ? string.Join(
                ',',
                features.EnumerateObject()
                    .OrderBy(p => p.Name, StringComparer.Ordinal)
                    .Select(p => $"{p.Name}={p.Value.ValueKind switch
                    {
                        JsonValueKind.True => "true",
                        JsonValueKind.False => "false",
                        JsonValueKind.String => p.Value.GetString(),
                        _ => p.Value.GetRawText(),
                    }}"))
            : string.Empty;

    private sealed record Wanted(
        string BuildingCode,
        string Number,
        string? Name,
        int Floor,
        int? Capacity,
        string RoomType,
        ParsedFeatures? Features,
        Guid? FacultyId,
        string? FacultyCode,
        string? Policy);

    private sealed record ParsedFeatures(JsonElement Element, string Rendered);

    /// <summary>What the handler remembers across the rows of one run.</summary>
    internal sealed class RunState
    {
        public HashSet<string> NewBuildings { get; } = new(StringComparer.Ordinal);
    }
}
