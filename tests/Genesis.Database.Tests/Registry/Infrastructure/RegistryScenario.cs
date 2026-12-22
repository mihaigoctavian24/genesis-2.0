using System.Globalization;
using System.Text.Json;
using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Registry.Infrastructure;

/// <summary>
/// A room registry the size of a real university's (D-49): faculties, buildings and 300 rooms generated from a fixed seed out of
/// the shapes of the demo rooms (type, capacity, floor, equipment, events-only), with a few divisible rooms and inactive rooms.
/// Equipment keys are the ones of the seeded room-feature catalog. Every name is fictitious.
/// </summary>
public static class RegistryScenario
{
    /// <summary>The seed the tests use; the same seed always gives the same rooms.</summary>
    public const int DefaultSeed = 0x5EED;

    private static readonly string[] BuildingCodes = ["A", "B", "C", "D", "E1", "E2"];

    /// <summary>A room of the scenario in the form the reference filter of a test reads.</summary>
    /// <param name="Id">Identifier.</param>
    /// <param name="BuildingId">The building's identifier.</param>
    /// <param name="BuildingCode">The building's code.</param>
    /// <param name="Number">Room number, unique across the scenario.</param>
    /// <param name="Name">Display name, when it has one.</param>
    /// <param name="Floor">Floor.</param>
    /// <param name="Capacity">Seats; null for a virtual room.</param>
    /// <param name="RoomType">Room type.</param>
    /// <param name="Features">Equipment, a JSON object.</param>
    /// <param name="EventsOnly">Whether the room is used only for events.</param>
    /// <param name="IsActive">Whether the room is active.</param>
    public sealed record SeededRoom(
        Guid Id,
        Guid BuildingId,
        string BuildingCode,
        string Number,
        string? Name,
        int Floor,
        int? Capacity,
        string RoomType,
        JsonElement Features,
        bool EventsOnly,
        bool IsActive);

    // type, seats, floor, equipment, events only: the demo rooms' shapes, without ids, names or source columns.
    private sealed record Shape(string RoomType, int? Capacity, int Floor, string Features, bool EventsOnly);

    private static readonly Shape[] Shapes =
    [
        new("amphitheatre", 200, 1, """{"projector":true,"smartboard":true,"accessible":true,"video_conf":true}""", false),
        new("amphitheatre", 200, 3, """{"projector":true,"smartboard":true,"accessible":true}""", false),
        new("lecture_room", 120, 1, """{"projector":true,"smartboard":true,"accessible":true}""", false),
        new("lecture_room", 100, 2, """{"projector":true,"smartboard":true,"accessible":true,"video_conf":true}""", false),
        new("lecture_room", 140, 3, """{"projector":true,"smartboard":true,"accessible":true}""", false),
        new("lecture_room", 100, 4, """{"projector":true,"accessible":true}""", false),
        new("lecture_room", 180, 5, """{"projector":true,"smartboard":true,"accessible":true,"video_conf":true}""", false),
        new("lecture_room", 180, 5, """{"projector":true,"smartboard":true,"accessible":true}""", false),
        new("lecture_room", 180, 5, """{"projector":true,"smartboard":true,"accessible":true}""", false),
        new("studio", 80, 5, """{"projector":true,"smartboard":true,"accessible":true}""", false),
        new("lecture_room", 80, 1, """{"projector":true,"accessible":true}""", false),
        new("lecture_room", 80, 1, """{"projector":true,"accessible":true}""", false),
        new("seminar", 30, 0, """{"projector":true,"accessible":true}""", false),
        new("seminar", 30, 1, """{"projector":true,"smartboard":true,"accessible":true}""", false),
        new("seminar", 30, 1, """{"projector":true,"accessible":true}""", false),
        new("seminar", 30, 1, """{"projector":true,"smartboard":true,"accessible":true}""", false),
        new("seminar", 30, 1, """{"projector":true,"accessible":true}""", false),
        new("seminar", 30, 1, """{"projector":true,"smartboard":true,"accessible":true}""", false),
        new("seminar", 30, 1, """{"projector":true,"accessible":true}""", false),
        new("seminar", 30, 1, """{"projector":true,"smartboard":true,"accessible":true}""", false),
        new("seminar", 30, 1, """{"projector":true,"accessible":true}""", false),
        new("seminar", 30, 1, """{"projector":true,"accessible":true}""", false),
        new("seminar", 30, 3, """{"projector":true,"smartboard":true,"accessible":true}""", false),
        new("seminar", 30, 3, """{"projector":true,"accessible":true}""", false),
        new("seminar", 30, 3, """{"projector":true,"smartboard":true,"accessible":true}""", false),
        new("seminar", 30, 3, """{"projector":true,"accessible":true}""", false),
        new("seminar", 30, 3, """{"projector":true,"smartboard":true,"accessible":true}""", false),
        new("seminar", 30, 3, """{"projector":true,"accessible":true}""", false),
        new("seminar", 30, 3, """{"projector":true,"smartboard":true,"accessible":true}""", false),
        new("seminar", 30, 3, """{"projector":true,"smartboard":true,"accessible":true}""", false),
        new("seminar", 30, 3, """{"projector":true,"accessible":true}""", false),
        new("seminar", 30, 4, """{"projector":true,"accessible":true}""", false),
        new("seminar", 30, 4, """{"projector":true,"accessible":true}""", false),
        new("seminar", 30, 4, """{"projector":true,"accessible":true}""", false),
        new("seminar", 30, 4, """{"projector":true,"accessible":true}""", false),
        new("seminar", 30, 5, """{"projector":true,"smartboard":true,"accessible":true}""", false),
        new("seminar", 30, 5, """{"projector":true,"smartboard":true,"accessible":true}""", false),
        new("seminar", 30, 5, """{"projector":true,"smartboard":true,"accessible":true}""", false),
        new("seminar", 30, 5, """{"projector":true,"smartboard":true,"accessible":true}""", false),
        new("seminar", 30, 5, """{"projector":true,"smartboard":true,"accessible":true}""", false),
        new("seminar", 30, 2, """{"projector":true,"accessible":true}""", false),
        new("seminar", 30, 2, """{"projector":true,"accessible":true}""", false),
        new("seminar", 30, 2, """{"projector":true,"accessible":true}""", false),
        new("seminar", 30, 2, """{"projector":true,"accessible":true}""", false),
        new("seminar", 30, 4, """{"projector":true,"accessible":true}""", false),
        new("seminar", 30, 4, """{"projector":true,"accessible":true}""", false),
        new("seminar", 30, 4, """{"projector":true,"accessible":true}""", false),
        new("seminar", 30, 4, """{"projector":true,"accessible":true}""", false),
        new("computer_lab", 30, 2, """{"projector":true,"accessible":true,"pcs":25,"os":"windows"}""", false),
        new("computer_lab", 30, 3, """{"projector":true,"smartboard":true,"accessible":true,"pcs":25,"os":"linux"}""", false),
        new("computer_lab", 30, 4, """{"projector":true,"accessible":true,"pcs":25,"os":"macos"}""", false),
        new("computer_lab", 30, 4, """{"projector":true,"accessible":true,"pcs":25,"os":"windows"}""", false),
        new("computer_lab", 30, 5, """{"projector":true,"accessible":true,"pcs":25,"os":"linux"}""", false),
        new("computer_lab", 30, 5, """{"projector":true,"accessible":true,"pcs":25,"os":"macos"}""", false),
        new("computer_lab", 30, 5, """{"projector":true,"accessible":true,"pcs":30,"os":"windows"}""", false),
        new("computer_lab", 30, 5, """{"projector":true,"accessible":true,"pcs":25,"os":"linux"}""", false),
        new("lab", 25, 3, """{"projector":true,"accessible":true}""", false),
        new("lab", 25, 4, """{"projector":true,"accessible":true}""", false),
        new("lab", 25, 4, """{"projector":true,"accessible":true}""", false),
        new("lab", 30, 2, """{"projector":true,"accessible":true}""", false),
        new("lab", 20, 0, """{"projector":true,"accessible":true}""", false),
        new("lab", 20, 0, """{"projector":true,"accessible":true}""", false),
        new("sport", 30, 2, """{"accessible":true}""", false),
        new("sport", 30, 2, """{"projector":true,"accessible":true}""", false),
        new("amphitheatre", 450, 0, """{"projector":true,"accessible":true}""", true),
        new("lecture_room", 60, 0, """{"projector":true,"accessible":true}""", true),
        new("sport", 250, 0, """{}""", false),
        new("sport", 250, 0, """{}""", false),
        new("sport", 250, 0, """{}""", false),
        new("virtual", null, 0, """{}""", false),
        new("lab", 10, 0, """{}""", false),
        new("lab", 30, 4, """{"projector":true}""", false),
        new("sport", 30, 0, """{}""", false),
    ];

    /// <summary>Three faculties and their identifiers, for the rooms that belong to one.</summary>
    public static async Task<IReadOnlyList<Guid>> SeedFacultiesAsync(TestDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);

        var ids = new List<Guid>();
        await using var s = await Session.BeginAsync(database, DatabaseRoles.Migrator);
        foreach (var code in new[] { "RGA", "RGB", "RGC" })
        {
            var id = Guid.CreateVersion7();
            await s.ExecAsync("INSERT INTO faculty (id, short_code, name, color) VALUES ($1, $2, $3, '#778899')", id, code, "Facultatea " + code);
            ids.Add(id);
        }

        await s.CommitAsync();
        return ids;
    }

    /// <summary>
    /// Inserts <paramref name="count"/> rooms in six buildings, always including a 32-seat room, a 300-seat room, virtual rooms,
    /// events-only rooms, inactive rooms and divisible pairs, and returns them. The rooms are written with SQL, so a host that has
    /// cached the room list must be told (<c>InvalidateReferenceDataAsync("ref:spaces")</c>).
    /// </summary>
    public static async Task<IReadOnlyList<SeededRoom>> SeedRoomsAsync(TestDatabase database, int count = 300, int seed = DefaultSeed)
    {
        ArgumentNullException.ThrowIfNull(database);

        var faculties = await SeedFacultiesAsync(database);
        var random = new Random(seed);
        var buildings = BuildingCodes.ToDictionary(code => code, _ => Guid.CreateVersion7());
        var rooms = new List<SeededRoom>(count);
        await using var s = await Session.BeginAsync(database, DatabaseRoles.Migrator);
        foreach (var (code, id) in buildings)
        {
            await s.ExecAsync("INSERT INTO building (id, code, name) VALUES ($1, $2, $3)", id, code, "Corp " + code);
        }

        for (var i = 0; i < count; i++)
        {
            var shape = i switch
            {
                0 => new Shape("seminar", 32, 1, """{"projector":true,"accessible":true}""", false),
                1 => new Shape("amphitheatre", 300, 0, """{"projector":true,"smartboard":true,"accessible":true}""", false),
                _ => Shapes[random.Next(Shapes.Length)],
            };

            var code = BuildingCodes[i < 2 ? 0 : random.Next(BuildingCodes.Length)];
            var capacity = shape.Capacity is { } seats && i >= 2 && random.Next(4) == 0 ? seats + (random.Next(1, 4) * 2) : shape.Capacity;
            var active = i < 2 || random.Next(12) != 0;
            var number = (100 + i).ToString(CultureInfo.InvariantCulture);
            var name = random.Next(3) == 0 ? NameOf(shape.RoomType, number) : null;
            var policy = i >= 2 && shape.RoomType != "virtual" && random.Next(15) == 0 ? "priority" : "open";
            Guid? faculty = policy == "open" ? null : faculties[random.Next(faculties.Count)];
            var room = new SeededRoom(Guid.CreateVersion7(), buildings[code], code, number, name, shape.Floor, capacity, shape.RoomType, JsonElement.Parse(shape.Features), shape.EventsOnly, active);
            await s.ExecAsync(
                "INSERT INTO room (id, building_id, number, name, floor, capacity, room_type, features, priority_faculty_id, booking_policy, is_active, events_only) " +
                "VALUES ($1, $2, $3, $4, $5, $6, $7, $8::jsonb, $9, $10, $11, $12)",
                room.Id, room.BuildingId, room.Number, room.Name, (short)room.Floor, room.Capacity, room.RoomType, shape.Features, faculty, policy, room.IsActive, room.EventsOnly);
            rooms.Add(room);
        }

        await ComposeAsync(s, rooms, random);
        await s.CommitAsync();
        return rooms;
    }

    // Five divisible rooms: a large active room with two active seminar rooms of the same building as its parts.
    private static async Task ComposeAsync(Session s, List<SeededRoom> rooms, Random random)
    {
        var used = new HashSet<Guid>();
        var wholes = rooms.Where(r => r is { IsActive: true, EventsOnly: false, Capacity: >= 60, RoomType: "lecture_room" or "amphitheatre" }).OrderBy(_ => random.Next()).Take(5);
        foreach (var whole in wholes)
        {
            var parts = rooms
                .Where(r => r is { IsActive: true, RoomType: "seminar" } && r.BuildingId == whole.BuildingId && !used.Contains(r.Id))
                .Take(2)
                .ToList();
            if (parts.Count < 2)
            {
                continue;
            }

            used.Add(whole.Id);
            foreach (var part in parts)
            {
                used.Add(part.Id);
                await s.ExecAsync("INSERT INTO room_composition (whole_room_id, part_room_id) VALUES ($1, $2)", whole.Id, part.Id);
            }
        }
    }

    private static string NameOf(string roomType, string number) => roomType switch
    {
        "lab" or "computer_lab" => "Laborator " + number,
        "amphitheatre" => "Amfiteatrul " + number,
        "virtual" => "Online " + number,
        _ => "Sala " + number,
    };
}
