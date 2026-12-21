using Genesis.ArchitectureTests.Rules;

namespace Genesis.ArchitectureTests;

public class AuditedWriteTests
{
    private static readonly System.Reflection.Assembly Api = typeof(Genesis.Api.Modules.Identity.Public.IdentityModule).Assembly;

    [Fact]
    public void TheAuditedTablesAndSetsAreFound()
    {
        // Guards the rule's own premise: without audited tables it would pass vacuously.
        AuditedWriteRule.AuditedTables(Api).Should().Contain(["app_user", "institution", "role_assignment"]);
        AuditedWriteRule.AuditedSets(Api).Should().Contain(["AppUsers", "Institutions", "RoleAssignments", "Set<RoleAssignment>"]);
    }

    [Theory]
    [InlineData("Genesis.Api")]
    [InlineData("Genesis.Worker")]
    public void NoSqlWritesAnAuditedTable(string project)
    {
        var violations = AuditedWriteRule.CheckSql(SolutionPaths.Src(project), AuditedWriteRule.AuditedTables(Api));
        violations.Should().BeEmpty("audited tables are written through SaveChangesAsync only; violations: {0}", string.Join("; ", violations));
    }

    [Theory]
    [InlineData("Genesis.Api")]
    [InlineData("Genesis.Worker")]
    public void NoBulkOperationRunsOnAnAuditedSet(string project)
    {
        var violations = AuditedWriteRule.CheckBulk(SolutionPaths.Src(project), AuditedWriteRule.AuditedSets(Api));
        violations.Should().BeEmpty("ExecuteUpdate and ExecuteDelete bypass the audit trail; violations: {0}", string.Join("; ", violations));
    }
}
