using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Audit.Domain;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Audit.Persistence;

/// <summary>The Audit module's table: <c>audit_event</c>. Append-only, so there is no row version.</summary>
internal sealed class AuditDbContext(DbContextOptions<AuditDbContext> options) : DbContext(options)
{
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AuditEvent>(entity =>
        {
            entity.ToTable("audit_event", ModelConventions.Schema);
            entity.HasKey(x => x.Id);
            entity.Property(x => x.At).ValueGeneratedOnAdd().HasDefaultValueSql("now()");
            entity.Property(x => x.ActorId);
            entity.Property(x => x.ActorKind).IsRequired();
            entity.Property(x => x.OnBehalfOf);
            entity.Property(x => x.Context).IsRequired();
            entity.Property(x => x.ContextRef);
            entity.Property(x => x.Channel).IsRequired();
            entity.Property(x => x.Entity).IsRequired();
            entity.Property(x => x.EntityId);
            entity.Property(x => x.Action).IsRequired();
            entity.Property(x => x.Diff).HasColumnType("jsonb");
            entity.Property(x => x.FacultyId);
            entity.Property(x => x.SemesterId);
            entity.Property(x => x.CorrelationId);
        });

        ModelConventions.Apply(modelBuilder);
    }
}
