using Genesis.Migrator.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Migrator.Commands;

internal static class MigrateCommand
{
    public static async Task<int> RunAsync(string connectionString, TextWriter output, CancellationToken ct)
    {
        var options = new DbContextOptionsBuilder<MigrationsDbContext>()
            .UseNpgsql(connectionString, n => n
                .MigrationsHistoryTable(MigrationsDbContext.HistoryTable, MigrationsDbContext.HistorySchema)
                .SetPostgresVersion(17, 0))
            .Options;

        await using var db = new MigrationsDbContext(options);
        var pending = (await db.Database.GetPendingMigrationsAsync(ct)).ToList();
        await db.Database.MigrateAsync(ct);

        if (pending.Count == 0)
        {
            output.WriteLine("No pending migrations.");
        }

        foreach (var id in pending)
        {
            output.WriteLine($"Applied {id}");
        }

        return 0;
    }
}
