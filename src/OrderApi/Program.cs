using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Order.Contracts;
using Order.Messaging;
using OrderApi.Data;
using OrderApi.Models;
using OrderApi.Services;
using OrderEntity = OrderApi.Models.Order;

var builder = WebApplication.CreateBuilder(args);

var databasePath = ResolveDatabasePath(builder.Configuration, builder.Environment.ContentRootPath);
Directory.CreateDirectory(Path.GetDirectoryName(databasePath)!);
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlite($"Data Source={databasePath}"));

var rabbitOptions = new RabbitMqOptions();
builder.Configuration.GetSection("RabbitMq").Bind(rabbitOptions);
builder.Services.AddSingleton(new RabbitMqPublisher(rabbitOptions, "restaurant-ordering:order-api"));
builder.Services.AddHostedService<OutboxPublisherService>();

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await db.Database.MigrateAsync();
}

var menu = new MenuItemDto[]
{
    new(1, "Pho bo", "Mon nuoc", "Pho bo truyen thong", 45000m),
    new(2, "Pho ga", "Mon nuoc", "Pho ga nuoc dung thanh ngot", 40000m),
    new(3, "Bun bo Hue", "Mon nuoc", "Bun bo Hue cay cay", 50000m),
    new(4, "Bun rieu cua", "Mon nuoc", "Bun rieu cua dong", 40000m),
    new(5, "Mi Quang", "Mon nuoc", "Mi Quang tom thit", 45000m),
    new(6, "Hu tieu Nam Vang", "Mon nuoc", "Hu tieu day du topping", 45000m),
    new(7, "Com tam suon", "Com", "Com tam suon nuong", 40000m),
    new(8, "Com ga xoi mo", "Com", "Com ga chien gion", 50000m),
    new(9, "Com rang dua bo", "Com", "Com rang dua bo", 45000m),
    new(10, "Com chien hai san", "Com", "Com chien tom muc", 55000m),
    new(11, "Com thit kho", "Com", "Com thit kho trung", 40000m),
    new(12, "Com bo luc lac", "Com", "Bo luc lac an kem com", 60000m),
    new(13, "Mi xao bo", "Mon xao", "Mi xao bo rau cai", 45000m),
    new(14, "Mi xao hai san", "Mon xao", "Mi xao tom muc", 55000m),
    new(15, "Mien xao cua", "Mon xao", "Mien xao thit cua", 65000m),
    new(16, "Nui xao bo", "Mon xao", "Nui xao bo trung", 40000m),
    new(17, "Rau muong xao toi", "Mon xao", "Rau muong xao toi", 30000m),
    new(18, "Bo xao luc lac", "Mon xao", "Bo xao hanh tay ot chuong", 65000m),
    new(19, "Cha gio", "Mon an them", "Cha gio chien gion", 35000m),
    new(20, "Goi cuon", "Mon an them", "Goi cuon tom thit", 30000m),
    new(21, "Canh ga chien nuoc mam", "Mon an them", "Canh ga chien gion", 55000m),
    new(22, "Khoai tay chien", "Mon an them", "Khoai tay chien gion", 25000m),
    new(23, "Trung chien", "Mon an them", "Trung ga chien", 20000m),
    new(24, "Dau hu chien", "Mon an them", "Dau hu chien gion", 25000m),
    new(25, "Coca Cola", "Do uong", "Nuoc ngot Coca Cola", 15000m),
    new(26, "Tra dao", "Do uong", "Tra dao mat lanh", 25000m),
    new(27, "Tra chanh", "Do uong", "Tra chanh tuoi", 20000m),
    new(28, "Ca phe sua", "Do uong", "Ca phe sua da", 25000m),
    new(29, "Nuoc cam", "Do uong", "Nuoc cam ep tuoi", 30000m),
    new(30, "Nuoc suoi", "Do uong", "Nuoc suoi dong chai", 10000m),
    new(31, "Banh mi thit nuong", "Mon an them", "Banh mi kep thit nuong va rau song", 30000m)
};

app.MapGet("/", () => Results.Ok(new { service = "OrderApi", status = "running" }));
app.MapGet("/health", () => Results.Ok(new { status = "Healthy", service = "OrderApi" }));
app.MapGet("/menu", () => Results.Ok(menu));

app.MapGet("/menu/{id:int}", (int id) =>
{
    var item = menu.FirstOrDefault(candidate => candidate.Id == id);
    return item is null
        ? Results.NotFound(new ApiError("MENU_ITEM_NOT_FOUND", "Khong tim thay mon an."))
        : Results.Ok(item);
});

app.MapPost("/orders", async (CreateOrderRequest request, AppDbContext db) =>
{
    if (string.IsNullOrWhiteSpace(request.CustomerName))
    {
        return Results.BadRequest(new ApiError("INVALID_CUSTOMER", "Ten khach hang khong duoc de trong."));
    }

    if (request.CustomerName.Trim().Length > 150)
    {
        return Results.BadRequest(new ApiError("CUSTOMER_NAME_TOO_LONG", "Ten khach hang toi da 150 ky tu."));
    }

    if (request.Items is null || request.Items.Count == 0)
    {
        return Results.BadRequest(new ApiError("EMPTY_ORDER", "Don hang phai co it nhat mot mon an."));
    }

    if (request.Items.Count > 50)
    {
        return Results.BadRequest(new ApiError("TOO_MANY_ITEMS", "Moi don hang toi da 50 dong mon an."));
    }

    var details = new List<OrderDetail>();
    decimal total = 0;
    foreach (var requestedItem in request.Items)
    {
        if (requestedItem.MenuItemId <= 0 || requestedItem.Quantity is < 1 or > 99)
        {
            return Results.BadRequest(new ApiError(
                "INVALID_ORDER_ITEM",
                "Ma mon phai lon hon 0 va so luong phai tu 1 den 99."));
        }

        var menuItem = menu.FirstOrDefault(item => item.Id == requestedItem.MenuItemId);
        if (menuItem is null)
        {
            return Results.BadRequest(new ApiError(
                "MENU_ITEM_NOT_FOUND",
                $"Khong tim thay mon an co ID {requestedItem.MenuItemId}."));
        }

        var lineTotal = menuItem.Price * requestedItem.Quantity;
        total += lineTotal;
        details.Add(new OrderDetail
        {
            MenuItemId = menuItem.Id,
            MenuItemName = menuItem.Name,
            UnitPrice = menuItem.Price,
            Quantity = requestedItem.Quantity,
            LineTotal = lineTotal
        });
    }

    var createdAt = DateTime.UtcNow;
    var order = new OrderEntity
    {
        CustomerName = request.CustomerName.Trim(),
        TotalAmount = total,
        Status = OrderStatuses.Pending,
        CreatedAt = createdAt,
        OrderDetails = details
    };

    await using var transaction = await db.Database.BeginTransactionAsync();
    db.Orders.Add(order);
    await db.SaveChangesAsync();

    var queuedMessage = new OrderCreatedMessage(
        order.Id,
        new DateTimeOffset(DateTime.SpecifyKind(createdAt, DateTimeKind.Utc)));
    db.OutboxMessages.Add(CreateOutboxMessage(
        "OrderApi",
        OrderEventNames.OrderCreated,
        JsonSerializer.Serialize(queuedMessage)));
    await db.SaveChangesAsync();
    await transaction.CommitAsync();

    return Results.Created($"/orders/{order.Id}", ToOrderResponse(order));
});

app.MapGet("/orders", async (string? status, AppDbContext db) =>
{
    if (!string.IsNullOrWhiteSpace(status) && !OrderStatuses.All.Contains(status, StringComparer.OrdinalIgnoreCase))
    {
        return Results.BadRequest(new ApiError("INVALID_STATUS_FILTER", "Trang thai loc khong hop le."));
    }

    var query = db.Orders.Include(order => order.OrderDetails).AsQueryable();
    if (!string.IsNullOrWhiteSpace(status))
    {
        var normalizedStatus = OrderStatuses.All.First(
            candidate => candidate.Equals(status, StringComparison.OrdinalIgnoreCase));
        query = query.Where(order => order.Status == normalizedStatus);
    }

    var orders = await query.OrderByDescending(order => order.Id).ToListAsync();
    return Results.Ok(orders.Select(ToOrderResponse).ToList());
});

app.MapGet("/orders/{id:int}", async (int id, AppDbContext db) =>
{
    var order = await db.Orders
        .Include(item => item.OrderDetails)
        .FirstOrDefaultAsync(item => item.Id == id);

    return order is null
        ? Results.NotFound(new ApiError("ORDER_NOT_FOUND", "Khong tim thay don hang."))
        : Results.Ok(ToOrderResponse(order));
});

app.MapPut("/orders/{id:int}/status", async (
    int id,
    UpdateOrderStatusRequest request,
    AppDbContext db) => await UpdateStatusAsync(id, request.Status, db));

app.MapPost("/orders/{id:int}/cancel", async (int id, AppDbContext db) =>
    await UpdateStatusAsync(id, OrderStatuses.Cancelled, db));

app.Run();

static async Task<IResult> UpdateStatusAsync(int id, string? requestedStatus, AppDbContext db)
{
    if (string.IsNullOrWhiteSpace(requestedStatus))
    {
        return Results.BadRequest(new ApiError("INVALID_STATUS", "Trang thai khong duoc de trong."));
    }

    var newStatus = OrderStatuses.All.FirstOrDefault(
        candidate => candidate.Equals(requestedStatus.Trim(), StringComparison.OrdinalIgnoreCase));
    if (newStatus is null)
    {
        return Results.BadRequest(new ApiError("INVALID_STATUS", "Trang thai khong hop le."));
    }

    var order = await db.Orders
        .Include(item => item.OrderDetails)
        .FirstOrDefaultAsync(item => item.Id == id);
    if (order is null)
    {
        return Results.NotFound(new ApiError("ORDER_NOT_FOUND", "Khong tim thay don hang."));
    }

    if (order.Status.Equals(newStatus, StringComparison.OrdinalIgnoreCase))
    {
        return Results.Ok(ToOrderResponse(order));
    }

    var allowedTransition =
        (order.Status == OrderStatuses.Pending && newStatus is OrderStatuses.Preparing or OrderStatuses.Cancelled) ||
        (order.Status == OrderStatuses.Preparing && newStatus is OrderStatuses.Ready or OrderStatuses.Cancelled);

    if (!allowedTransition)
    {
        return Results.Conflict(new ApiError(
            "INVALID_STATUS_TRANSITION",
            $"Khong the chuyen don hang tu {order.Status} sang {newStatus}."));
    }

    var oldStatus = order.Status;
    order.Status = newStatus;
    var changedAt = DateTime.UtcNow;
    var statusMessage = new OrderStatusChangedMessage(
        order.Id,
        order.CustomerName,
        oldStatus,
        newStatus,
        $"Don hang #{order.Id} da chuyen tu {oldStatus} sang {newStatus}.",
        new DateTimeOffset(DateTime.SpecifyKind(changedAt, DateTimeKind.Utc)));

    db.OutboxMessages.Add(CreateOutboxMessage(
        "OrderApi",
        OrderEventNames.OrderStatusChanged,
        JsonSerializer.Serialize(statusMessage),
        changedAt));
    try
    {
        await db.SaveChangesAsync();
    }
    catch (DbUpdateConcurrencyException)
    {
        return Results.Conflict(new ApiError(
            "ORDER_CHANGED_CONCURRENTLY",
            "Don hang vua duoc cap nhat boi tien trinh khac. Hay tai lai trang thai."));
    }

    return Results.Ok(ToOrderResponse(order));
}

static OrderOutboxMessage CreateOutboxMessage(
    string sourceService,
    string eventName,
    string payload,
    DateTime? createdAt = null)
{
    return new OrderOutboxMessage
    {
        MessageId = Guid.NewGuid(),
        SourceService = sourceService,
        EventName = eventName,
        Payload = payload,
        CreatedAt = createdAt ?? DateTime.UtcNow
    };
}

static OrderResponseDto ToOrderResponse(OrderEntity order)
{
    return new OrderResponseDto(
        order.Id,
        order.CustomerName,
        order.OrderDetails.Select(detail => new OrderDetailResponseDto(
            detail.MenuItemId,
            detail.MenuItemName,
            detail.UnitPrice,
            detail.Quantity,
            detail.LineTotal)).ToList(),
        order.TotalAmount,
        order.Status,
        new DateTimeOffset(DateTime.SpecifyKind(order.CreatedAt, DateTimeKind.Utc)));
}

static string ResolveDatabasePath(IConfiguration configuration, string contentRoot)
{
    var configuredPath = Environment.GetEnvironmentVariable("ORDER_DB_PATH")
        ?? configuration["Database:Path"];
    if (!string.IsNullOrWhiteSpace(configuredPath))
    {
        return Path.GetFullPath(configuredPath);
    }

    var directory = new DirectoryInfo(contentRoot);
    while (directory is not null &&
           !File.Exists(Path.Combine(directory.FullName, "RestaurantOrdering.slnx")))
    {
        directory = directory.Parent;
    }

    var solutionRoot = directory?.FullName ?? contentRoot;
    return Path.Combine(solutionRoot, "src", "OrderApi", "restaurant.db");
}
