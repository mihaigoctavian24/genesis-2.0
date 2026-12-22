using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Spaces.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Genesis.Api.Modules.Spaces.Persistence;

/// <summary>The Spaces module's tables: building, room, room_composition and room_feature_definition.</summary>
internal sealed class SpacesDbContext(DbContextOptions<SpacesDbContext> options) : DbContext(options)
{
    public DbSet<Building> Buildings => Set<Building>();

    public DbSet<Room> Rooms => Set<Room>();

    public DbSet<RoomComposition> RoomCompositions => Set<RoomComposition>();

    public DbSet<RoomFeatureDefinition> RoomFeatureDefinitions => Set<RoomFeatureDefinition>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Building>(entity =>
        {
            entity.ToTable("building", ModelConventions.Schema);
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Code).IsRequired();
            entity.Property(x => x.Name).IsRequired();
            entity.Property(x => x.Address);
            entity.Property(x => x.GeoJson).HasColumnName("geo").HasColumnType("jsonb");
            entity.Property(x => x.IsActive);
            entity.HasIndex(x => x.Code).IsUnique().HasDatabaseName("building_code_uk");
            MapAudit(entity);
        });

        modelBuilder.Entity<Room>(entity =>
        {
            entity.ToTable("room", ModelConventions.Schema);
            entity.HasKey(x => x.Id);
            entity.Property(x => x.BuildingId);
            entity.Property(x => x.Number).IsRequired();
            entity.Property(x => x.Name);
            entity.Property(x => x.Floor);
            entity.Property(x => x.Capacity);
            entity.Property(x => x.RoomType).IsRequired();
            entity.Property(x => x.FeaturesJson).HasColumnName("features").HasColumnType("jsonb");
            entity.Property(x => x.PriorityFacultyId);
            entity.Property(x => x.BookingPolicy).IsRequired();
            entity.Property(x => x.IsActive);
            entity.Property(x => x.EventsOnly);
            entity.Ignore(x => x.IsVirtual);
            entity.HasIndex(x => new { x.BuildingId, x.Number }).IsUnique().HasDatabaseName("room_number_uk");
            MapAudit(entity);
        });

        modelBuilder.Entity<RoomComposition>(entity =>
        {
            entity.ToTable("room_composition", ModelConventions.Schema);
            entity.HasKey(x => new { x.WholeRoomId, x.PartRoomId });
            entity.Property<DateTimeOffset>("CreatedAt").ValueGeneratedOnAdd().HasDefaultValueSql("now()");
            entity.Property<DateTimeOffset>("UpdatedAt").ValueGeneratedOnAddOrUpdate().HasDefaultValueSql("now()");
            entity.Property<Guid?>("CreatedBy");
        });

        modelBuilder.Entity<RoomFeatureDefinition>(entity =>
        {
            entity.ToTable("room_feature_definition", ModelConventions.Schema);
            entity.HasKey(x => x.Key);
            entity.Property(x => x.LabelRo).IsRequired();
            entity.Property(x => x.LabelEn).IsRequired();
            entity.Property(x => x.ValueType).IsRequired();
            entity.Property(x => x.OptionsJson).HasColumnName("options").HasColumnType("jsonb");
            entity.Property(x => x.IsFilterable);
            entity.Property(x => x.SortOrder);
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
