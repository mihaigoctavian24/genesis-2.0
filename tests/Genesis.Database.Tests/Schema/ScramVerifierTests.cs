using Genesis.Database.Tests.Infrastructure;
using Genesis.Migrator.Bootstrap;
using Npgsql;

namespace Genesis.Database.Tests.Schema;

/// <summary>
/// <c>bootstrap</c> sends role passwords as SCRAM-SHA-256 verifiers computed on the client (A-WR-10, SRS-NFR-SEC-02):
/// the verifier matches PostgreSQL's own for the same salt, the server stores it unchanged, and the role logs in with
/// the plaintext.
/// </summary>
public sealed class ScramVerifierTests(PostgresFixture fixture)
{
    private async Task<NpgsqlConnection> SuperuserAsync()
    {
        var connection = new NpgsqlConnection(fixture.SuperuserConnectionString("postgres"));
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        return connection;
    }

    private static async Task<T> ScalarAsync<T>(NpgsqlConnection connection, string sql, params object[] args)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var arg in args)
        {
            command.Parameters.Add(new NpgsqlParameter { Value = arg });
        }

        return (T)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>Sets the password the way bootstrap does: the literal is quoted by format() and carries the verifier.</summary>
    private static async Task SetPasswordAsync(NpgsqlConnection superuser, string role, string secret)
    {
        var statement = await ScalarAsync<string>(superuser, "SELECT format('ALTER ROLE %I PASSWORD %L', $1, $2)", role, secret);
        await ExecuteAsync(superuser, statement);
    }

    private string LoginString(string role, string password) =>
        new NpgsqlConnectionStringBuilder(fixture.SuperuserConnectionString("postgres")) { Username = role, Password = password, Pooling = false }.ConnectionString;

    [Theory]
    [InlineData("pencil")]
    [InlineData("0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF")]
    [InlineData("it's \"quoted\" \\ and spaced $1 %L")]
    public async Task The_client_verifier_equals_the_servers_for_the_same_salt(string password)
    {
        await using var superuser = await SuperuserAsync();
        var role = "scram_kat_" + Guid.NewGuid().ToString("N")[..12];
        await ExecuteAsync(superuser, $"CREATE ROLE {role} LOGIN");
        try
        {
            // The server hashes the plaintext with its own salt; recomputing with that salt must give the same verifier.
            await SetPasswordAsync(superuser, role, password);
            var server = await ScalarAsync<string>(superuser, "SELECT rolpassword FROM pg_authid WHERE rolname = $1", role);
            var salt = Convert.FromBase64String(server.Split('$')[1].Split(':')[1]);
            ScramSha256.CreateVerifier(password, salt).Should().Be(server);
        }
        finally
        {
            await ExecuteAsync(superuser, $"DROP ROLE {role}");
        }
    }

    [Theory]
    [InlineData("pencil")]
    [InlineData("it's \"quoted\" \\ and spaced $1 %L")]
    public async Task A_role_given_only_the_verifier_logs_in_with_the_plaintext(string password)
    {
        await using var superuser = await SuperuserAsync();
        var role = "scram_login_" + Guid.NewGuid().ToString("N")[..12];
        await ExecuteAsync(superuser, $"CREATE ROLE {role} LOGIN");
        try
        {
            var verifier = ScramSha256.CreateVerifier(password);
            await SetPasswordAsync(superuser, role, verifier);
            (await ScalarAsync<string>(superuser, "SELECT rolpassword FROM pg_authid WHERE rolname = $1", role)).Should().Be(verifier);

            await using (var login = new NpgsqlConnection(LoginString(role, password)))
            {
                await login.OpenAsync(TestContext.Current.CancellationToken);
                (await ScalarAsync<string>(login, "SELECT current_user")).Should().Be(role);
            }

            await using var wrong = new NpgsqlConnection(LoginString(role, password + "x"));
            var error = await Assert.ThrowsAsync<PostgresException>(() => wrong.OpenAsync(TestContext.Current.CancellationToken));
            error.SqlState.Should().Be("28P01");
        }
        finally
        {
            await ExecuteAsync(superuser, $"DROP ROLE {role}");
        }
    }

    [Fact]
    public async Task Bootstrap_stored_scram_verifiers_for_the_genesis_roles()
    {
        await using var superuser = await SuperuserAsync();
        foreach (var role in new[] { DatabaseRoles.Migrator, DatabaseRoles.Api, DatabaseRoles.Worker })
        {
            (await ScalarAsync<string>(superuser, "SELECT rolpassword FROM pg_authid WHERE rolname = $1", role))
                .Should().StartWith("SCRAM-SHA-256$4096:", role);
        }
    }

    [Fact]
    public void A_non_ascii_password_is_refused()
    {
        var act = () => ScramSha256.CreateVerifier("parolă");
        act.Should().Throw<InvalidOperationException>();
    }
}
