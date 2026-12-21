using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Availability.Domain;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Availability.Persistence;

/// <summary>The Availability module's tables; for now only the teacher record's link to an application user.</summary>
internal sealed class AvailabilityDbContext(DbContextOptions<AvailabilityDbContext> options) : DbContext(options)
{
    public DbSet<Teacher> Teachers => Set<Teacher>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Teacher>(entity =>
        {
            entity.ToTable("teacher", ModelConventions.Schema);
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Email).IsRequired();
            entity.Property(x => x.UserId);
            entity.Property(x => x.FacultyId).HasColumnName("primary_faculty_id");
            entity.Property<DateTimeOffset>("CreatedAt").ValueGeneratedOnAdd().HasDefaultValueSql("now()");
            entity.Property<DateTimeOffset>("UpdatedAt").ValueGeneratedOnAddOrUpdate().HasDefaultValueSql("now()");
            entity.Property<Guid?>("CreatedBy");
            entity.Property<uint>("Version");
        });

        ModelConventions.Apply(modelBuilder);
    }
}
