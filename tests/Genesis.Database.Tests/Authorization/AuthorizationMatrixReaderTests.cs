namespace Genesis.Database.Tests.Authorization;

/// <summary>D-23: the matrix reader refuses rows it cannot use, naming the row, and the fixtures can seed a case.</summary>
public sealed class AuthorizationMatrixReaderTests(MatrixFixtures fixtures) : IClassFixture<MatrixFixtures>
{
    private const string Valid = """
        version: 1
        endpoints:
          - id: createThing
            request: { route: "POST /api/v1/things", body: "{body.thing}" }
            writes: [thing]
            success: 201
            outcomes:
              admin: { aal1: mfa, aal2: allow }
              faculty_secretariat: { own: allow, other_faculty: hidden }
              teacher: deny
              anonymous: unauthenticated
        """;

    [Fact]
    public void A_valid_sample_expands_into_one_case_per_key()
    {
        var endpoint = AuthorizationMatrix.Parse(Valid).Should().ContainSingle().Subject;

        endpoint.Method.Should().Be("POST");
        endpoint.Route.Should().Be("/api/v1/things");
        endpoint.SuccessStatus.Should().Be(201);
        endpoint.Writes.Should().Equal("thing");
        endpoint.Cases.Select(c => c.Name).Should().BeEquivalentTo(
            "TC_73_createThing_admin_aal1_own",
            "TC_73_createThing_admin_aal2_own",
            "TC_73_createThing_faculty_secretariat_aal1_own",
            "TC_73_createThing_faculty_secretariat_aal1_other_faculty",
            "TC_73_createThing_teacher_aal1_own",
            "TC_73_createThing_anonymous_aal1_own");
        endpoint.Cases.Single(c => c.Role == "admin" && c.Aal == "aal1").Expected.Should().Be(MatrixOutcome.Mfa);
        endpoint.Cases.Single(c => c.Role == "faculty_secretariat" && c.Relation == "other_faculty").Expected.Should().Be(MatrixOutcome.Hidden);
    }

    [Fact]
    public void A_second_factor_session_is_the_default_of_the_elevated_roles_only()
    {
        const string yaml = """
            version: 1
            endpoints:
              - id: readThing
                request: { route: "GET /api/v1/things" }
                outcomes: { admin: allow, general_secretariat: allow, teacher: allow }
            """;

        AuthorizationMatrix.Parse(yaml).Single().Cases.Select(c => (c.Role, c.Aal)).Should().BeEquivalentTo(
            [("admin", "aal2"), ("general_secretariat", "aal2"), ("teacher", "aal1")]);
    }

    [Theory]
    [InlineData("outcomes: { teacher: permit }", "createThing", "unknown outcome 'permit'")]
    [InlineData("outcomes: { janitor: deny }", "createThing", "unknown role 'janitor'")]
    [InlineData("outcomes: { teacher: { aal3: deny } }", "createThing", "unknown key 'aal3'")]
    [InlineData("outcomes: { teacher: { nearby: deny } }", "createThing", "unknown key 'nearby'")]
    public void A_row_with_an_unknown_word_role_or_key_fails_naming_the_row(string outcomes, string row, string message)
    {
        var yaml = $$"""
            version: 1
            endpoints:
              - id: {{row}}
                request: { route: "POST /api/v1/things" }
                writes: []
                {{outcomes}}
            """;

        var failure = Assert.Throws<MatrixFormatException>(() => AuthorizationMatrix.Parse(yaml));

        failure.Message.Should().Contain($"Row '{row}'").And.Contain(message);
    }

    [Fact]
    public void A_mutating_row_without_writes_fails_naming_the_row()
    {
        const string yaml = """
            version: 1
            endpoints:
              - id: deleteThing
                request: { route: "DELETE /api/v1/things/1" }
                outcomes: { teacher: deny }
            """;

        var failure = Assert.Throws<MatrixFormatException>(() => AuthorizationMatrix.Parse(yaml));

        failure.Message.Should().Contain("Row 'deleteThing'").And.Contain("writes");
    }

    [Fact]
    public void A_repeated_operation_id_and_a_wrong_version_are_refused()
    {
        const string twice = """
            version: 1
            endpoints:
              - id: readThing
                request: { route: "GET /a" }
                outcomes: { teacher: allow }
              - id: readThing
                request: { route: "GET /b" }
                outcomes: { teacher: allow }
            """;

        Assert.Throws<MatrixFormatException>(() => AuthorizationMatrix.Parse(twice)).Message.Should().Contain("readThing");
        Assert.Throws<MatrixFormatException>(() => AuthorizationMatrix.Parse("version: 2\nendpoints: []")).Message.Should().Contain("version");
    }

    [Fact]
    public void Two_keys_that_name_the_same_caller_fail_naming_the_row()
    {
        const string yaml = """
            version: 1
            endpoints:
              - id: readThing
                request: { route: "GET /a" }
                outcomes: { admin: { aal2: allow, aal2.own: deny } }
            """;

        var failure = Assert.Throws<MatrixFormatException>(() => AuthorizationMatrix.Parse(yaml));

        failure.Message.Should().Contain("Row 'readThing'").And.Contain("aal2.own").And.Contain("same caller");
    }

    [Fact]
    public void A_deny_may_name_the_refusal_code_and_no_other_outcome_may()
    {
        const string yaml = """
            version: 1
            endpoints:
              - id: readThing
                request: { route: "GET /a" }
                outcomes: { admin: { aal2: "deny:identity.user.role_not_assignable" }, teacher: deny }
            """;

        var cases = AuthorizationMatrix.Parse(yaml).Single().Cases;

        cases.Single(c => c.Role == "admin").ExpectedCode.Should().Be("identity.user.role_not_assignable");
        cases.Single(c => c.Role == "teacher").ExpectedCode.Should().BeNull();
        Assert.Throws<MatrixFormatException>(() => AuthorizationMatrix.Parse(yaml.Replace("deny:identity", "allow:identity", StringComparison.Ordinal)))
            .Message.Should().Contain("only deny may name a code");
    }

    [Fact]
    public void The_file_next_to_the_tests_parses()
    {
        AuthorizationMatrix.LoadFile().Should().NotBeEmpty();
    }

    [Fact]
    public async Task The_fixtures_seed_a_case_and_the_fingerprint_changes_when_a_row_does()
    {
        const string yaml = """
            version: 1
            endpoints:
              - id: suspendUser
                request: { route: "POST /api/v1/users/{rel.user}/suspend" }
                writes: [app_user]
                relation: unrelated
                outcomes: { general_secretariat: allow }
            """;
        var endpoint = AuthorizationMatrix.Parse(yaml).Single();
        var matrixCase = endpoint.Cases.First(c => c.Role == "general_secretariat" && c.Aal == "aal2");
        var before = await fixtures.FingerprintAsync(["app_user", "role_assignment"]);

        var prepared = await fixtures.PrepareAsync(endpoint, matrixCase);
        using var client = prepared.Client;
        using var message = prepared.Message;
        var afterSeed = await fixtures.FingerprintAsync(["app_user", "role_assignment"]);
        var unchanged = await fixtures.FingerprintAsync(["app_user", "role_assignment"]);

        message.RequestUri!.ToString().Should().MatchRegex("^/api/v1/users/[0-9a-f-]{36}/suspend$");
        client.DefaultRequestHeaders.Authorization.Should().NotBeNull();
        afterSeed["app_user"].Should().NotBe(before["app_user"], because: "the case seeded its caller and target");
        unchanged.Should().Equal(afterSeed);
    }
}
