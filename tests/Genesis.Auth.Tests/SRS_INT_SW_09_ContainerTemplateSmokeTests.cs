using System.Net;
using System.Net.Http.Headers;
using ClosedXML.Excel;
using Genesis.Auth.Tests.Infrastructure;

namespace Genesis.Auth.Tests;

/// <summary>
/// SRS-INT-SW-09 in the production image: the workbook library works in the chiseled container (no fonts, no native libraries),
/// and the 10 MB limit of an upload is answered by the real Kestrel as 413. It runs from <c>scripts/local/smoke-import-template.sh</c>,
/// which publishes the image, starts it beside a throwaway database and the local Supabase stack, and names the account to
/// sign in as; without <c>GENESIS_API_CONTAINER_URL</c> it is skipped.
/// </summary>
[Collection(LocalSupabaseAuth.Name)]
[Trait("Category", "SupabaseLocal")]
public sealed class SRS_INT_SW_09_ContainerTemplateSmokeTests(AuthStackFixture stack)
{
    /// <summary>The general-secretariat address the script wrote into the init file of the container's database.</summary>
    public const string AccountVariable = "GENESIS_SMOKE_ACCOUNT_EMAIL";

    private const string Workbook = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task SRS_INT_SW_09_the_container_serves_the_rooms_template_as_a_workbook_and_refuses_an_oversized_upload_with_413()
    {
        Assert.SkipUnless(LocalSupabase.Available, LocalSupabase.SkipReason);
        var container = Environment.GetEnvironmentVariable(AuthStackFixture.ContainerApiVariable);
        var email = Environment.GetEnvironmentVariable(AccountVariable);
        Assert.SkipWhen(string.IsNullOrEmpty(container) || string.IsNullOrEmpty(email), $"Run scripts/local/smoke-import-template.sh: it sets {AuthStackFixture.ContainerApiVariable} and {AccountVariable}.");

        var account = await stack.RegisterAsync(email!, Ct);
        (await stack.Get(account, "/api/v1/me", Ct)).StatusCode.Should().Be(HttpStatusCode.OK, because: "the first request provisions the invited account");
        await stack.EnrolTotpAsync(account, Ct);

        using var template = await stack.Get(account, "/api/v1/imports/templates/rooms", Ct);

        template.StatusCode.Should().Be(HttpStatusCode.OK, because: await template.Content.ReadAsStringAsync(Ct));
        template.Content.Headers.ContentType!.MediaType.Should().Be(Workbook);
        var bytes = await template.Content.ReadAsByteArrayAsync(Ct);
        bytes.Length.Should().BeGreaterThan(0);
        bytes.Take(2).Should().Equal(0x50, 0x4B);
        using var workbook = new XLWorkbook(new MemoryStream(bytes));
        workbook.Worksheets.Select(w => w.Name).Should().Contain("rooms");
        workbook.Worksheet("rooms").Cell(1, 1).GetString().Should().NotBeNullOrWhiteSpace();

        // The limit is Kestrel's: the test host used by the database tests has none, so only the container proves it.
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(new byte[11 * 1024 * 1024]);
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        form.Add(file, "file", "rooms.csv");
        using var upload = new HttpRequestMessage(HttpMethod.Post, "/api/v1/imports/rooms") { Content = form };
        upload.Headers.Authorization = new AuthenticationHeaderValue("Bearer", account.AccessToken);
        using var refused = await stack.Api.SendAsync(upload, Ct);

        refused.StatusCode.Should().Be(HttpStatusCode.RequestEntityTooLarge);
        (await AuthStackFixture.ProblemCodeAsync(refused, Ct)).Should().Be("request.payload_too_large");
    }
}
