using System.Text.Json;
using HotChocolate.AspNetCore;
using Grpc.Core;
using Grpc.Net.Client;
using RestaurantOrdering.Kitchen.Grpc;
using Path = System.IO.Path;
using Microsoft.EntityFrameworkCore;
using Order.Contracts;
using Order.Messaging;
using OrderApi.Data;
using OrderApi.GraphQL;
using OrderApi.Models;
using OrderApi.Services;
using OrderEntity = OrderApi.Models.Order;

var builder = WebApplication.CreateBuilder(args);

var databasePath = ResolveDatabasePath(builder.Configuration, builder.Environment.ContentRootPath);
Directory.CreateDirectory(Path.GetDirectoryName(databasePath)!);
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlite($"Data Source={databasePath}"));

builder.Services
    .AddGraphQLServer()
    .AddQueryType<RestaurantQuery>();

var rabbitOptions = new RabbitMqOptions();
builder.Configuration.GetSection("RabbitMq").Bind(rabbitOptions);
builder.Services.AddSingleton(new RabbitMqPublisher(rabbitOptions, "restaurant-ordering:order-api"));
builder.Services.AddHostedService<OutboxPublisherService>();

var kitchenGrpcAddress = builder.Configuration["KitchenGrpc:Address"] ?? "http://localhost:5301";
builder.Services.AddSingleton(_ => GrpcChannel.ForAddress(kitchenGrpcAddress));
builder.Services.AddSingleton(serviceProvider =>
    new KitchenEstimator.KitchenEstimatorClient(serviceProvider.GetRequiredService<GrpcChannel>()));

var app = builder.Build();
app.UseDefaultFiles();
app.UseStaticFiles();

await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await db.Database.MigrateAsync();
}

var menu = RestaurantMenu.Items;

app.MapGet("/api/info", () => Results.Ok(new { service = "OrderApi", status = "running" }));
app.MapGraphQL("/graphql");
app.MapGet("/health", () => Results.Ok(new { status = "Healthy", service = "OrderApi" }));
app.MapGet("/menu", () => Results.Ok(menu));

app.MapGet("/menu/{id:int}", (int id) =>
{
    var item = menu.FirstOrDefault(candidate => candidate.Id == id);
    return item is null
        ? Results.NotFound(new ApiError("MENU_ITEM_NOT_FOUND", "Khong tim thay mon an."))
        : Results.Ok(item);
});

app.MapPost("/orders", async (
    CreateOrderRequest request,
    AppDbContext db,
    KitchenEstimator.KitchenEstimatorClient kitchenClient,
    IConfiguration configuration,
    ILogger<Program> logger,
    CancellationToken cancellationToken) =>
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
    var preparationItems = new List<(string Category, int Quantity)>();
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

        preparationItems.Add((menuItem.Category, requestedItem.Quantity));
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

    var grpcRequest = new EstimatePreparationRequest();
    grpcRequest.Items.AddRange(preparationItems.Select(item => new RestaurantOrdering.Kitchen.Grpc.OrderLine
    {
        Category = item.Category,
        Quantity = item.Quantity
    }));

    var deadlineSeconds = Math.Clamp(configuration.GetValue("KitchenGrpc:DeadlineSeconds", 2), 1, 60);
    EstimatePreparationReply kitchenEstimate;
    try
    {
        kitchenEstimate = await kitchenClient.EstimatePreparationAsync(
            grpcRequest,
            deadline: DateTime.UtcNow.AddSeconds(deadlineSeconds),
            cancellationToken: cancellationToken);
    }
    catch (RpcException exception) when (exception.StatusCode == StatusCode.Cancelled && cancellationToken.IsCancellationRequested)
    {
        throw;
    }
    catch (RpcException exception)
    {
        logger.LogWarning(exception, "Kitchen gRPC estimate failed with status {StatusCode}.", exception.StatusCode);
        var (statusCode, error) = exception.StatusCode switch
        {
            StatusCode.DeadlineExceeded => (StatusCodes.Status504GatewayTimeout,
                new ApiError("KITCHEN_GRPC_DEADLINE_EXCEEDED", "Dich vu bep xu ly qua thoi gian cho phep.")),
            StatusCode.InvalidArgument => (StatusCodes.Status400BadRequest,
                new ApiError("KITCHEN_GRPC_INVALID_ARGUMENT", "Dich vu bep tu choi du lieu don hang.")),
            StatusCode.Unavailable or StatusCode.Cancelled => (StatusCodes.Status503ServiceUnavailable,
                new ApiError("KITCHEN_GRPC_UNAVAILABLE", "Dich vu bep tam thoi khong kha dung. Don hang chua duoc tao.")),
            _ => (StatusCodes.Status502BadGateway,
                new ApiError("KITCHEN_GRPC_FAILED", "Khong the nhan ket qua uoc tinh tu dich vu bep."))
        };
        return Results.Json(error, statusCode: statusCode);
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

    var response = ToOrderResponse(order);
    return Results.Created($"/orders/{order.Id}", new OrderCreatedResponseDto(
        response.Id,
        response.CustomerName,
        response.Items,
        response.TotalAmount,
        response.Status,
        response.CreatedAt,
        kitchenEstimate.EstimatedPreparationMinutes,
        kitchenEstimate.KitchenNote,
        kitchenEstimate.KitchenService));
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
