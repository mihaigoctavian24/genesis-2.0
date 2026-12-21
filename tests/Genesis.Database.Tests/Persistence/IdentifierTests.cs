using Genesis.Api.Modules.Identity.Domain;

namespace Genesis.Database.Tests.Persistence;

/// <summary>SRS-DAT-03: domain identifiers are UUID v7.</summary>
public sealed class IdentifierTests
{
    private const int Batches = 10;
    private const int PerBatch = 100;

    private static long Timestamp(Guid id)
    {
        Span<byte> bytes = stackalloc byte[16];
        id.TryWriteBytes(bytes, bigEndian: true, out _).Should().BeTrue();
        long value = 0;
        for (var i = 0; i < 6; i++)
        {
            value = (value << 8) | bytes[i];
        }

        return value;
    }

    private static void AssertV7(Guid id)
    {
        Span<byte> bytes = stackalloc byte[16];
        id.TryWriteBytes(bytes, bigEndian: true, out _).Should().BeTrue();
        (bytes[6] >> 4).Should().Be(7, because: $"{id} must carry version 7");
        (bytes[8] >> 6).Should().Be(0b10, because: $"{id} must carry the RFC 9562 variant");
    }

    [Fact]
    public void Ids_generated_by_the_domain_are_version_7_with_the_rfc_variant()
    {
        for (var i = 0; i < PerBatch; i++)
        {
            AssertV7(new RoleAssignment(Guid.CreateVersion7(), "admin").Id);
        }
    }

    [Fact]
    public async Task The_timestamp_prefix_does_not_decrease_across_milliseconds()
    {
        // Within one millisecond the order is not asserted (F10); batches are separated by at least two.
        var previousMax = 0L;
        for (var batch = 0; batch < Batches; batch++)
        {
            var timestamps = Enumerable.Range(0, PerBatch).Select(_ => Timestamp(new RoleAssignment(Guid.CreateVersion7(), "admin").Id)).ToArray();
            timestamps.Min().Should().BeGreaterThanOrEqualTo(previousMax);
            previousMax = timestamps.Max();
            await Task.Delay(3, TestContext.Current.CancellationToken);
        }

        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        previousMax.Should().BeInRange(now - 60_000, now + 1_000, because: "the 48-bit prefix is a Unix millisecond timestamp");
    }
}
