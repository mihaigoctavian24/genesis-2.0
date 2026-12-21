using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Availability.Domain;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Availability.Persistence;

/// <summary>The Availability module's tables: the teachers, their faculty affiliations and their recurrent availability.</summary>
internal sealed class AvailabilityDbContext(DbContextOptions<AvailabilityDbContext> options) : DbContext(options)
{
    public DbSet<Teacher> Teachers => Set<Teacher>();

    public DbSet<TeacherFacultyAssignment> Assignments => Set<TeacherFacultyAssignment>();

    public DbSet<TeacherAvailabilityInterval> Intervals => Set<TeacherAvailabilityInterval>();

    /// <summary>Read-only: the grids belong to the Calendar module and the programmes to Academic. Nothing here is ever written.</summary>
    public DbSet<TimeGridWindowRef> GridWindows => Set<TimeGridWindowRef>();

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

        modelBuilder.Entity<TeacherAvailabilityInterval>(entity =>
        {
            entity.ToTable("teacher_availability", ModelConventions.Schema);
            entity.HasKey(x => x.Id);
            entity.Property(x => x.TeacherId);
            entity.Property(x => x.SemesterId);
            entity.Property(x => x.DayOfWeek).HasColumnName("day_of_week");
            entity.Property(x => x.StartTime).HasColumnName("start_time");
            entity.Property(x => x.EndTime).HasColumnName("end_time");
            entity.Property(x => x.Kind).IsRequired();
            entity.Property(x => x.WeekMask).HasColumnName("week_mask").HasConversion<WeekMaskConverter>().HasColumnType("bigint");
            entity.Property<DateTimeOffset>("CreatedAt").ValueGeneratedOnAdd().HasDefaultValueSql("now()");
            entity.Property<DateTimeOffset>("UpdatedAt").ValueGeneratedOnAddOrUpdate().HasDefaultValueSql("now()");
            entity.Property<Guid?>("CreatedBy");
        });

        modelBuilder.Entity<TimeGridWindowRef>(entity =>
        {
            entity.HasNoKey();
            entity.ToSqlQuery(
                "SELECT g.id AS grid_id, p.faculty_id, g.day_window::text AS day_window FROM genesis.time_grid g " +
                "LEFT JOIN genesis.program p ON p.time_grid_id = g.id");
            entity.Property(x => x.GridId).HasColumnName("grid_id");
            entity.Property(x => x.FacultyId).HasColumnName("faculty_id");
            entity.Property(x => x.DayWindowJson).HasColumnName("day_window");
        });

        ModelConventions.Apply(modelBuilder);
    }
}
