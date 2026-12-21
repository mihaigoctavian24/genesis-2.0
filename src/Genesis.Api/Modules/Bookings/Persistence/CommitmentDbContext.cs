using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Bookings.Domain;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Bookings.Persistence;

/// <summary>The Bookings module's table: <c>commitment</c>. Reading and mapping only; writes go through the ledger's SQL.</summary>
internal sealed class CommitmentDbContext(DbContextOptions<CommitmentDbContext> options) : DbContext(options)
{
    public DbSet<Commitment> Commitments => Set<Commitment>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Commitment>(entity =>
        {
            entity.ToTable("commitment", ModelConventions.Schema);
            entity.HasKey(x => x.Id);
            entity.Property(x => x.ResourceKind).IsRequired();
            entity.Property(x => x.ResourceId).ValueGeneratedOnAddOrUpdate().Metadata.SetAfterSaveBehavior(Microsoft.EntityFrameworkCore.Metadata.PropertySaveBehavior.Ignore);
            entity.Property(x => x.During).HasColumnType("tstzrange");
            entity.Property(x => x.Status).IsRequired();
            entity.Property(x => x.SourceKind).IsRequired();
            entity.Property(x => x.SourceId).ValueGeneratedOnAddOrUpdate().Metadata.SetAfterSaveBehavior(Microsoft.EntityFrameworkCore.Metadata.PropertySaveBehavior.Ignore);
            entity.Property(x => x.CreatedAt).ValueGeneratedOnAdd().HasDefaultValueSql("now()");
            entity.Property(x => x.UpdatedAt).ValueGeneratedOnAddOrUpdate().HasDefaultValueSql("now()");
        });

        ModelConventions.Apply(modelBuilder);
    }
}
