using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Identity.Domain;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Identity.Persistence;

/// <summary>The Identity module's tables: institution, app_user and role_assignment.</summary>
internal sealed class IdentityDbContext(DbContextOptions<IdentityDbContext> options) : DbContext(options)
{
    public DbSet<Institution> Institutions => Set<Institution>();

    public DbSet<AppUser> AppUsers => Set<AppUser>();

    public DbSet<RoleAssignment> RoleAssignments => Set<RoleAssignment>();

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
