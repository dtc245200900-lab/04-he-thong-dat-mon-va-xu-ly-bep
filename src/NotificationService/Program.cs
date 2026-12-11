using NotificationService.Hubs;
using NotificationService.Services;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddCors(options =>
{
    options.AddPolicy("BrowserClient", policy =>
        policy.WithOrigins("http://localhost:5258", "http://127.0.0.1:5258")
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials());
});
builder.Services.AddSignalR();
builder.Services.AddHostedService<OrderStatusNotificationConsumer>();

var app = builder.Build();
app.UseCors("BrowserClient");
app.MapGet("/", () => Results.Ok(new { service = "NotificationService", status = "running" }));
app.MapGet("/health", () => Results.Ok(new { status = "Healthy", service = "NotificationService" }));
app.MapHub<OrderHub>("/hubs/orders");
app.Run();
