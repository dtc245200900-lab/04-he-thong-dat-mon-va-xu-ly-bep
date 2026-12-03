
using Microsoft.EntityFrameworkCore;
using OrderApi.Models;
using OrderEntity = OrderApi.Models.Order;

namespace OrderApi.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options)
        : base(options)
    {
    }

    public DbSet<OrderEntity> Orders => Set<OrderEntity>();

    public DbSet<OrderDetail> OrderDetails => Set<OrderDetail>();

    public DbSet<OrderOutboxMessage> OutboxMessages => Set<OrderOutboxMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<OrderEntity>(entity =>
        {
            entity.HasKey(o => o.Id);

            entity.Property(o => o.CustomerName)
                .IsRequired()
                .HasMaxLength(150);

            entity.Property(o => o.TotalAmount)
                .HasPrecision(18, 2);

            entity.Property(o => o.Status)
                .IsRequired()
                .HasMaxLength(30)
                .IsConcurrencyToken();

            entity.HasMany(o => o.OrderDetails)
                .WithOne(d => d.Order)
                .HasForeignKey(d => d.OrderId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<OrderDetail>(entity =>
        {
            entity.HasKey(d => d.Id);

            entity.Property(d => d.MenuItemName)
                .IsRequired()
                .HasMaxLength(200);

            entity.Property(d => d.UnitPrice)
                .HasPrecision(18, 2);

            entity.Property(d => d.LineTotal)
                .HasPrecision(18, 2);
        });

        modelBuilder.Entity<OrderOutboxMessage>(entity =>
        {
            entity.HasKey(message => message.Id);

            entity.HasIndex(message => new
            {
                message.SourceService,
                message.PublishedAt,
                message.Id
            });

            entity.HasIndex(message => message.MessageId).IsUnique();

            entity.Property(message => message.SourceService)
                .IsRequired()
                .HasMaxLength(80);

            entity.Property(message => message.EventName)
                .IsRequired()
                .HasMaxLength(100);

            entity.Property(message => message.Payload).IsRequired();
        });
    }
}
