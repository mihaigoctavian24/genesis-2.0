using System.Reflection;
using System.Text.Json;
using Genesis.Contracts.Calendar;

namespace Genesis.Api.Tests.Calendar;

public sealed class CalendarContractsTests
{
    // The options minimal APIs bind request bodies with.
    private static readonly JsonSerializerOptions Api = new(JsonSerializerDefaults.Web);

    private static readonly Assembly ContractsAssembly = typeof(AcademicYearDto).Assembly;

    public static TheoryData<Type, string> RequestBodiesWithAnUnknownMember() => new()
    {
        { typeof(AcademicYearCreate), """{"label":"2026-2027","startDate":"2026-10-01","endDate":"2027-09-30","status":"planning"}""" },
        { typeof(SemesterCreateItem), """{"number":1,"startDate":"2026-10-01","endDate":"2027-01-31","vacations":[],"status":"planning"}""" },
        { typeof(DateRangeDto), """{"first":"2026-12-24","last":"2027-01-03","isDefault":true}""" },
        { typeof(SemesterCreate), """{"academicYearId":"0197a1c2-0000-7000-8000-000000000001","number":1,"startDate":"2026-10-01","endDate":"2027-01-31","vacations":[],"status":"teaching"}""" },
        { typeof(SemesterCreate), """{"academicYearId":"0197a1c2-0000-7000-8000-000000000001","number":1,"startDate":"2026-10-01","endDate":"2027-01-31","vacations":[],"copyStructureFrom":"0197a1c2-0000-7000-8000-000000000002"}""" },
        { typeof(SemesterCreate), """{"academicYearId":"0197a1c2-0000-7000-8000-000000000001","number":1,"startDate":"2026-10-01","endDate":"2027-01-31","vacations":[],"copyFrom":"0197a1c2-0000-7000-8000-000000000002"}""" },
        { typeof(SemesterPatch), """{"status":"planning","createdBy":"0197a1c2-0000-7000-8000-000000000003"}""" },
        { typeof(TeachingWeekUpdate), """{"monday":"2026-10-05","parity":"odd"}""" },
        { typeof(DeliveryPeriodInput), """{"code":"M1","label":"Modulul 1","weeks":[1,2],"weekMask":3}""" },
        { typeof(DeliveryPeriodInput), """{"code":"M1","label":"Modulul 1","weeks":[1,2],"isDefault":true}""" },
        { typeof(CalendarExceptionCreate), """{"day":"2026-12-25","kind":"holiday","id":"0197a1c2-0000-7000-8000-000000000004"}""" },
        { typeof(PlanningPhaseInput), """{"phaseNo":1,"startsOn":"2026-09-01","endsOn":"2026-09-30","name":"x"}""" },
        { typeof(DayWindowDto), """{"start":"08:00","end":"20:00","extra":1}""" },
        { typeof(TimeGridCreate), """{"name":"g","tickMinutes":30,"dayWindow":{},"startTimes":[],"id":"0197a1c2-0000-7000-8000-000000000005"}""" },
        { typeof(TimeGridPatch), """{"name":"g","isDefault":true}""" },
    };

    [Theory]
    [MemberData(nameof(RequestBodiesWithAnUnknownMember))]
    public void F15D13ARequestBodyWithAnUnknownMemberIsRefused(Type request, string json)
    {
        var act = () => JsonSerializer.Deserialize(json, request, Api);

        act.Should().Throw<JsonException>();
    }

    [Fact]
    public void D13APeriodMaskAboveTwoToTheFiftyThirdRoundTripsAsAJsonNumber()
    {
        const long mask = 0x4000000000003FFF;
        var dto = new DeliveryPeriodDto(Guid.CreateVersion7(), "FULL", "Semestru", 1, 63, mask, [1, 2, 63], IsDefault: true, LabelEn: null);

        var json = JsonSerializer.Serialize(dto, Api);
        using var document = JsonDocument.Parse(json);
        var maskElement = document.RootElement.GetProperty("weekMask");
        var back = JsonSerializer.Deserialize<DeliveryPeriodDto>(json, Api);

        maskElement.ValueKind.Should().Be(JsonValueKind.Number);
        maskElement.GetInt64().Should().Be(mask);
        document.RootElement.GetProperty("weeks").ValueKind.Should().Be(JsonValueKind.Array);
        back!.WeekMask.Should().Be(mask);
    }

    [Fact]
    public void F15APatchWithOnlyAStatusLeavesTheDatesAbsent()
    {
        var patch = JsonSerializer.Deserialize<SemesterPatch>("""{"status":"planning"}""", Api);

        patch!.Status.Should().Be("planning");
        patch.StartDate.Should().BeNull();
        patch.EndDate.Should().BeNull();
    }

    [Fact]
    public void F15ATimeGridPatchWithOnlyANameLeavesTheRestAbsent()
    {
        var patch = JsonSerializer.Deserialize<TimeGridPatch>("""{"name":"Grila nouă"}""", Api);

        patch!.TickMinutes.Should().BeNull();
        patch.DayWindow.Should().BeNull();
        patch.StartTimes.Should().BeNull();
    }

    [Fact]
    public void AValidYearBodyWithACopySourceIsBound()
    {
        const string json = """{"label":"2027-2028","startDate":"2027-10-01","endDate":"2028-09-30","copyFrom":"0197a1c2-0000-7000-8000-000000000002","semesters":null}""";

        var body = JsonSerializer.Deserialize<AcademicYearCreate>(json, Api);

        body!.CopyFrom.Should().NotBeNull();
        body.StartDate.Should().Be(new DateOnly(2027, 10, 1));
    }

    [Fact]
    public void D17ASemesterCreateBodyHasNoCopyMember()
    {
        var names = typeof(SemesterCreate).GetProperties().Select(p => p.Name);

        names.Should().NotContain(["CopyFrom", "CopyStructureFrom"]);
    }

    [Fact]
    public void D13CreateBodiesCarryNoServerOwnedMembers()
    {
        string[] forbidden = ["Id", "Status", "IsDefault", "WeekMask", "CreatedBy"];
        Type[] createBodies =
        [
            typeof(AcademicYearCreate), typeof(SemesterCreateItem), typeof(SemesterCreate), typeof(DeliveryPeriodInput),
            typeof(CalendarExceptionCreate), typeof(TimeGridCreate),
        ];

        foreach (var body in createBodies)
        {
            body.GetProperties().Select(p => p.Name).Should().NotIntersectWith(forbidden, because: body.Name);
        }
    }

    [Fact]
    public void EveryCalendarRequestRecordDisallowsUnmappedMembers()
    {
        var requests = ContractsAssembly.GetTypes()
            .Where(t => t.Namespace == "Genesis.Contracts.Calendar" && t.IsPublic
                && (t.Name.EndsWith("Create", StringComparison.Ordinal) || t.Name.EndsWith("Patch", StringComparison.Ordinal)
                    || t.Name.EndsWith("Input", StringComparison.Ordinal) || t.Name.EndsWith("Update", StringComparison.Ordinal)
                    || t.Name is nameof(SemesterCreateItem) or nameof(DateRangeDto) or nameof(DayWindowDto)))
            .ToList();

        requests.Should().HaveCountGreaterThanOrEqualTo(10);
        foreach (var request in requests)
        {
            request.GetCustomAttribute<System.Text.Json.Serialization.JsonUnmappedMemberHandlingAttribute>()
                .Should().NotBeNull(request.Name);
        }
    }

    [Fact]
    public void ContractTypesExposeNoSchedulingTypesAndMasksOnlyAsLong()
    {
        var calendarTypes = ContractsAssembly.GetTypes().Where(t => t.Namespace == "Genesis.Contracts.Calendar" && t.IsPublic).ToList();

        calendarTypes.Should().NotBeEmpty();
        foreach (var property in calendarTypes.SelectMany(t => t.GetProperties()))
        {
            property.PropertyType.Namespace.Should().NotStartWith("Genesis.Scheduling", property.Name);
            if (property.Name == "WeekMask")
            {
                property.PropertyType.Should().Be<long>();
            }
        }
    }
}
