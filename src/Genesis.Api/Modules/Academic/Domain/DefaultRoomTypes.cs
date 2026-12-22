namespace Genesis.Api.Modules.Academic.Domain;

/// <summary>
/// The room types a component starts with, by activity type, until a secretariat chooses others. A lecture takes an
/// amphitheatre or a lecture room, a seminar a seminar or lecture room, a laboratory a laboratory or computer laboratory, a
/// project a seminar room. Every value is one of the room types of <c>room.room_type</c>.
/// </summary>
internal static class DefaultRoomTypes
{
    /// <summary>The room types of an activity; a lecture's when the activity is unknown.</summary>
    public static string[] For(string activityType) => activityType switch
    {
        "seminar" => ["seminar", "lecture_room"],
        "lab" => ["lab", "computer_lab"],
        "project" => ["seminar"],
        _ => ["amphitheatre", "lecture_room"],
    };
}
