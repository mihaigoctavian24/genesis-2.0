using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Academic;

/// <summary>
/// SRS-ACA-17 (D-26): a section whose expected size is larger than the largest room of the types its component allows carries a
/// <c>academic.section.capacity_exceeded</c> warning with the ways out; the warning never refuses the change.
/// </summary>
public sealed class SRS_ACA_17_CapacityWarningTests(PostgresFixture fixture) : IAsyncLifetime
{
    private AcademicTestData _academic = null!;
    private OfferingTestData _offerings = null!;

    public async ValueTask InitializeAsync()
    {
        _academic = await AcademicTestData.CreateAsync(fixture, nameof(SRS_ACA_17_CapacityWarningTests));
        _offerings = new OfferingTestData(_academic);
        await _offerings.AddFullPeriodAsync();
    }

    public async ValueTask DisposeAsync() => await _academic.DisposeAsync();

    private HttpClient Sf1 => _academic.Sf(_academic.F1);

    [Fact]
    public async Task SRS_ACA_17_a_section_larger_than_every_room_of_its_types_is_warned_on_put_and_get_and_still_saved()
    {
        // The scenario's only lecture room holds 100 and a lecture may use only amphitheatres and lecture rooms.
        var offered = await _offerings.OfferLectureAsync("CAP1", 2);
        var (before, tag) = await SectionTestData.ReadAsync(Sf1, offered.Offering);
        before.Single().Warnings.Should().BeEmpty();

        var (after, _) = await SectionTestData.ReplaceAsync(Sf1, offered.Offering, [SectionTestData.Input(before.Single()) with { ExpectedSize = 212 }], tag);

        var warning = after.Single().Warnings.Should().ContainSingle().Subject;
        warning.Code.Should().Be("academic.section.capacity_exceeded");
        warning.Data.GetProperty("expectedSize").GetInt32().Should().Be(212);
        warning.Data.GetProperty("largestRoom").GetInt32().Should().Be(100);
        warning.Data.GetProperty("sectionLabel").GetString().Should().Be(before.Single().Label);
        warning.Data.GetProperty("suggestions").EnumerateArray().Select(e => e.GetString()).Should().Equal("split_section", "virtual_room");

        var (read, _) = await SectionTestData.ReadAsync(Sf1, offered.Offering);
        read.Single().ExpectedSize.Should().Be(212);
        read.Single().Warnings.Should().ContainSingle().Which.Code.Should().Be("academic.section.capacity_exceeded");

        var (components, _) = await OfferingTestData.ComponentsAsync(Sf1, offered.Offering);
        components.Single().Sections.Single().Warnings.Should().ContainSingle();
    }

    [Fact]
    public async Task SRS_ACA_17_a_section_that_fits_the_largest_room_has_no_warning()
    {
        var offered = await _offerings.OfferLectureAsync("CAP2", 2);
        var (before, tag) = await SectionTestData.ReadAsync(Sf1, offered.Offering);

        var (after, _) = await SectionTestData.ReplaceAsync(Sf1, offered.Offering, [SectionTestData.Input(before.Single()) with { ExpectedSize = 100 }], tag);

        after.Single().Warnings.Should().BeEmpty();
    }

    [Fact]
    public async Task SRS_ACA_17_a_new_room_of_an_allowed_type_clears_the_warning_and_changes_the_tag()
    {
        var offered = await _offerings.OfferLectureAsync("CAP3", 2);
        var (before, tag) = await SectionTestData.ReadAsync(Sf1, offered.Offering);
        var (warned, warnedTag) = await SectionTestData.ReplaceAsync(Sf1, offered.Offering, [SectionTestData.Input(before.Single()) with { ExpectedSize = 150 }], tag);
        warned.Single().Warnings.Should().ContainSingle();

        await using (var s = await Session.BeginAsync(_academic.Data.Database, DatabaseRoles.Migrator))
        {
            await s.ExecAsync(
                "INSERT INTO room (id, building_id, number, floor, capacity, room_type) VALUES ($1, $2, 'AMF', 0, 300, 'amphitheatre')",
                Guid.CreateVersion7(),
                _academic.Scenario.Building);
            await s.CommitAsync();
        }

        var (read, newTag) = await SectionTestData.ReadAsync(Sf1, offered.Offering);
        read.Single().Warnings.Should().BeEmpty();
        newTag.Should().NotBe(warnedTag);
    }
}
