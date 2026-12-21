using Microsoft.EntityFrameworkCore;

namespace Genesis.Migrator.Persistence;

/// <summary>
/// Carries only the migration pipeline: the model is empty and the DDL is hand-written SQL executed by the migrations.
/// The history table lives in <c>genesis_meta</c>, so the migrator role needs no CREATE privilege on the database.
/// </summary>
public sealed class MigrationsDbContext(DbContextOptions<MigrationsDbContext> options) : DbContext(options)
{
    public const string HistoryTable = "__EFMigrationsHistory";
    public const string HistorySchema = "genesis_meta";

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
    }
}
