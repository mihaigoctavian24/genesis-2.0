using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Bookings.Application;
using Npgsql;

namespace Genesis.Database.Tests.Registry;

/// <summary>The translation of server errors into typed ledger conflicts, on synthetic errors (no database needed).</summary>
public sealed class LedgerErrorsTests
{
    private static PostgresException Error(string sqlState, string? constraint = null, string message = "refused") =>
        new(message, "ERROR", "ERROR", sqlState, constraintName: constraint);

    [Theory]
    [InlineData("23514", "commitment_during_ck", ErrorCodes.CommitmentInvalid)]
    [InlineData("23514", "commitment_leaf_group", ErrorCodes.CommitmentInvalid)]
    [InlineData("23503", "commitment_room_id_fkey", ErrorCodes.CommitmentInvalid)]
    [InlineData("22000", null, ErrorCodes.CommitmentInvalid)]
    [InlineData("23P01", "commitment_no_overlap", ErrorCodes.CommitmentOverlap)]
    [InlineData("55P03", null, ErrorCodes.CommitmentSemesterBusy)]
    public void A_registry_refusal_becomes_its_typed_code(string sqlState, string? constraint, string code)
    {
        LedgerErrors.Translate(Error(sqlState, constraint))!.Code.Should().Be(code);
    }

    [Fact]
    public void Only_a_row_security_refusal_is_forbidden_not_a_missing_grant()
    {
        LedgerErrors.Translate(Error("42501", message: "new row violates row-level security policy for table \"commitment\""))!
            .Code.Should().Be(ErrorCodes.CommitmentForbidden);
        LedgerErrors.Translate(Error("42501", message: "permission denied for table commitment")).Should().BeNull();
    }

    [Theory]
    [InlineData("23514", "booking_status_ck")]
    [InlineData("23503", "conflict_item_commitment_fk")]
    [InlineData("23505", "commitment_pkey")]
    public void A_refusal_that_is_not_the_registrys_is_not_translated(string sqlState, string constraint)
    {
        LedgerErrors.Translate(Error(sqlState, constraint)).Should().BeNull();
    }
}
