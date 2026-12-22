using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Calendar.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Genesis.Api.Modules.Calendar.Persistence;

/// <summary>
/// The Calendar module's tables: academic_year, semester, teaching_week, delivery_period, calendar_exception,
/// planning_phase and time_grid. Week masks are stored as <c>bigint</c> through <see cref="WeekMaskConverter"/> (D-04).
/// </summary>
internal sealed class CalendarDbContext(DbContextOptions<CalendarDbContext> options) : DbContext(options)
{
    public DbSet<AcademicYear> AcademicYears => Set<AcademicYear>();

    public DbSet<Semester> Semesters => Set<Semester>();

    public DbSet<TeachingWeek> TeachingWeeks => Set<TeachingWeek>();

    public DbSet<DeliveryPeriod> DeliveryPeriods => Set<DeliveryPeriod>();

    public DbSet<CalendarException> CalendarExceptions => Set<CalendarException>();

    public DbSet<PlanningPhase> PlanningPhases => Set<PlanningPhase>();

    public DbSet<TimeGrid> TimeGrids => Set<TimeGrid>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AcademicYear>(entity =>
        {
            entity.ToTable("academic_year", ModelConventions.Schema);
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Label).IsRequired();
            entity.Property(x => x.StartDate);
            entity.Property(x => x.EndDate);
            entity.HasIndex(x => x.Label).IsUnique().HasDatabaseName("academic_year_label_uk");
            MapAudit(entity);
        });

        modelBuilder.Entity<Semester>(entity =>
        {
            entity.ToTable("semester", ModelConventions.Schema);
            entity.HasKey(x => x.Id);
            entity.Property(x => x.AcademicYearId);
            entity.Property(x => x.Number);
            entity.Property(x => x.StartDate);
            entity.Property(x => x.EndDate);
            entity.Property(x => x.Status).IsRequired();
            entity.Property(x => x.ArchivedAt);
            entity.HasIndex(x => new { x.AcademicYearId, x.Number }).IsUnique().HasDatabaseName("semester_year_number_uk");
            MapAudit(entity);
        });

        modelBuilder.Entity<TeachingWeek>(entity =>
        {
            entity.ToTable("teaching_week", ModelConventions.Schema);
            entity.HasKey(x => new { x.SemesterId, x.WeekNo });
            entity.Property(x => x.Monday);
            entity.Property(x => x.Parity)
                .HasComputedColumnSql("CASE WHEN week_no % 2 = 1 THEN 'odd' ELSE 'even' END", stored: true);
            entity.HasIndex(x => new { x.SemesterId, x.Monday }).IsUnique().HasDatabaseName("teaching_week_monday_uk");
            MapAudit(entity);
        });

        modelBuilder.Entity<DeliveryPeriod>(entity =>
        {
            entity.ToTable("delivery_period", ModelConventions.Schema);
            entity.HasKey(x => x.Id);
            entity.Property(x => x.SemesterId);
            entity.Property(x => x.Code).IsRequired();
            entity.Property(x => x.Label).IsRequired();
            entity.Property(x => x.LabelEn);
            entity.Property(x => x.FirstWeek);
            entity.Property(x => x.LastWeek);
            entity.Property(x => x.WeekMask).HasConversion<WeekMaskConverter>().HasColumnType("bigint");
            entity.Property(x => x.IsDefault);
            entity.HasIndex(x => new { x.Id, x.SemesterId }).IsUnique().HasDatabaseName("delivery_period_id_semester_uk");
            entity.HasIndex(x => new { x.SemesterId, x.Code }).IsUnique().HasDatabaseName("delivery_period_code_uk");
            MapAudit(entity);
        });

        modelBuilder.Entity<CalendarException>(entity =>
        {
            entity.ToTable("calendar_exception", ModelConventions.Schema);
            entity.HasKey(x => x.Id);
            entity.Property(x => x.SemesterId);
            entity.Property(x => x.Day);
            entity.Property(x => x.Kind).IsRequired();
            entity.Property(x => x.FacultyId);
            entity.Property(x => x.Note);
            entity.HasIndex(x => new { x.SemesterId, x.Day, x.FacultyId }).IsUnique().AreNullsDistinct(false).HasDatabaseName("calendar_exception_day_uk");
            MapAudit(entity);
        });

        modelBuilder.Entity<PlanningPhase>(entity =>
        {
            entity.ToTable("planning_phase", ModelConventions.Schema);
            entity.HasKey(x => new { x.SemesterId, x.PhaseNo });
            entity.Property(x => x.Name).IsRequired();
            entity.Property(x => x.StartsOn);
            entity.Property(x => x.EndsOn);
            MapAudit(entity);
        });

        modelBuilder.Entity<TimeGrid>(entity =>
        {
            entity.ToTable("time_grid", ModelConventions.Schema);
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Name).IsRequired();
            entity.Property(x => x.TickMinutes);
            entity.Property(x => x.DayWindowJson).HasColumnName("day_window").HasColumnType("jsonb");
            entity.Property(x => x.StartTimesJson).HasColumnName("start_times").HasColumnType("jsonb");
            entity.Property(x => x.SessionMinutes).HasDefaultValue((short)80);
            entity.HasIndex(x => x.Name).IsUnique().HasDatabaseName("time_grid_name_uk");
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
