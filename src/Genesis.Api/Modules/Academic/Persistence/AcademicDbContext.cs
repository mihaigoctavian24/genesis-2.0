using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Academic.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Genesis.Api.Modules.Academic.Persistence;

/// <summary>
/// The Academic module's tables: faculty, department, program, student_group, course, and the offerings with their components,
/// sections, series and audience. Week masks are stored as <c>bigint</c> through <see cref="WeekMaskConverter"/> (D-04).
/// </summary>
internal sealed class AcademicDbContext(DbContextOptions<AcademicDbContext> options) : DbContext(options)
{
    public DbSet<Faculty> Faculties => Set<Faculty>();

    public DbSet<Department> Departments => Set<Department>();

    public DbSet<StudyProgram> Programs => Set<StudyProgram>();

    public DbSet<StudentGroup> Groups => Set<StudentGroup>();

    public DbSet<Course> Courses => Set<Course>();

    public DbSet<CourseOffering> Offerings => Set<CourseOffering>();

    public DbSet<OfferingComponent> Components => Set<OfferingComponent>();

    public DbSet<ComponentSection> Sections => Set<ComponentSection>();

    public DbSet<SectionGroup> SectionGroups => Set<SectionGroup>();

    public DbSet<MeetingSeries> Series => Set<MeetingSeries>();

    public DbSet<OfferingAudience> Audiences => Set<OfferingAudience>();

    public DbSet<SectionTeacher> SectionTeachers => Set<SectionTeacher>();

    /// <summary>Read-only: the teacher tables belong to the Availability module. Nothing here is ever added, changed or removed.</summary>
    public DbSet<TeacherAffiliationRef> TeacherAffiliations => Set<TeacherAffiliationRef>();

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

        modelBuilder.Entity<CourseOffering>(entity =>
        {
            entity.ToTable("course_offering", ModelConventions.Schema);
            entity.HasKey(x => x.Id);
            entity.Property(x => x.CourseId);
            entity.Property(x => x.SemesterId);
            entity.Property(x => x.InitiatingFacultyId);
            entity.Property(x => x.DeliveryPeriodId);
            entity.Property(x => x.Status).IsRequired();
            entity.HasIndex(x => new { x.CourseId, x.SemesterId }).IsUnique().HasDatabaseName("course_offering_course_uk");
            MapAudit(entity);
        });

        modelBuilder.Entity<OfferingComponent>(entity =>
        {
            entity.ToTable("offering_component", ModelConventions.Schema);
            entity.HasKey(x => x.Id);
            entity.Property(x => x.OfferingId);
            entity.Property(x => x.ActivityType).IsRequired();
            entity.Property(x => x.TotalSessions);
            entity.Property(x => x.SessionMinutes);
            entity.Property(x => x.AudienceLevel).IsRequired();
            entity.Property(x => x.RoomTypes).HasColumnType("text[]");
            entity.Property(x => x.RequiredFeaturesJson).HasColumnName("required_features").HasColumnType("jsonb");
            entity.Property(x => x.RecurrencePolicy).IsRequired();
            entity.Property(x => x.CustomWeekMask).HasColumnName("custom_week_mask").HasConversion<WeekMaskConverter>().HasColumnType("bigint");
            entity.Property(x => x.Parity).IsRequired();
            entity.HasIndex(x => new { x.OfferingId, x.ActivityType }).IsUnique().HasDatabaseName("offering_component_activity_uk");
            // The foreign keys are declared (without navigations) so one SaveChanges inserts parents before children.
            entity.HasOne<CourseOffering>().WithMany().HasForeignKey(x => x.OfferingId).OnDelete(DeleteBehavior.NoAction);
            MapAudit(entity);
        });

        modelBuilder.Entity<ComponentSection>(entity =>
        {
            entity.ToTable("component_section", ModelConventions.Schema);
            entity.HasKey(x => x.Id);
            entity.Property(x => x.ComponentId);
            entity.Property(x => x.SchedulingFacultyId);
            entity.Property(x => x.Label).IsRequired();
            entity.Property(x => x.ExpectedSize);
            entity.HasIndex(x => new { x.ComponentId, x.Label }).IsUnique().HasDatabaseName("component_section_label_uk");
            entity.HasOne<OfferingComponent>().WithMany().HasForeignKey(x => x.ComponentId).OnDelete(DeleteBehavior.NoAction);
            MapAudit(entity);
        });

        modelBuilder.Entity<SectionGroup>(entity =>
        {
            entity.ToTable("section_group", ModelConventions.Schema);
            entity.HasKey(x => new { x.SectionId, x.StudentGroupId });
            entity.HasOne<ComponentSection>().WithMany().HasForeignKey(x => x.SectionId).OnDelete(DeleteBehavior.NoAction);
            entity.Property<DateTimeOffset>("CreatedAt").ValueGeneratedOnAdd().HasDefaultValueSql("now()");
            entity.Property<DateTimeOffset>("UpdatedAt").ValueGeneratedOnAddOrUpdate().HasDefaultValueSql("now()");
            entity.Property(x => x.CreatedBy);
        });

        modelBuilder.Entity<MeetingSeries>(entity =>
        {
            entity.ToTable("meeting_series", ModelConventions.Schema);
            entity.HasKey(x => x.Id);
            entity.Property(x => x.SectionId);
            entity.Property(x => x.Ordinal);
            entity.Property(x => x.WeekPattern).IsRequired();
            entity.Property(x => x.Parity).IsRequired();
            entity.Property(x => x.FixedWeekMask).HasColumnName("fixed_week_mask").HasConversion<WeekMaskConverter>().HasColumnType("bigint");
            entity.Property(x => x.DurationMinutes);
            entity.Property(x => x.AnchorStatus).IsRequired().ValueGeneratedNever();
            entity.Property(x => x.RetiredAt);
            entity.HasIndex(x => new { x.SectionId, x.Ordinal }).IsUnique().HasDatabaseName("meeting_series_ordinal_uk");
            entity.HasOne<ComponentSection>().WithMany().HasForeignKey(x => x.SectionId).OnDelete(DeleteBehavior.NoAction);
            MapAudit(entity);
        });

        modelBuilder.Entity<OfferingAudience>(entity =>
        {
            entity.ToTable("offering_audience", ModelConventions.Schema);
            entity.HasKey(x => new { x.OfferingId, x.StudentGroupId });
            entity.HasOne<CourseOffering>().WithMany().HasForeignKey(x => x.OfferingId).OnDelete(DeleteBehavior.NoAction);
            entity.Property(x => x.IsPrimary);
            entity.Property(x => x.JointType).IsRequired();
            entity.Property(x => x.Status).IsRequired();
            entity.Property(x => x.RequestedBy);
            entity.Property(x => x.AcceptedBy);
            entity.Property(x => x.DecidedAt);
            entity.Property(x => x.Comment);
            entity.Property<DateTimeOffset>("CreatedAt").ValueGeneratedOnAdd().HasDefaultValueSql("now()");
            entity.Property<DateTimeOffset>("UpdatedAt").ValueGeneratedOnAddOrUpdate().HasDefaultValueSql("now()");
            entity.Property(x => x.CreatedBy);
        });

        modelBuilder.Entity<SectionTeacher>(entity =>
        {
            entity.ToTable("section_teacher", ModelConventions.Schema);
            entity.HasKey(x => new { x.SectionId, x.TeacherId });
            entity.HasOne<ComponentSection>().WithMany().HasForeignKey(x => x.SectionId).OnDelete(DeleteBehavior.NoAction);
            entity.Property(x => x.Role).IsRequired();
            entity.Property<DateTimeOffset>("CreatedAt").ValueGeneratedOnAdd().HasDefaultValueSql("now()");
            entity.Property<DateTimeOffset>("UpdatedAt").ValueGeneratedOnAddOrUpdate().HasDefaultValueSql("now()");
            entity.Property(x => x.CreatedBy);
        });

        modelBuilder.Entity<TeacherAffiliationRef>(entity =>
        {
            entity.HasNoKey();
            entity.ToSqlQuery(
                "SELECT t.id AS teacher_id, t.full_name, t.is_active, t.primary_faculty_id AS faculty_id FROM genesis.teacher t " +
                "UNION " +
                "SELECT t.id, t.full_name, t.is_active, a.faculty_id FROM genesis.teacher t JOIN genesis.teacher_faculty_assignment a ON a.teacher_id = t.id");
            entity.Property(x => x.TeacherId).HasColumnName("teacher_id");
            entity.Property(x => x.FullName).HasColumnName("full_name");
            entity.Property(x => x.IsActive).HasColumnName("is_active");
            entity.Property(x => x.FacultyId).HasColumnName("faculty_id");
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
