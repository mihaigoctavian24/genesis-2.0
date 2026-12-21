using System.Globalization;
using System.Text;
using System.Text.Json;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Spaces.Domain;
using Genesis.Api.Modules.Spaces.Persistence;
using Genesis.Api.Modules.Spaces.Public;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace Genesis.Api.Modules.Spaces.Application;

/// <summary>
/// The room search in SQL, for callers inside a transaction of their own (they must not read the cache). One statement, built
/// from validated criteria: every value, the feature keys included, travels as a parameter, the sort is chosen from a fixed
/// list, and paging is by keyset, never <c>OFFSET</c>. It has the same clauses, order and paging as <see cref="RoomFilter"/>.
/// </summary>
internal static class RoomSearch
{
    private const string Select = "SELECT r.id FROM genesis.room r JOIN genesis.building b ON b.id = r.building_id";

    /// <summary>One page of the rooms matching <paramref name="criteria"/>, read inside <paramref name="scope"/>.</summary>
    public static async Task<SpacesResult<RoomSearchPage>> SearchAsync(IUnitOfWorkScope scope, RoomSearchCriteria criteria, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(criteria);

        IReadOnlyList<CursorKey>? after = null;
        if (criteria.Cursor is not null)
        {
            if (!PageCursor.TryDecodeKeys(criteria.Cursor, out var keys) || !RoomOrder.IsCursorOf(criteria.Sort, keys))
            {
                return RoomSearchParser.BadCursor();
            }

            after = keys;
        }

        var statement = new Statement();
        statement.Where(criteria);
        statement.After(criteria.Sort, after);
        var sql = statement.Text(criteria);

        var ids = new List<Guid>();
        await using (var command = new NpgsqlCommand(sql, scope.Connection, scope.Transaction))
        {
            command.Parameters.AddRange(statement.Parameters.ToArray());
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                ids.Add(reader.GetGuid(0));
            }
        }

        var rooms = await LoadAsync(scope, ids, ct);
        return SpacesResult.Success(RoomFilter.Page(rooms, criteria));
    }

    // One query for the rooms and one for their links, then the order of the statement is put back.
    private static async Task<List<RoomInfo>> LoadAsync(IUnitOfWorkScope scope, List<Guid> ids, CancellationToken ct)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        await using var db = scope.CreateDbContext<SpacesDbContext>();
        var wanted = ids.ToArray();
        var rows = await db.Rooms.AsNoTracking()
            .Where(r => wanted.Contains(r.Id))
            .Join(db.Buildings, r => r.BuildingId, b => b.Id, (room, building) => new { Room = room, building.Code })
            .ToListAsync(ct);
        var links = await db.RoomCompositions.AsNoTracking()
            .Where(c => wanted.Contains(c.WholeRoomId) || wanted.Contains(c.PartRoomId))
            .ToListAsync(ct);
        var partsOf = links.ToLookup(c => c.WholeRoomId, c => c.PartRoomId);
        var wholesOf = links.ToLookup(c => c.PartRoomId, c => c.WholeRoomId);
        var byId = rows.ToDictionary(x => x.Room.Id);
        return
        [
            .. ids.Where(byId.ContainsKey).Select(id =>
            {
                var row = byId[id];
                return SpacesViews.ToInfo(row.Room, row.Code, [.. partsOf[id].Order()], [.. wholesOf[id].Order()]);
            }),
        ];
    }

    // A sort key as the statement sees it.
    private sealed record Column(string Expression, bool Nullable, string OrderBy);

    private sealed class Statement
    {
        private readonly List<string> _where = [];

        public List<NpgsqlParameter> Parameters { get; } = [];

        public void Where(RoomSearchCriteria criteria)
        {
            if (criteria.Active is { } active)
            {
                _where.Add($"r.is_active = {Parameter(active, NpgsqlDbType.Boolean)}");
            }

            _where.Add(criteria.Purpose switch
            {
                RoomPurpose.Planning => "NOT r.events_only",
                RoomPurpose.Events => "r.events_only",
                _ => "TRUE",
            });

            if (criteria.Types.Count > 0)
            {
                string[] types = criteria.IncludeVirtual ? [.. criteria.Types, RoomTypes.Virtual] : [.. criteria.Types];
                _where.Add($"r.room_type = ANY({Parameter(types, NpgsqlDbType.Array | NpgsqlDbType.Text)})");
            }
            else if (!criteria.IncludeVirtual)
            {
                _where.Add("r.room_type <> 'virtual'");
            }

            Buildings(criteria);
            if (criteria.Floor is { } floor)
            {
                _where.Add($"r.floor = {Parameter(floor, NpgsqlDbType.Integer)}");
            }

            if (criteria.MinCapacity is { } minimum)
            {
                _where.Add($"(r.capacity IS NULL OR r.capacity >= {Parameter(minimum, NpgsqlDbType.Integer)})");
            }

            if (criteria.Text is { } text)
            {
                var pattern = "%" + text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%";
                _where.Add($"(r.number || ' ' || coalesce(r.name, '')) ILIKE {Parameter(pattern, NpgsqlDbType.Text)}");
            }

            foreach (var clause in criteria.Features)
            {
                _where.Add(Feature(clause));
            }
        }

        public void After(RoomSort sort, IReadOnlyList<CursorKey>? after)
        {
            if (after is null)
            {
                return;
            }

            var columns = Columns(sort);
            var alternatives = new List<string>();
            for (var i = 0; i < columns.Length; i++)
            {
                var terms = new List<string>();
                for (var j = 0; j < i; j++)
                {
                    terms.Add(after[j].Kind == CursorKind.Null
                        ? $"{columns[j].Expression} IS NULL"
                        : $"{columns[j].Expression} IS NOT DISTINCT FROM {KeyParameter(after[j])}");
                }

                if (after[i].Kind == CursorKind.Null)
                {
                    // Nothing sorts after a missing value.
                    continue;
                }

                var key = KeyParameter(after[i]);
                terms.Add(columns[i].Nullable ? $"({columns[i].Expression} > {key} OR {columns[i].Expression} IS NULL)" : $"{columns[i].Expression} > {key}");
                alternatives.Add("(" + string.Join(" AND ", terms) + ")");
            }

            _where.Add(alternatives.Count == 0 ? "FALSE" : "(" + string.Join(" OR ", alternatives) + ")");
        }

        public string Text(RoomSearchCriteria criteria)
        {
            var sql = new StringBuilder(Select);
            sql.Append(" WHERE ").AppendJoin(" AND ", _where);
            sql.Append(" ORDER BY ").AppendJoin(", ", Columns(criteria.Sort).Select(c => c.OrderBy));
            if (criteria.Limit is { } limit)
            {
                sql.Append(" LIMIT ").Append(Parameter(limit + 1, NpgsqlDbType.Integer));
            }

            return sql.ToString();
        }

        private static Column[] Columns(RoomSort sort)
        {
            Column capacity = new("r.capacity", true, "r.capacity NULLS LAST");
            Column name = new("r.name COLLATE \"C\"", true, "r.name COLLATE \"C\" NULLS LAST");
            Column code = new("b.code COLLATE \"C\"", false, "b.code COLLATE \"C\"");
            Column number = new("r.number COLLATE \"C\"", false, "r.number COLLATE \"C\"");
            Column id = new("r.id", false, "r.id");
            return sort switch
            {
                RoomSort.CapacityFit => [capacity, code, number, id],
                RoomSort.Number => [code, number, id],
                _ => [name, code, number, id],
            };
        }

        private void Buildings(RoomSearchCriteria criteria)
        {
            var any = new List<string>();
            if (criteria.BuildingIds.Count > 0)
            {
                any.Add($"b.id = ANY({Parameter(criteria.BuildingIds.ToArray(), NpgsqlDbType.Array | NpgsqlDbType.Uuid)})");
            }

            if (criteria.BuildingCodes.Count > 0)
            {
                any.Add($"b.code = ANY({Parameter(criteria.BuildingCodes.ToArray(), NpgsqlDbType.Array | NpgsqlDbType.Text)})");
            }

            if (any.Count > 0)
            {
                _where.Add("(" + string.Join(" OR ", any) + ")");
            }
        }

        // The key and the comparison value are parameters. A counted feature is read as a number only when it is one.
        private string Feature(FeatureClause clause)
        {
            switch (clause.Comparison)
            {
                case FeatureComparison.IsTrue:
                    return $"r.features @> {Parameter(Contained(clause.Key, static w => w.WriteBooleanValue(true)), NpgsqlDbType.Jsonb)}";
                case FeatureComparison.ValueEquals:
                    var text = clause.Value!;
                    return $"r.features @> {Parameter(Contained(clause.Key, w => w.WriteStringValue(text)), NpgsqlDbType.Jsonb)}";
                case FeatureComparison.NumberEquals:
                    var number = clause.Number.GetValueOrDefault();
                    return $"r.features @> {Parameter(Contained(clause.Key, w => w.WriteNumberValue(number)), NpgsqlDbType.Jsonb)}";
                default:
                    var key = Parameter(clause.Key, NpgsqlDbType.Text);
                    var operand = Parameter(clause.Number.GetValueOrDefault(), NpgsqlDbType.Integer);
                    var op = clause.Comparison == FeatureComparison.AtLeast ? ">=" : "<=";
                    return $"(CASE WHEN jsonb_typeof(r.features -> {key}) = 'number' THEN (r.features ->> {key})::numeric {op} {operand} ELSE FALSE END)";
            }
        }

        private static string Contained(string key, Action<Utf8JsonWriter> writeValue)
        {
            using var stream = new MemoryStream();
            using (var writer = new Utf8JsonWriter(stream))
            {
                writer.WriteStartObject();
                writer.WritePropertyName(key);
                writeValue(writer);
                writer.WriteEndObject();
            }

            return Encoding.UTF8.GetString(stream.ToArray());
        }

        private string KeyParameter(CursorKey key) => key.Kind switch
        {
            CursorKind.Number => Parameter(key.Number, NpgsqlDbType.Bigint),
            CursorKind.Id => Parameter(key.Id, NpgsqlDbType.Uuid),
            _ => Parameter(key.Text!, NpgsqlDbType.Text),
        };

        private string Parameter(object value, NpgsqlDbType type)
        {
            var name = "p" + Parameters.Count.ToString(CultureInfo.InvariantCulture);
            Parameters.Add(new NpgsqlParameter(name, type) { Value = value });
            return "@" + name;
        }
    }
}
