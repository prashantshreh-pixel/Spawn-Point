using Microsoft.EntityFrameworkCore;
using RespawnHub.Api.Data.Entities;

namespace RespawnHub.Api.Data;

public class RespawnDbContext : DbContext
{
    public RespawnDbContext(DbContextOptions<RespawnDbContext> options) : base(options)
    {
    }

    public DbSet<Pod> Pods => Set<Pod>();
    public DbSet<GameSession> GameSessions => Set<GameSession>();
    public DbSet<MenuItem> MenuItems => Set<MenuItem>();
    public DbSet<PodOrder> PodOrders => Set<PodOrder>();
    public DbSet<ExtensionRequest> ExtensionRequests => Set<ExtensionRequest>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Pod>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.BranchId).HasMaxLength(64).IsRequired();
            entity.Property(e => e.LocationId).HasMaxLength(64).IsRequired();
            entity.Property(e => e.Name).HasMaxLength(128).IsRequired();
            entity.Property(e => e.ConsoleType).HasConversion<string>().HasMaxLength(32);
            entity.Property(e => e.HourlyRate).HasPrecision(10, 2);
            entity.Property(e => e.MqttTopic).HasMaxLength(256).IsRequired();
            entity.Property(e => e.QrSlug).HasMaxLength(128).IsRequired();
            entity.Property(e => e.Status).HasConversion<string>().HasMaxLength(32);

            entity.HasIndex(e => e.QrSlug).IsUnique();
            entity.HasIndex(e => new { e.BranchId, e.LocationId });
        });

        modelBuilder.Entity<GameSession>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.BranchId).HasMaxLength(64).IsRequired();
            entity.Property(e => e.LocationId).HasMaxLength(64).IsRequired();
            entity.Property(e => e.Status).HasConversion<string>().HasMaxLength(32);
            entity.Property(e => e.TotalAmount).HasPrecision(10, 2);

            entity.HasOne(e => e.Pod)
                .WithMany(p => p.Sessions)
                .HasForeignKey(e => e.PodId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(e => new { e.Status, e.ScheduledEndTimeUtc });
            entity.HasIndex(e => new { e.BranchId, e.PodId });
        });

        modelBuilder.Entity<MenuItem>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.BranchId).HasMaxLength(64).IsRequired();
            entity.Property(e => e.LocationId).HasMaxLength(64).IsRequired();
            entity.Property(e => e.Name).HasMaxLength(128).IsRequired();
            entity.Property(e => e.Category).HasMaxLength(64).IsRequired();
            entity.Property(e => e.Price).HasPrecision(10, 2);
            entity.Property(e => e.Description).HasMaxLength(512);

            entity.HasIndex(e => new { e.BranchId, e.Category });
        });

        modelBuilder.Entity<PodOrder>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.BranchId).HasMaxLength(64).IsRequired();
            entity.Property(e => e.LocationId).HasMaxLength(64).IsRequired();
            entity.Property(e => e.ItemName).HasMaxLength(128).IsRequired();
            entity.Property(e => e.UnitPrice).HasPrecision(10, 2);
            entity.Property(e => e.TotalPrice).HasPrecision(10, 2);
            entity.Property(e => e.Notes).HasMaxLength(512);
            entity.Property(e => e.Status).HasConversion<string>().HasMaxLength(32);

            entity.HasOne(e => e.Pod)
                .WithMany(p => p.Orders)
                .HasForeignKey(e => e.PodId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.GameSession)
                .WithMany(s => s.Orders)
                .HasForeignKey(e => e.GameSessionId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.MenuItem)
                .WithMany()
                .HasForeignKey(e => e.MenuItemId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(e => new { e.BranchId, e.Status, e.CreatedAtUtc });
            entity.HasIndex(e => e.GameSessionId);
        });

        modelBuilder.Entity<ExtensionRequest>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.BranchId).HasMaxLength(64).IsRequired();
            entity.Property(e => e.LocationId).HasMaxLength(64).IsRequired();
            entity.Property(e => e.EstimatedAdditionalCost).HasPrecision(10, 2);
            entity.Property(e => e.Status).HasConversion<string>().HasMaxLength(32);

            entity.HasOne(e => e.Pod)
                .WithMany(p => p.ExtensionRequests)
                .HasForeignKey(e => e.PodId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.GameSession)
                .WithMany(s => s.ExtensionRequests)
                .HasForeignKey(e => e.GameSessionId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(e => new { e.BranchId, e.Status, e.CreatedAtUtc });
            entity.HasIndex(e => e.GameSessionId);
        });
    }
}
