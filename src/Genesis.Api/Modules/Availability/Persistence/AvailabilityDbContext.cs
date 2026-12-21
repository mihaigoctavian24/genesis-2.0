using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Availability.Domain;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Availability.Persistence;

/// <summary>The Availability module's tables: the teachers and their faculty affiliations.</summary>
internal sealed class AvailabilityDbContext(DbContextOptions<AvailabilityDbContext> options) : DbContext(options)
{
    public DbSet<Teacher> Teachers => Set<Teacher>();

    public DbSet<TeacherFacultyAssignment> Assignments => Set<TeacherFacultyAssignment>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Teacher>(entity =>
        {
            entity.ToTable("teacher", ModelConventions.Schema);
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Email).IsRequired();
            entity.Property(x => x.FullName).IsRequired();
            entity.Property(x => x.AcademicTitle);
            entity.Property(x => x.UserId);
            entity.Property(x => x.FacultyId).HasColumnName("primary_faculty_id");
            entity.Property(x => x.DepartmentId);
            entity.Property(x => x.Employment).IsRequired();
            entity.Property(x => x.PreferencesJson).HasColumnName("preferences").HasColumnType("jsonb");
            entity.Property(x => x.IsActive);
            entity.Property<DateTimeOffset>("CreatedAt").ValueGeneratedOnAdd().HasDefaultValueSql("now()");
            entity.Property<DateTimeOffset>("UpdatedAt").ValueGeneratedOnAddOrUpdate().HasDefaultValueSql("now()");
            entity.Property<Guid?>("CreatedBy");
            entity.Property<uint>("Version");
        });

        modelBuilder.Entity<TeacherFacultyAssignment>(entity =>
        {
            entity.ToTable("teacher_faculty_assignment", ModelConventions.Schema);
            entity.HasKey(x => new { x.TeacherId, x.FacultyId });
            entity.Property(x => x.Role).IsRequired();
            entity.Property<DateTimeOffset>("CreatedAt").ValueGeneratedOnAdd().HasDefaultValueSql("now()");
            entity.Property<DateTimeOffset>("UpdatedAt").ValueGeneratedOnAddOrUpdate().HasDefaultValueSql("now()");
            entity.Property<Guid?>("CreatedBy");
        });

        ModelConventions.Apply(modelBuilder);
    }
}
