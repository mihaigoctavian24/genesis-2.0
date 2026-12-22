using System.Net;
using ClosedXML.Excel;
using Genesis.Api.Modules.Exchange.Templates;
using Genesis.Contracts.Exchange;
using Genesis.Contracts.Spaces;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Infrastructure;
using Genesis.Database.Tests.Spaces;

namespace Genesis.Database.Tests.Exchange;

/// <summary>
/// SRS-INT-SW-09 and SRS-EXC-01 through the API: the same rooms read from a workbook or from a CSV with either separator and a
/// byte-order mark, the template that comes back with rows, and the files the import refuses (wrong format, too large, too many rows).
/// </summary>
public sealed class SRS_INT_SW_09_ImportFormatTests(PostgresFixture fixture) : IAsyncLifetime
{
    private const string Workbook = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private SpacesTestData _data = null!;
    private BuildingDto _building = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _data = await SpacesTestData.CreateAsync(fixture, nameof(SRS_INT_SW_09_ImportFormatTests));
        _building = await _data.CreateBuildingAsync("BX");
    }

    public async ValueTask DisposeAsync() => await _data.DisposeAsync();

    private static readonly string[] Lines =
    [
        "BX;101;Sala 101;1;30;seminar;projector=true;;open",
        "BX;102;;2;60;lecture_room;;;",
        "BX;L1;Laborator;0;24;computer_lab;pcs=24;;",
    ];

    private static IReadOnlyList<string> Summary(ImportJobDto job) =>
        [.. job.Report!.Changes.Select(c => $"{c.Row}|{c.Class}|{c.Key}|{string.Join(',', c.Columns.Select(x => $"{x.Column}={x.New}"))}")];

    [Fact]
    public async Task SRS_INT_SW_09_a_csv_with_either_separator_or_a_byte_order_mark_gives_the_same_report()
    {
        var semicolon = await ImportTestCalls.UploadedAsync(_data.AsSg(), Lines);
        Summary(semicolon).Should().HaveCount(3);

        foreach (var (name, content) in new (string, byte[])[]
                 {
                     ("comma", ImportTestCalls.Utf8(ImportTestCalls.RoomsCsv(Lines.Select(l => l.Replace(';', ',')), ','))),
                     ("bom", ImportTestCalls.Utf8(ImportTestCalls.RoomsCsv(Lines, bom: true))),
                     ("tab", ImportTestCalls.Utf8(ImportTestCalls.RoomsCsv(Lines.Select(l => l.Replace(';', '\t')), '\t'))),
                 })
        {
            using var response = await ImportTestCalls.UploadAsync(_data.AsSg(), "rooms", "rooms.csv", content);
            var job = await ImportTestCalls.JobAsync(response);
            Summary(job).Should().Equal(Summary(semicolon), because: name);
            job.Report!.Fingerprint.Should().Be(semicolon.Report!.Fingerprint, because: name);
        }
    }

    [Fact]
    public async Task SRS_INT_SW_09_an_explicit_separator_is_honoured()
    {
        var content = ImportTestCalls.Utf8(ImportTestCalls.RoomsCsv(Lines));

        using var right = await ImportTestCalls.UploadAsync(_data.AsSg(), "rooms", "rooms.csv", content, null, ("separator", ";"));
        (await ImportTestCalls.JobAsync(right)).Rows.Should().Be(3);

        await CalendarApiCalls.ExpectProblemAsync(
            await ImportTestCalls.UploadAsync(_data.AsSg(), "rooms", "rooms.csv", content, null, ("separator", ",")),
            HttpStatusCode.UnprocessableEntity,
            "exchange.import.missing_column",
            Ct);
        await CalendarApiCalls.ExpectProblemAsync(
            await ImportTestCalls.UploadAsync(_data.AsSg(), "rooms", "rooms.csv", content, null, ("separator", "xx")),
            HttpStatusCode.UnprocessableEntity,
            "exchange.import.invalid_format",
            Ct);
    }

    [Fact]
    public async Task SRS_INT_SW_09_the_downloaded_template_read_back_with_rows_is_a_validated_job()
    {
        using var download = await _data.AsSg().GetAsync("/api/v1/imports/templates/rooms", Ct);
        download.StatusCode.Should().Be(HttpStatusCode.OK);
        download.Content.Headers.ContentType!.MediaType.Should().Be(Workbook);
        download.Content.Headers.ContentDisposition!.FileNameStar.Should().Be("genesis-rooms.xlsx");
        var bytes = await download.Content.ReadAsByteArrayAsync(Ct);
        bytes.Take(2).Should().Equal((byte)'P', (byte)'K');

        using var workbook = new XLWorkbook(new MemoryStream(bytes));
        var sheet = workbook.Worksheet("rooms");
        string[][] rows = [["BX", "101", "Sala 101", "1", "30", "seminar"], ["BX", "102", "", "2", "60", "lecture_room"]];
        for (var r = 0; r < rows.Length; r++)
        {
            for (var c = 0; c < rows[r].Length; c++)
            {
                sheet.Cell(r + 2, c + 1).Value = rows[r][c];
            }
        }

        using var filled = new MemoryStream();
        workbook.SaveAs(filled);

        using var response = await ImportTestCalls.UploadAsync(_data.AsSg(), "rooms", "rooms.xlsx", filled.ToArray());
        var job = await ImportTestCalls.JobAsync(response);
        (job.Status, job.Rows, job.Valid, job.Errors).Should().Be(("validated", 2, 2, 0));
        job.Report!.Changes.Select(c => c.Key).Should().Equal("BX/101", "BX/102");
    }

    [Fact]
    public async Task SRS_INT_SW_09_a_formula_cell_is_a_row_error_and_is_not_evaluated()
    {
        var template = TemplateWriter.Write(TemplateDefinitions.Get("rooms"));
        using var workbook = new XLWorkbook(new MemoryStream(template));
        var sheet = workbook.Worksheet("rooms");
        sheet.Cell(2, 1).Value = "BX";
        sheet.Cell(2, 2).Value = "101";
        sheet.Cell(2, 4).Value = "1";
        sheet.Cell(2, 5).FormulaA1 = "=10+20";
        sheet.Cell(2, 6).Value = "seminar";
        using var file = new MemoryStream();
        workbook.SaveAs(file);

        using var response = await ImportTestCalls.UploadAsync(_data.AsSg(), "rooms", "rooms.xlsx", file.ToArray());

        var job = await ImportTestCalls.JobAsync(response);
        job.Status.Should().Be("invalid");
        job.Report!.Issues.Should().Contain(i => i.Row == 2 && i.Column == "capacity" && i.Code == "exchange.import.formula_not_allowed");
    }

    [Theory]
    [InlineData("rooms.txt", "BX;101")]
    [InlineData("rooms.xlsx", "this is not a workbook")]
    [InlineData("rooms.csv", "PK\u0003\u0004 and then nothing a workbook has")]
    public async Task SRS_INT_SW_09_a_file_that_is_not_a_workbook_or_a_csv_is_422(string filename, string content)
    {
        await CalendarApiCalls.ExpectProblemAsync(
            await ImportTestCalls.UploadAsync(_data.AsSg(), "rooms", filename, ImportTestCalls.Utf8(content)),
            HttpStatusCode.UnprocessableEntity,
            "exchange.import.invalid_format",
            Ct);
    }

    [Fact]
    public async Task SRS_INT_SW_09_a_file_over_10_MB_is_413()
    {
        var content = new byte[11 * 1024 * 1024];
        Array.Fill(content, (byte)'a');

        await CalendarApiCalls.ExpectProblemAsync(
            await ImportTestCalls.UploadAsync(_data.AsSg(), "rooms", "rooms.csv", content), HttpStatusCode.RequestEntityTooLarge, "request.payload_too_large", Ct);
    }

    [Fact]
    public async Task SRS_INT_SW_09_a_file_with_more_than_5000_rows_is_422()
    {
        var lines = Enumerable.Range(1, 5001).Select(n => $"BX;{n};;1;30;seminar;;;");

        await CalendarApiCalls.ExpectProblemAsync(
            await ImportTestCalls.UploadRoomsAsync(_data.AsSg(), lines), HttpStatusCode.UnprocessableEntity, "exchange.import.too_many_rows", Ct);
    }

    [Fact]
    public async Task SRS_INT_SW_09_a_file_with_5000_rows_is_accepted()
    {
        var lines = Enumerable.Range(1, 5000).Select(n => $"BX;{n};;1;30;seminar;;;");

        var job = await ImportTestCalls.UploadedAsync(_data.AsSg(), lines);

        (job.Status, job.Rows, job.Valid).Should().Be(("validated", 5000, 5000));
        (await ImportTestCalls.CountAsync(_data, "room")).Should().Be(0);
    }

    [Fact]
    public async Task SRS_INT_SW_09_a_header_only_file_and_a_form_without_a_file_are_refused()
    {
        await CalendarApiCalls.ExpectProblemAsync(
            await ImportTestCalls.UploadRoomsAsync(_data.AsSg(), []), HttpStatusCode.UnprocessableEntity, "exchange.import.invalid", Ct);

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/imports/rooms") { Content = new MultipartFormDataContent { { new StringContent("x"), "other" } } };
        await CalendarApiCalls.ExpectProblemAsync(
            await _data.AsSg().SendAsync(request, Ct), HttpStatusCode.BadRequest, "request.malformed", Ct);

        using var json = new HttpRequestMessage(HttpMethod.Post, "/api/v1/imports/rooms") { Content = JsonContent.Create(new { a = 1 }) };
        (await _data.AsSg().SendAsync(json, Ct)).StatusCode.Should().Be(HttpStatusCode.UnsupportedMediaType);
    }

    [Fact]
    public async Task SRS_INT_SW_09_the_templates_follow_the_rights_of_each_kind()
    {
        foreach (var kind in ImportKinds.All)
        {
            (await _data.AsSf().GetAsync($"/api/v1/imports/templates/{kind}", Ct)).StatusCode
                .Should().Be(kind is "rooms" or "users" ? HttpStatusCode.Forbidden : HttpStatusCode.OK, because: kind);
            (await _data.AsSg().GetAsync($"/api/v1/imports/templates/{kind}", Ct)).StatusCode
                .Should().Be(kind is "rooms" or "users" ? HttpStatusCode.OK : HttpStatusCode.Forbidden, because: kind);
        }

        (await _data.AsTeacher().GetAsync("/api/v1/imports/templates/rooms", Ct)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await _data.Anonymous().GetAsync("/api/v1/imports/templates/rooms", Ct)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await _data.AsSg().GetAsync("/api/v1/imports/templates/sandwiches", Ct)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        _building.Code.Should().Be("BX");
    }
}
