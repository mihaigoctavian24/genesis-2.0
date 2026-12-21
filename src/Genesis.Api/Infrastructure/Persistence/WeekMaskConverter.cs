using Genesis.Scheduling.Model;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Genesis.Api.Infrastructure.Persistence;

/// <summary>The only EF mapping of a <see cref="WeekMask"/>: a non-negative <c>bigint</c> with bit 0 = week 1 (D-04).</summary>
internal sealed class WeekMaskConverter() : ValueConverter<WeekMask, long>(v => v.ToInt64(), v => WeekMask.FromInt64(v));
