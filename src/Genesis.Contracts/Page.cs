namespace Genesis.Contracts;

/// <summary>A page of a cursor-paginated list (P09 §1).</summary>
/// <typeparam name="T">The item type.</typeparam>
/// <param name="Items">The items of this page, in the order of the list.</param>
/// <param name="NextCursor">The opaque cursor of the next page, or null on the last page.</param>
/// <param name="HasMore">True when another page follows.</param>
public sealed record Page<T>(IReadOnlyList<T> Items, string? NextCursor, bool HasMore);
