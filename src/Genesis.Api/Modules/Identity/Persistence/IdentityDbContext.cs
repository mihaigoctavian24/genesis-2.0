using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Identity.Domain;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Identity.Persistence;

/// <summary>The Identity module's tables: institution, app_user, role_assignment, invitations and student memberships.</summary>
internal sealed class IdentityDbContext(DbContextOptions<IdentityDbContext> options) : DbContext(options)
{
    public DbSet<Institution> Institutions => Set<Institution>();

    public DbSet<AppUser> AppUsers => Set<AppUser>();

    public DbSet<RoleAssignment> RoleAssignments => Set<RoleAssignment>();

    public DbSet<UserInvitation> UserInvitations => Set<UserInvitation>();

    public DbSet<StudentMembership> StudentMemberships => Set<StudentMembership>();

    public DbSet<PendingStudentMembership> PendingStudentMemberships => Set<PendingStudentMembership>();

    /// <summary>Read-only: student groups with their faculty, until the academic module offers this as a port.</summary>
    public DbSet<StudentGroupRef> StudentGroups => Set<StudentGroupRef>();

    /// <summary>Read-only: faculties, to validate the scope of a role grant.</summary>
    public DbSet<FacultyRef> Faculties => Set<FacultyRef>();

    /// <summary>Read-only: programs with their faculty, to validate the scope of a role grant.</summary>
    public DbSet<ProgramRef> Programs => Set<ProgramRef>();

    /// <summary>Read-only: the teacher records that are linked to a user, until the availability module offers this as a port.</summary>
    public DbSet<TeacherRef> TeacherRefs => Set<TeacherRef>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Institution>(entity =>
        {
            entity.ToTable("institution", ModelConventions.Schema);
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Name).IsRequired();
            entity.Property(x => x.ShortName).IsRequired();
            entity.Property(x => x.LogoUrl);
            entity.Property(x => x.TimeZone).IsRequired().HasDefaultValue("Europe/Bucharest");
            entity.Property(x => x.DefaultLanguage).IsRequired().HasDefaultValue("ro");
            entity.Property(x => x.AllowedEmailDomains).HasColumnType("text[]");
            entity.Property(x => x.StudentEmailDomains).HasColumnType("text[]");
            entity.Property(x => x.Settings).HasColumnType("jsonb");
            MapAudit(entity);
        });

        modelBuilder.Entity<AppUser>(entity =>
        {
            entity.ToTable("app_user", ModelConventions.Schema);
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Email).IsRequired();
            entity.Property(x => x.DisplayName).IsRequired();
            entity.Property(x => x.Language).IsRequired().HasDefaultValue("ro");
            entity.Property(x => x.Status).IsRequired().HasDefaultValue("active");
            entity.Property(x => x.StatusReason);
            entity.Property(x => x.DeactivatedAt);
            entity.Property(x => x.InvitationId);
            entity.Property(x => x.LastLoginAt);
            entity.Property(x => x.PrivacyNoticeVersion);
            entity.Property(x => x.PrivacyNoticeSeenAt);
            MapAudit(entity);
        });

        modelBuilder.Entity<RoleAssignment>(entity =>
        {
            entity.ToTable("role_assignment", ModelConventions.Schema);
            entity.HasKey(x => x.Id);
            entity.Property(x => x.UserId);
            entity.Property(x => x.Role).IsRequired();
            entity.Property(x => x.FacultyId);
            entity.Property(x => x.ProgramId);
            entity.Property(x => x.GrantedBy);
            MapAudit(entity);
        });

        modelBuilder.Entity<UserInvitation>(entity =>
        {
            entity.ToTable("user_invitation", ModelConventions.Schema);
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Email).IsRequired();
            entity.Property(x => x.Grants).HasColumnType("jsonb").IsRequired();
            entity.Property(x => x.InvitedBy);
            entity.Property(x => x.Status).IsRequired().HasDefaultValue("pending");
            entity.Property(x => x.ExpiresAt);
            entity.Property(x => x.AcceptedUserId);
            entity.Property(x => x.AcceptedAt);
            entity.Property(x => x.RevokedBy);
            entity.Property(x => x.RevokedAt);
            entity.Property(x => x.EmailOutboxId);
            MapAudit(entity);
        });

        modelBuilder.Entity<StudentMembership>(entity =>
        {
            entity.ToTable("student_membership", ModelConventions.Schema);
            entity.HasKey(x => new { x.UserId, x.StudentGroupId });
            entity.Property(x => x.CreatedAt).ValueGeneratedOnAdd().HasDefaultValueSql("now()");
            entity.Property(x => x.UpdatedAt).ValueGeneratedOnAddOrUpdate().HasDefaultValueSql("now()");
            entity.Property(x => x.CreatedBy);
        });

        modelBuilder.Entity<PendingStudentMembership>(entity =>
        {
            entity.ToTable("pending_student_membership", ModelConventions.Schema);
            entity.HasKey(x => new { x.Email, x.StudentGroupId });
            entity.Property(x => x.Email).IsRequired();
            entity.Property(x => x.CreatedBy);
            entity.Property(x => x.CreatedAt).ValueGeneratedOnAdd().HasDefaultValueSql("now()");
        });

        modelBuilder.Entity<StudentGroupRef>(entity =>
        {
            entity.HasNoKey();
            entity.ToSqlQuery("SELECT g.id, p.faculty_id FROM genesis.student_group g JOIN genesis.program p ON p.id = g.program_id");
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.FacultyId).HasColumnName("faculty_id");
        });

        modelBuilder.Entity<FacultyRef>(entity =>
        {
            entity.HasNoKey();
            entity.ToSqlQuery("SELECT f.id FROM genesis.faculty f");
            entity.Property(x => x.Id).HasColumnName("id");
        });

        modelBuilder.Entity<ProgramRef>(entity =>
        {
            entity.HasNoKey();
            entity.ToSqlQuery("SELECT p.id, p.faculty_id FROM genesis.program p");
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.FacultyId).HasColumnName("faculty_id");
        });

        modelBuilder.Entity<TeacherRef>(entity =>
        {
            entity.HasNoKey();
            entity.ToSqlQuery("SELECT t.id, t.user_id FROM genesis.teacher t WHERE t.user_id IS NOT NULL");
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.UserId).HasColumnName("user_id");
        });

        ModelConventions.Apply(modelBuilder);
    }

    // created_at and updated_at have database defaults and a trigger; the application never writes them.
    private static void MapAudit<TEntity>(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<TEntity> entity)
        where TEntity : class
    {
        entity.Property<DateTimeOffset>("CreatedAt").ValueGeneratedOnAdd().HasDefaultValueSql("now()");
        entity.Property<DateTimeOffset>("UpdatedAt").ValueGeneratedOnAddOrUpdate().HasDefaultValueSql("now()");
        entity.Property<Guid?>("CreatedBy");
        entity.Property<uint>("Version");
    }
}
