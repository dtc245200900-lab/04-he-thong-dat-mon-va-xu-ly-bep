using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using OrderApi.Data;

#nullable disable

namespace OrderApi.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261201000000_AddOutboxMessages")]
public sealed class AddOutboxMessages : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "OutboxMessages",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                MessageId = table.Column<Guid>(type: "TEXT", nullable: false),
                SourceService = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false),
                EventName = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                Payload = table.Column<string>(type: "TEXT", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                PublishedAt = table.Column<DateTime>(type: "TEXT", nullable: true)
            },
            constraints: table => table.PrimaryKey("PK_OutboxMessages", x => x.Id));

        migrationBuilder.CreateIndex(
            name: "IX_OutboxMessages_MessageId",
            table: "OutboxMessages",
            column: "MessageId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_OutboxMessages_SourceService_PublishedAt_Id",
            table: "OutboxMessages",
            columns: new[] { "SourceService", "PublishedAt", "Id" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "OutboxMessages");
    }

    protected override void BuildTargetModel(ModelBuilder modelBuilder)
    {
#pragma warning disable 612, 618
        modelBuilder.HasAnnotation("ProductVersion", "10.0.0");
        modelBuilder.Entity("OrderApi.Models.Order", entity =>
        {
            entity.Property<int>("Id").ValueGeneratedOnAdd().HasColumnType("INTEGER");
            entity.Property<DateTime>("CreatedAt").HasColumnType("TEXT");
            entity.Property<string>("CustomerName").IsRequired().HasColumnType("TEXT");
            entity.Property<string>("Status").IsRequired().IsConcurrencyToken().HasColumnType("TEXT");
            entity.Property<decimal>("TotalAmount").HasPrecision(18, 2).HasColumnType("TEXT");
            entity.HasKey("Id");
            entity.ToTable("Orders");
        });
        modelBuilder.Entity("OrderApi.Models.OrderDetail", entity =>
        {
            entity.Property<int>("Id").ValueGeneratedOnAdd().HasColumnType("INTEGER");
            entity.Property<decimal>("LineTotal").HasPrecision(18, 2).HasColumnType("TEXT");
            entity.Property<int>("MenuItemId").HasColumnType("INTEGER");
            entity.Property<string>("MenuItemName").IsRequired().HasColumnType("TEXT");
            entity.Property<int>("OrderId").HasColumnType("INTEGER");
            entity.Property<int>("Quantity").HasColumnType("INTEGER");
            entity.Property<decimal>("UnitPrice").HasPrecision(18, 2).HasColumnType("TEXT");
            entity.HasKey("Id");
            entity.HasIndex("OrderId");
            entity.ToTable("OrderDetails");
        });
        modelBuilder.Entity("OrderApi.Models.OrderOutboxMessage", entity =>
        {
            entity.Property<int>("Id").ValueGeneratedOnAdd().HasColumnType("INTEGER");
            entity.Property<DateTime>("CreatedAt").HasColumnType("TEXT");
            entity.Property<string>("EventName").IsRequired().HasMaxLength(100).HasColumnType("TEXT");
            entity.Property<Guid>("MessageId").HasColumnType("TEXT");
            entity.Property<string>("Payload").IsRequired().HasColumnType("TEXT");
            entity.Property<DateTime?>("PublishedAt").HasColumnType("TEXT");
            entity.Property<string>("SourceService").IsRequired().HasMaxLength(80).HasColumnType("TEXT");
            entity.HasKey("Id");
            entity.HasIndex("MessageId").IsUnique();
            entity.HasIndex("SourceService", "PublishedAt", "Id");
            entity.ToTable("OutboxMessages");
        });
        modelBuilder.Entity("OrderApi.Models.OrderDetail", entity =>
        {
            entity.HasOne("OrderApi.Models.Order", "Order")
                .WithMany("OrderDetails")
                .HasForeignKey("OrderId")
                .OnDelete(DeleteBehavior.Cascade)
                .IsRequired();
            entity.Navigation("Order");
        });
        modelBuilder.Entity("OrderApi.Models.Order", entity => entity.Navigation("OrderDetails"));
#pragma warning restore 612, 618
    }
}
