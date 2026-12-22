using Genesis.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Infrastructure.Idempotency;

/// <summary>A row of <c>idempotency_request</c>.</summary>
internal sealed class IdempotencyRequest
{
    public Guid UserId { get; set; }

    public string Key { get; set; } = string.Empty;

    public string Method { get; set; } = string.Empty;

    public string Path { get; set; } = string.Empty;

    public byte[] RequestHash { get; set; } = [];

    public string Status { get; set; } = string.Empty;

    public short? ResponseStatus { get; set; }

    public string? ResponseBody { get; set; }

    public string? ResponseLocation { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }
}

/// <summary>The table behind <c>Idempotency-Key</c>: <c>idempotency_request</c>, keyed by user and key.</summary>
internal sealed class IdempotencyDbContext(DbContextOptions<IdempotencyDbContext> options) : DbContext(options)
{
    public DbSet<IdempotencyRequest> Requests => Set<IdempotencyRequest>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<IdempotencyRequest>(entity =>
        {
            entity.ToTable("idempotency_request", ModelConventions.Schema);
            entity.HasKey(x => new { x.UserId, x.Key });
            entity.Property(x => x.Key).IsRequired();
            entity.Property(x => x.Method).IsRequired();
            entity.Property(x => x.Path).IsRequired();
            entity.Property(x => x.RequestHash).HasColumnType("bytea");
            entity.Property(x => x.Status).IsRequired();
            entity.Property(x => x.ResponseStatus).HasColumnType("smallint");
            entity.Property(x => x.ResponseBody).HasColumnType("jsonb");
            entity.Property(x => x.CreatedAt).ValueGeneratedOnAdd().HasDefaultValueSql("now()");
            entity.Property(x => x.ExpiresAt).ValueGeneratedOnAdd().HasDefaultValueSql("now() + interval '24 hours'");
        });

        ModelConventions.Apply(modelBuilder);
    }
}
