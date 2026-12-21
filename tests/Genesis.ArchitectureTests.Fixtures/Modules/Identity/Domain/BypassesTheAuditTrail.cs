namespace Genesis.ArchitectureTests.Fixtures.Modules.Identity.Domain;

/// <summary>Planted violation: writes an audited table outside SaveChanges, once in SQL and once as a bulk delete.</summary>
public class BypassesTheAuditTrail
{
    public const string RevokeSql = "DELETE FROM genesis.role_assignment WHERE user_id = $1";

    public FakeSet RoleAssignments { get; } = new();

    public int Revoke(int userId) =>
        RoleAssignments
            .Where(userId)
            .ExecuteDelete();

    /// <summary>Stands in for an EF entity set.</summary>
    public sealed class FakeSet
    {
        private int _filter;

        public FakeSet Where(int userId)
        {
            _filter = userId;
            return this;
        }

        public int ExecuteDelete() => _filter;
    }
}
