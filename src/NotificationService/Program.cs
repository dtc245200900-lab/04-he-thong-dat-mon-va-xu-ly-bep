using NotificationService.Hubs;
using NotificationService.Services;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSignalR();
builder.Services.AddHostedService<OrderStatusNotificationConsumer>();

var app = builder.Build();
app.MapGet("/", () => Results.Ok(new { service = "NotificationService", status = "running" }));
app.MapGet("/health", () => Results.Ok(new { status = "Healthy", service = "NotificationService" }));
app.MapHub<OrderHub>("/hubs/orders");
app.Run();
