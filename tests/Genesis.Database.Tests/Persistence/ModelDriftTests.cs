using System.Globalization;
using System.Reflection;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Database.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Npgsql;

namespace Genesis.Database.Tests.Persistence;

/// <summary>
/// Model versus schema (D-08): every table, column, store type and nullability a module <see cref="DbContext"/> maps exists
/// in the migrated schema. The contexts are found by reflection, so each new module context is covered automatically.
/// </summary>
public sealed class ModelDriftTests(PostgresFixture fixture)
{
    private static readonly MethodInfo CreateDbContext = typeof(IUnitOfWorkScope).GetMethod(nameof(IUnitOfWorkScope.CreateDbContext))!;

    private static Type[] ContextTypes() =>
        [.. typeof(UnitOfWork).Assembly.GetTypes().Where(t => t.IsSubclassOf(typeof(DbContext)) && !t.IsAbstract)];

    private static string Normalize(string storeType) => storeType.ToLowerInvariant().Replace(" ", string.Empty, StringComparison.Ordinal);

    private static async Task<List<string>> MismatchesAsync(DbContext context, NpgsqlConnection connection)
    {
        var mismatches = new List<string>();
        foreach (var entity in context.Model.GetEntityTypes())
        {
            var table = entity.GetTableName();
            var schema = entity.GetSchema();
            if (table is null)
            {
                continue;
            }

            if (schema != ModelConventions.Schema)
            {
                mismatches.Add($"{entity.DisplayName()}: mapped to schema '{schema}', expected '{ModelConventions.Schema}'");
                continue;
            }

            var columns = new Dictionary<string, (string Type, bool Nullable)>(StringComparer.Ordinal);
            await using (var command = new NpgsqlCommand(
                             "SELECT a.attname, format_type(a.atttypid, a.atttypmod), NOT a.attnotnull FROM pg_attribute a " +
                             "JOIN pg_class c ON c.oid = a.attrelid JOIN pg_namespace n ON n.oid = c.relnamespace " +
                             "WHERE n.nspname = $1 AND c.relname = $2 AND c.relkind IN ('r','p') AND a.attnum > 0 AND NOT a.attisdropped",
                             connection))
            {
                command.Parameters.Add(new NpgsqlParameter { Value = schema });
                command.Parameters.Add(new NpgsqlParameter { Value = table });
                await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
                while (await reader.ReadAsync(TestContext.Current.CancellationToken))
                {
                    columns[reader.GetString(0)] = (reader.GetString(1), reader.GetBoolean(2));
                }
            }

            if (columns.Count == 0)
            {
                mismatches.Add($"{schema}.{table}: table does not exist");
                continue;
            }

            var tableId = StoreObjectIdentifier.Table(table, schema);
            foreach (var property in entity.GetProperties())
            {
                var column = property.GetColumnName(tableId);
                if (column is null)
                {
                    continue;
                }

                // xmin is the PostgreSQL system column behind the row-version token.
                if (column == "xmin")
                {
                    continue;
                }

                if (!columns.TryGetValue(column, out var actual))
                {
                    mismatches.Add($"{schema}.{table}.{column}: column does not exist");
                    continue;
                }

                var storeType = property.GetColumnType(tableId);
                if (Normalize(storeType) != Normalize(actual.Type))
                {
                    mismatches.Add($"{schema}.{table}.{column}: model type '{storeType}', schema type '{actual.Type}'");
                }

                if (property.IsColumnNullable(tableId) != actual.Nullable)
                {
                    mismatches.Add($"{schema}.{table}.{column}: model nullable={property.IsColumnNullable(tableId)}, schema nullable={actual.Nullable}");
                }
            }
        }

        return mismatches;
    }

    [Fact]
    public void At_least_the_identity_context_is_found_by_reflection()
    {
        ContextTypes().Select(t => t.Name).Should().Contain("IdentityDbContext");
    }

    [Fact]
    public async Task Every_module_context_maps_only_what_the_migrated_schema_has()
    {
        await using var database = await fixture.CloneAsync(nameof(ModelDriftTests));
        await using var dataSource = NpgsqlDataSource.Create(database.ConnectionString(DatabaseRoles.Api));
        await using var scope = await new UnitOfWork(dataSource, []).BeginAsync(RlsContext.Empty, ct: TestContext.Current.CancellationToken);

        var mismatches = new List<string>();
        foreach (var type in ContextTypes())
        {
            await using var context = (DbContext)CreateDbContext.MakeGenericMethod(type).Invoke(scope, null)!;
            mismatches.AddRange((await MismatchesAsync(context, scope.Connection)).Select(m => $"{type.Name}: {m}"));
        }

        mismatches.Should().BeEmpty();
    }

    [Fact]
    public async Task A_model_that_disagrees_with_the_schema_is_reported()
    {
        await using var database = await fixture.CloneAsync(nameof(ModelDriftTests) + "_negative");
        await using var dataSource = NpgsqlDataSource.Create(database.ConnectionString(DatabaseRoles.Api));
        await using var connection = await dataSource.OpenConnectionAsync(TestContext.Current.CancellationToken);
        var options = new DbContextOptionsBuilder<DriftProbeContext>().UseNpgsql(connection).Options;
        await using var context = new DriftProbeContext(options);

        var mismatches = await MismatchesAsync(context, connection);

        mismatches.Should().Contain(m => m.Contains("genesis.institution.no_such_column", StringComparison.Ordinal) && m.Contains("does not exist", StringComparison.Ordinal));
        mismatches.Should().Contain(m => m.Contains("genesis.institution.name", StringComparison.Ordinal) && m.Contains("model type", StringComparison.Ordinal));
        mismatches.Should().Contain(m => m.Contains("genesis.institution.logo_url", StringComparison.Ordinal) && m.Contains("nullable", StringComparison.Ordinal));
        mismatches.Should().Contain(m => m.Contains("genesis.no_such_table", StringComparison.Ordinal) && m.Contains("table does not exist", StringComparison.Ordinal));
        string.Join(';', mismatches).Should().NotContain(string.Format(CultureInfo.InvariantCulture, "{0}.id", "genesis.institution"));
    }

    private sealed class Probe
    {
        public Guid Id { get; set; }

        public int Name { get; set; }

        public string LogoUrl { get; set; } = string.Empty;

        public string NoSuchColumn { get; set; } = string.Empty;
    }

    private sealed class Ghost
    {
        public Guid Id { get; set; }
    }

    private sealed class DriftProbeContext(DbContextOptions<DriftProbeContext> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Probe>(entity =>
            {
                entity.ToTable("institution", ModelConventions.Schema);
                entity.Property(x => x.Id).HasColumnName("id");
                entity.Property(x => x.Name).HasColumnName("name");
                entity.Property(x => x.LogoUrl).HasColumnName("logo_url").IsRequired();
                entity.Property(x => x.NoSuchColumn).HasColumnName("no_such_column");
            });
            modelBuilder.Entity<Ghost>().ToTable("no_such_table", ModelConventions.Schema);
        }
    }
}
