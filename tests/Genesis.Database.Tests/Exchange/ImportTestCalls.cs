using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Genesis.Contracts.Exchange;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Infrastructure;
using Genesis.Database.Tests.Spaces;

namespace Genesis.Database.Tests.Exchange;

/// <summary>Requests and fixtures shared by the import tests; every name and address is fictitious.</summary>
internal static class ImportTestCalls
{
    public const string RoomsHeader = "building_code;number;name;floor;capacity;room_type;features;priority_faculty;booking_policy";

    /// <summary>The text of a rooms file: the header and the given lines, with the given separator.</summary>
    public static string RoomsCsv(IEnumerable<string> lines, char separator = ';', bool bom = false) =>
        (bom ? "﻿" : string.Empty) + string.Join('\n', [RoomsHeader.Replace(';', separator), .. lines.Select(l => l.Replace(';', separator))]) + "\n";

    public static byte[] Utf8(string text) => new UTF8Encoding(false).GetBytes(text);

    /// <summary>A multipart request for <c>POST /imports/{kind}</c>; each call builds its own boundary.</summary>
    public static HttpRequestMessage UploadRequest(string kind, string filename, byte[] content, string? key = null, params (string Name, string Value)[] fields)
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(content);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        form.Add(file, "file", filename);
        foreach (var (name, value) in fields)
        {
            form.Add(new StringContent(value), name);
        }

        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/imports/{kind}") { Content = form };
        if (key is not null)
        {
            request.Headers.TryAddWithoutValidation("Idempotency-Key", key);
        }

        return request;
    }

    public static async Task<HttpResponseMessage> UploadAsync(
        HttpClient client, string kind, string filename, byte[] content, string? key = null, params (string Name, string Value)[] fields)
    {
        using var request = UploadRequest(kind, filename, content, key, fields);
        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    public static Task<HttpResponseMessage> UploadRoomsAsync(HttpClient client, IEnumerable<string> lines, string? key = null, params (string Name, string Value)[] fields) =>
        UploadAsync(client, "rooms", "rooms.csv", Utf8(RoomsCsv(lines)), key, fields);

    public static async Task<ImportJobDto> JobAsync(HttpResponseMessage response, HttpStatusCode expected = HttpStatusCode.Accepted)
    {
        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        response.StatusCode.Should().Be(expected, because: text);
        return (await response.Content.ReadFromJsonAsync<ImportJobDto>(TestContext.Current.CancellationToken))!;
    }

    public static async Task<ImportJobDto> UploadedAsync(HttpClient client, IEnumerable<string> lines, string? key = null, params (string Name, string Value)[] fields)
    {
        using var response = await UploadRoomsAsync(client, lines, key, fields);
        return await JobAsync(response);
    }

    public static Task<HttpResponseMessage> CommitAsync(HttpClient client, Guid id, object? body = null) =>
        client.PostAsJsonAsync($"/api/v1/imports/{id}/commit", body ?? new ImportCommitRequest(), TestContext.Current.CancellationToken);

    public static async Task<HttpResponseMessage> CommitWithKeyAsync(HttpClient client, Guid id, string key, object? body = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/imports/{id}/commit") { Content = JsonContent.Create(body ?? new ImportCommitRequest()) };
        request.Headers.TryAddWithoutValidation("Idempotency-Key", key);
        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    public static Task<HttpResponseMessage> GetAsync(HttpClient client, Guid id) =>
        client.GetAsync($"/api/v1/imports/{id}", TestContext.Current.CancellationToken);

    /// <summary>A client for another account with the given roles: the same host, a different <c>sub</c>.</summary>
    public static HttpClient ClientOf(SpacesTestData data, Guid actor, string roles)
    {
        var client = data.Factory.CreateClient();
        client.DefaultRequestHeaders.Add(TestAuthHandler.UserHeader, actor.ToString());
        client.DefaultRequestHeaders.Add(TestAuthHandler.AalHeader, "aal2");
        client.DefaultRequestHeaders.Add(HeaderSnapshotReader.RolesHeader, roles);
        return client;
    }

    /// <summary>A rows count of a table, as the owner.</summary>
    public static async Task<long> CountAsync(SpacesTestData data, string table)
    {
        await using var s = await Session.BeginAsync(data.Database, DatabaseRoles.Migrator);
        return await s.ScalarAsync<long>($"SELECT count(*) FROM {table}");
    }

    /// <summary>A hash of every row of a table as the owner, so a write or a rewrite of any row changes it.</summary>
    public static async Task<string> FingerprintAsync(SpacesTestData data, string table)
    {
        await using var s = await Session.BeginAsync(data.Database, DatabaseRoles.Migrator);
        return await s.ScalarAsync<string>(
            $"SELECT count(*)::text || ':' || coalesce(sum(hashtextextended(t::text, 0)), 0)::text || ':' || coalesce(sum(t.xmin::text::bigint), 0)::text FROM {table} t");
    }
}
