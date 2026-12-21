using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Academic.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Genesis.Api.Modules.Academic.Persistence;

/// <summary>The Academic module's tables: faculty, department, program, student_group and course.</summary>
internal sealed class AcademicDbContext(DbContextOptions<AcademicDbContext> options) : DbContext(options)
{
    public DbSet<Faculty> Faculties => Set<Faculty>();

    public DbSet<Department> Departments => Set<Department>();

    public DbSet<StudyProgram> Programs => Set<StudyProgram>();

    public DbSet<StudentGroup> Groups => Set<StudentGroup>();

    public DbSet<Course> Courses => Set<Course>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Faculty>(entity =>
        {
            entity.ToTable("faculty", ModelConventions.Schema);
            entity.HasKey(x => x.Id);
            entity.Property(x => x.ShortCode).IsRequired();
            entity.Property(x => x.Name).IsRequired();
            entity.Property(x => x.NameEn);
            entity.Property(x => x.Color).IsRequired();
            entity.Property(x => x.HomeBuildingId);
            entity.Property(x => x.IsActive);
            entity.HasIndex(x => x.ShortCode).IsUnique().HasDatabaseName("faculty_short_code_uk");
            MapAudit(entity);
        });

        modelBuilder.Entity<Department>(entity =>
        {
            entity.ToTable("department", ModelConventions.Schema);
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Code).IsRequired();
            entity.Property(x => x.Name).IsRequired();
            entity.Property(x => x.NameEn);
            entity.Property(x => x.HomeFacultyId);
            entity.Property(x => x.IsActive);
            entity.HasIndex(x => x.Code).IsUnique().HasDatabaseName("department_code_uk");
            MapAudit(entity);
        });

        modelBuilder.Entity<StudyProgram>(entity =>
        {
            entity.ToTable("program", ModelConventions.Schema);
            entity.HasKey(x => x.Id);
            entity.Property(x => x.FacultyId);
            entity.Property(x => x.Code).IsRequired();
            entity.Property(x => x.Name).IsRequired();
            entity.Property(x => x.Cycle).IsRequired();
            entity.Property(x => x.Language).IsRequired();
            entity.Property(x => x.StudyForm).IsRequired();
            entity.Property(x => x.CalendarMode).IsRequired();
            entity.Property(x => x.TimeGridId);
            entity.Property(x => x.DurationYears);
            entity.Property(x => x.IsActive);
            entity.HasIndex(x => new { x.FacultyId, x.Code }).IsUnique().HasDatabaseName("program_code_uk");
            MapAudit(entity);
        });

        modelBuilder.Entity<StudentGroup>(entity =>
        {
            entity.ToTable("student_group", ModelConventions.Schema);
            entity.HasKey(x => x.Id);
            entity.Property(x => x.ProgramId);
            entity.Property(x => x.AcademicYearId);
            entity.Property(x => x.ParentId);
            entity.Property(x => x.Kind).IsRequired();
            entity.Property(x => x.StudyYear);
            entity.Property(x => x.Code).IsRequired();
            entity.Property(x => x.Label).IsRequired();
            entity.Property(x => x.Size);
            entity.HasIndex(x => new { x.ProgramId, x.AcademicYearId, x.Code }).IsUnique().HasDatabaseName("student_group_code_uk");
            MapAudit(entity);
        });

        modelBuilder.Entity<Course>(entity =>
        {
            entity.ToTable("course", ModelConventions.Schema);
            entity.HasKey(x => x.Id);
            entity.Property(x => x.OwnerProgramId);
            entity.Property(x => x.Code).IsRequired();
            entity.Property(x => x.Name).IsRequired();
            entity.Property(x => x.NameEn);
            entity.Property(x => x.StudyYear);
            entity.Property(x => x.SemesterNo);
            entity.Property(x => x.Ects);
            entity.Property(x => x.NominalWeeklyHoursJson).HasColumnName("nominal_weekly_hours").HasColumnType("jsonb");
            entity.Property(x => x.IsOptional);
            entity.Property(x => x.DepartmentId);
            entity.HasIndex(x => new { x.OwnerProgramId, x.Code }).IsUnique().HasDatabaseName("course_code_uk");
            MapAudit(entity);
        });

        ModelConventions.Apply(modelBuilder);
    }

    // created_at and updated_at have database defaults and a trigger; the application never writes them.
    private static void MapAudit<TEntity>(EntityTypeBuilder<TEntity> entity)
        where TEntity : class
    {
        entity.Property<DateTimeOffset>("CreatedAt").ValueGeneratedOnAdd().HasDefaultValueSql("now()");
        entity.Property<DateTimeOffset>("UpdatedAt").ValueGeneratedOnAddOrUpdate().HasDefaultValueSql("now()");
        entity.Property<Guid?>("CreatedBy");
        entity.Property<uint>("Version");
    }
}
