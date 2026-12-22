using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Rules.Domain;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Rules.Persistence;

/// <summary>The Rules module's table: the scheduling rules.</summary>
internal sealed class RulesDbContext(DbContextOptions<RulesDbContext> options) : DbContext(options)
{
    public DbSet<SchedulingRule> Rules => Set<SchedulingRule>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<SchedulingRule>(entity =>
        {
            entity.ToTable("scheduling_rule", ModelConventions.Schema);
            entity.HasKey(x => x.Id);
            entity.Property(x => x.SemesterId);
            entity.Property(x => x.FacultyId).HasColumnName("owner_faculty_id");
            entity.Property(x => x.TargetKind).IsRequired();
            entity.Property(x => x.TargetId);
            entity.Property(x => x.RuleType).IsRequired();
            entity.Property(x => x.ParamsJson).HasColumnName("params").HasColumnType("jsonb").IsRequired();
            entity.Property(x => x.Strength).IsRequired();
            entity.Property(x => x.Weight);
            entity.Property(x => x.IsActive);
            entity.Property(x => x.Note);
            entity.Property<DateTimeOffset>("CreatedAt").ValueGeneratedOnAdd().HasDefaultValueSql("now()");
            entity.Property<DateTimeOffset>("UpdatedAt").ValueGeneratedOnAddOrUpdate().HasDefaultValueSql("now()");
            entity.Property<Guid?>("CreatedBy");
            entity.Property<uint>("Version");
        });

        ModelConventions.Apply(modelBuilder);
    }
}
