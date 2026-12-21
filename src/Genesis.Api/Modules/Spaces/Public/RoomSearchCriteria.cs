namespace Genesis.Api.Modules.Spaces.Public;

/// <summary>The order of a room search.</summary>
public enum RoomSort
{
    /// <summary>The smallest sufficient room first: capacity ascending, then building code and number; virtual rooms last.</summary>
    CapacityFit,

    /// <summary>Building code, then room number.</summary>
    Number,

    /// <summary>Name (rooms without one last), then building code and number.</summary>
    Name,
}

/// <summary>What the rooms of a search are wanted for.</summary>
public enum RoomPurpose
{
    /// <summary>Timetable planning: rooms used only for events are left out.</summary>
    Planning,

    /// <summary>Events: only the rooms used only for events.</summary>
    Events,

    /// <summary>Every room.</summary>
    All,
}

/// <summary>How a feature clause compares a room's feature with its operand.</summary>
public enum FeatureComparison
{
    /// <summary>The boolean feature is true.</summary>
    IsTrue,

    /// <summary>The counted feature equals the number.</summary>
    NumberEquals,

    /// <summary>The counted feature is at least the number.</summary>
    AtLeast,

    /// <summary>The counted feature is at most the number.</summary>
    AtMost,

    /// <summary>The enum or text feature equals the value.</summary>
    ValueEquals,
}

/// <summary>One validated feature condition of a room search: the key is in the catalog and the operand fits its type.</summary>
/// <param name="Key">The catalog key.</param>
/// <param name="Comparison">How the room's value is compared.</param>
/// <param name="Number">The number for a counted feature.</param>
/// <param name="Value">The value for an enum or text feature.</param>
public sealed record FeatureClause(string Key, FeatureComparison Comparison, int? Number = null, string? Value = null);

/// <summary>
/// The room-search parameters as a client sends them, before they are checked against the room-feature catalog. Repeated
/// <c>type</c> and <c>building</c> values are alternatives; every <c>feature</c> expression must hold.
/// </summary>
/// <param name="Building">Building identifiers or codes.</param>
/// <param name="Floor">Floor.</param>
/// <param name="MinCapacity">Fewest seats; a virtual room has no limit.</param>
/// <param name="Type">Room types.</param>
/// <param name="Feature">Feature expressions: <c>key</c>, <c>key&gt;=n</c>, <c>key&lt;=n</c>, <c>key=n</c> or <c>key:value</c>.</param>
/// <param name="Q">Text found in the number or the name.</param>
/// <param name="Active">Only active (true) or only inactive (false) rooms; both when absent.</param>
/// <param name="Purpose"><c>planning</c> (default), <c>events</c> or <c>all</c>.</param>
/// <param name="IncludeVirtual">Whether virtual rooms are listed although no type names them.</param>
/// <param name="Sort"><c>capacityFit</c> (default with a minimum capacity), <c>number</c> or <c>name</c>.</param>
/// <param name="Cursor">The cursor of the previous page.</param>
/// <param name="Limit">Items per page, 1 to 200; 50 when absent.</param>
public sealed record RoomSearchQuery(
    IReadOnlyList<string>? Building = null,
    int? Floor = null,
    int? MinCapacity = null,
    IReadOnlyList<string>? Type = null,
    IReadOnlyList<string>? Feature = null,
    string? Q = null,
    bool? Active = null,
    string? Purpose = null,
    bool? IncludeVirtual = null,
    string? Sort = null,
    string? Cursor = null,
    int? Limit = null);

/// <summary>A room search whose every value has been checked: it can be run on the cached list or in SQL.</summary>
public sealed record RoomSearchCriteria
{
    /// <summary>Buildings by identifier; with <see cref="BuildingCodes"/>, a room in any of them matches.</summary>
    public IReadOnlyList<Guid> BuildingIds { get; init; } = [];

    /// <summary>Buildings by code.</summary>
    public IReadOnlyList<string> BuildingCodes { get; init; } = [];

    /// <summary>Floor.</summary>
    public int? Floor { get; init; }

    /// <summary>Fewest seats; virtual rooms pass.</summary>
    public int? MinCapacity { get; init; }

    /// <summary>Room types; a room of any of them matches. Empty means every physical type.</summary>
    public IReadOnlyList<string> Types { get; init; } = [];

    /// <summary>Feature conditions; all must hold.</summary>
    public IReadOnlyList<FeatureClause> Features { get; init; } = [];

    /// <summary>Text found, ignoring case, in the room's number and name.</summary>
    public string? Text { get; init; }

    /// <summary>Only active (true) or only inactive (false) rooms; both when null.</summary>
    public bool? Active { get; init; }

    /// <summary>What the rooms are wanted for.</summary>
    public RoomPurpose Purpose { get; init; } = RoomPurpose.Planning;

    /// <summary>Lists virtual rooms although no type names them.</summary>
    public bool IncludeVirtual { get; init; }

    /// <summary>The order of the result.</summary>
    public RoomSort Sort { get; init; } = RoomSort.Number;

    /// <summary>The cursor of the previous page, checked against <see cref="Sort"/>.</summary>
    public string? Cursor { get; init; }

    /// <summary>Items per page; null returns every match.</summary>
    public int? Limit { get; init; }
}

/// <summary>One page of a room search.</summary>
/// <param name="Items">The rooms of the page, in the order asked for.</param>
/// <param name="NextCursor">The cursor of the next page; null on the last.</param>
/// <param name="HasMore">Whether another page follows.</param>
public sealed record RoomSearchPage(IReadOnlyList<RoomInfo> Items, string? NextCursor, bool HasMore);
