using System.Text.Json;
using System.Text.RegularExpressions;
using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Caching;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Audit.Public;
using Genesis.Api.Modules.Spaces.Domain;
using Genesis.Api.Modules.Spaces.Persistence;
using Genesis.Api.Modules.Spaces.Public;
using Genesis.Contracts.Spaces;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Spaces.Application;

/// <summary>A catalog entry with whether the request created it.</summary>
/// <param name="View">The entry and its entity tag.</param>
/// <param name="Created">True when the key was new.</param>
internal sealed record RoomFeaturePut(RoomFeatureView View, bool Created);

/// <summary>
/// The editable room-feature catalog (SRS-SPA-04, SRS-NFR-FLX-06): a new equipment key is a row, not a schema change. Everyone
/// signed in reads it; the general secretariat and administrators write it. A change that would leave rooms with a value the
/// catalog no longer accepts is refused.
/// </summary>
internal sealed partial class RoomFeatures(
    IUnitOfWork unitOfWork,
    ICallerContext caller,
    ReferenceDataCache cache,
    SpacesRowsCache rows,
    IAuditWriter audit)
{
    /// <summary>The catalog by sort order, with the entity tag of the collection.</summary>
    public async Task<SpacesResult<RoomFeaturesView>> ListAsync(CancellationToken ct)
    {
        var features = await rows.FeaturesAsync(ct);
        return SpacesResult.Success(new RoomFeaturesView(
            [.. features.Select(f => f.Feature)],
            SpacesViews.CollectionTag("room-features", features.Select(f => f.ETag))));
    }

    /// <summary>
    /// Creates the feature <paramref name="key"/> or replaces its definition. Replacing needs the row's entity tag in
    /// <c>If-Match</c> (428 absent, 412 stale). Changing the type of a feature rooms use, or removing an enum option they use, is 409.
    /// </summary>
    public async Task<SpacesResult<RoomFeaturePut>> PutAsync(string key, RoomFeatureUpsert? body, HttpRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        var errors = new Dictionary<string, string[]>();
        if (!KeyPattern().IsMatch(key))
        {
            errors["key"] = ["A key starts with a lowercase letter and has up to 50 lowercase letters, digits and underscores."];
        }

        if (body is null)
        {
            errors["body"] = ["A feature definition is required."];
            return SpacesValidation.InvalidResult<RoomFeaturePut>(errors, "The room feature is not valid.");
        }

        var labelRo = SpacesValidation.Required(body.LabelRo, "labelRo", SpacesValidation.MaxLabelLength, errors);
        var labelEn = SpacesValidation.Required(body.LabelEn, "labelEn", SpacesValidation.MaxLabelLength, errors);
        var options = CheckType(body, errors);
        if (body.SortOrder is < 0 or > 100_000)
        {
            errors["sortOrder"] = ["The sort order is between 0 and 100000."];
        }

        if (errors.Count > 0)
        {
            return SpacesValidation.InvalidResult<RoomFeaturePut>(errors, "The room feature is not valid.");
        }

        var context = await caller.GetRlsContextAsync(ct);
        await using var scope = await unitOfWork.BeginAsync(context, ct);
        await using var db = scope.CreateDbContext<SpacesDbContext>();
        try
        {
            var existing = await db.RoomFeatureDefinitions.FirstOrDefaultAsync(f => f.Key == key, ct);
            var created = existing is null;
            var diff = new SortedDictionary<string, object>(StringComparer.Ordinal);
            RoomFeatureDefinition definition;
            if (existing is null)
            {
                definition = new RoomFeatureDefinition(key) { CreatedBy = context.UserId };
                db.RoomFeatureDefinitions.Add(definition);
            }
            else
            {
                definition = existing;
                if (await RefusedAsync(db, request, definition, ct) is { } refused)
                {
                    return SpacesResult.Failed<RoomFeaturePut>(refused);
                }

                if (await InUseConflictAsync(db, definition, body.ValueType, options, ct) is { } conflict)
                {
                    return SpacesResult.Failed<RoomFeaturePut>(StatusCodes.Status409Conflict, ErrorCodes.SpacesRoomFeatureInUse, conflict);
                }
            }

            var optionsJson = options is null ? null : JsonSerializer.Serialize(options);
            Set(diff, "label_ro", definition.LabelRo, labelRo!, created, v => definition.LabelRo = v);
            Set(diff, "label_en", definition.LabelEn, labelEn!, created, v => definition.LabelEn = v);
            Set(diff, "value_type", definition.ValueType, body.ValueType, created, v => definition.ValueType = v);
            if (created || !SameOptions(definition.OptionsJson, optionsJson))
            {
                diff["options"] = new { old = definition.OptionsJson is null ? null : JsonSerializer.Deserialize<string[]>(definition.OptionsJson), @new = options };
                definition.OptionsJson = optionsJson;
            }

            if (created || definition.IsFilterable != body.IsFilterable)
            {
                diff["is_filterable"] = new { old = created ? (bool?)null : definition.IsFilterable, @new = body.IsFilterable };
                definition.IsFilterable = body.IsFilterable;
            }

            if (created || definition.SortOrder != body.SortOrder)
            {
                diff["sort_order"] = new { old = created ? (int?)null : definition.SortOrder, @new = body.SortOrder };
                definition.SortOrder = body.SortOrder;
            }

            await db.SaveChangesAsync(ct);
            if (diff.Count > 0)
            {
                using var document = JsonSerializer.SerializeToDocument(diff);
                await audit.WriteAsync(
                    scope,
                    new AuditEntry(created ? "create" : "update", "room_feature_definition", SpacesViews.KeyId(key), Diff: document),
                    ct);
            }

            cache.InvalidateAfterCommit(scope, ReferenceTags.Spaces);
            await scope.CommitAsync(ct);
            return SpacesResult.Success(new RoomFeaturePut(SpacesViews.ToView(definition), created));
        }
        catch (DbUpdateConcurrencyException)
        {
            // Another request changed the row between the load and the save.
            db.ChangeTracker.Clear();
            var current = await db.RoomFeatureDefinitions.AsNoTracking().FirstOrDefaultAsync(f => f.Key == key, ct);
            return SpacesResult.Failed<RoomFeaturePut>(new SpacesFailure(
                StatusCodes.Status412PreconditionFailed,
                ErrorCodes.PreconditionFailed,
                "The resource changed since it was read; fetch it again and retry.",
                CurrentETag: current is null ? null : SpacesViews.ToView(current).ETag));
        }
        catch (Exception exception) when (exception is not OperationCanceledException && SpacesErrors.Translate<RoomFeaturePut>(exception) is { } failure)
        {
            return failure;
        }
    }

    // The row tag only comes back from the PUT itself, so a client that has read the catalog could never replace an entry; the
    // tag of the catalog (the ETag of the list) is accepted as well, since it names the state of every entry, this one included.
    private static Task<SpacesFailure?> RefusedAsync(SpacesDbContext db, HttpRequest request, RoomFeatureDefinition definition, CancellationToken ct) =>
        SpacesPreconditions.CheckRowOrCollectionAsync(
            request,
            SpacesViews.ToView(definition).ETag,
            async () => SpacesViews.CollectionTag(
                "room-features",
                (await db.RoomFeatureDefinitions.AsNoTracking().ToListAsync(ct)).Select(f => SpacesViews.ToView(f).ETag)));

    private static string[]? CheckType(RoomFeatureUpsert body, Dictionary<string, string[]> errors)
    {
        if (!FeatureTypes.All.Contains(body.ValueType))
        {
            errors["valueType"] = ["The type must be one of: " + string.Join(", ", FeatureTypes.All) + "."];
            return null;
        }

        if (body.ValueType != FeatureTypes.Enum)
        {
            if (body.Options is { Count: > 0 })
            {
                errors["options"] = ["Only an enum feature has options."];
            }

            return null;
        }

        if (body.Options is not { Count: > 0 and <= SpacesValidation.MaxOptions })
        {
            errors["options"] = [$"An enum feature has 1 to {SpacesValidation.MaxOptions} options."];
            return null;
        }

        var cleaned = new List<string>();
        foreach (var option in body.Options)
        {
            var trimmed = option?.Trim();
            if (string.IsNullOrEmpty(trimmed) || trimmed.Length > SpacesValidation.MaxOptionLength || trimmed.Any(char.IsControl))
            {
                errors["options"] = [$"An option has 1 to {SpacesValidation.MaxOptionLength} characters and no control characters."];
                return null;
            }

            cleaned.Add(trimmed);
        }

        if (cleaned.Distinct(StringComparer.Ordinal).Count() != cleaned.Count)
        {
            errors["options"] = ["An option is listed more than once."];
            return null;
        }

        return [.. cleaned];
    }

    private static async Task<string?> InUseConflictAsync(
        SpacesDbContext db, RoomFeatureDefinition definition, string newType, string[]? newOptions, CancellationToken ct)
    {
        var key = definition.Key;
        if (definition.ValueType != newType)
        {
            return await db.Database.SqlQuery<bool>($"SELECT EXISTS (SELECT 1 FROM genesis.room WHERE jsonb_exists(features, {key})) AS \"Value\"").SingleAsync(ct)
                ? "Rooms use this feature, so its type cannot change."
                : null;
        }

        if (newType != FeatureTypes.Enum || definition.OptionsJson is null)
        {
            return null;
        }

        var removed = (JsonSerializer.Deserialize<string[]>(definition.OptionsJson) ?? []).Except(newOptions ?? [], StringComparer.Ordinal).ToArray();
        return removed.Length > 0
            && await db.Database.SqlQuery<bool>($"SELECT EXISTS (SELECT 1 FROM genesis.room WHERE features ->> {key} = ANY({removed})) AS \"Value\"").SingleAsync(ct)
            ? "Rooms use an option that would be removed."
            : null;
    }

    private static void Set(SortedDictionary<string, object> diff, string column, string old, string value, bool created, Action<string> assign)
    {
        if (created || !string.Equals(old, value, StringComparison.Ordinal))
        {
            diff[column] = new { old = created ? null : old, @new = value };
            assign(value);
        }
    }

    private static bool SameOptions(string? stored, string? wanted) =>
        (stored, wanted) switch
        {
            (null, null) => true,
            (null, _) or (_, null) => false,
            _ => JsonSerializer.Deserialize<string[]>(stored)!.SequenceEqual(JsonSerializer.Deserialize<string[]>(wanted)!, StringComparer.Ordinal),
        };

    [GeneratedRegex(@"^[a-z][a-z0-9_]{0,49}$", RegexOptions.CultureInvariant)]
    private static partial Regex KeyPattern();
}
