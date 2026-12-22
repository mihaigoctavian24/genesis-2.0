using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Exchange.Domain;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Exchange.Persistence;

/// <summary>The Exchange module's table: exchange_job.</summary>
internal sealed class ExchangeDbContext(DbContextOptions<ExchangeDbContext> options) : DbContext(options)
{
    public DbSet<ExchangeJob> Jobs => Set<ExchangeJob>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ExchangeJob>(entity =>
        {
            entity.ToTable("exchange_job", ModelConventions.Schema);
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Direction).IsRequired();
            entity.Property(x => x.Kind).IsRequired();
            entity.Property(x => x.Status).IsRequired();
            entity.Property(x => x.FacultyId);
            entity.Property(x => x.SemesterId);
            entity.Property(x => x.ParametersJson).HasColumnName("parameters").HasColumnType("jsonb").IsRequired();
            entity.Property(x => x.InputFilename);
            entity.Property(x => x.InputFile).HasColumnType("bytea");
            entity.Property(x => x.ReportJson).HasColumnName("report").HasColumnType("jsonb");
            entity.Property(x => x.RowCount);
            entity.Property(x => x.ErrorCount);
            entity.Property(x => x.RequestedBy);
            entity.Property(x => x.FinishedAt);
            entity.Property(x => x.ExpiresAt);

            // created_at and updated_at have database defaults and a trigger; the application never writes them.
            entity.Property<DateTimeOffset>("CreatedAt").ValueGeneratedOnAdd().HasDefaultValueSql("now()");
            entity.Property<DateTimeOffset>("UpdatedAt").ValueGeneratedOnAddOrUpdate().HasDefaultValueSql("now()");
            entity.Property<Guid?>("CreatedBy");
        });

        ModelConventions.Apply(modelBuilder);
    }
}
