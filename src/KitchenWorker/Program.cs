using Grpc.Net.Client;
using Microsoft.EntityFrameworkCore;
using RestaurantOrdering.Kitchen.Grpc;
using KitchenWorker;
using Order.Messaging;
using OrderApi.Data;
using OrderApi.Services;

var builder = Host.CreateApplicationBuilder(args);

var databasePath = ResolveDatabasePath(builder.Configuration, builder.Environment.ContentRootPath);
Directory.CreateDirectory(Path.GetDirectoryName(databasePath)!);
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlite($"Data Source={databasePath}"));

var rabbitOptions = new RabbitMqOptions();
builder.Configuration.GetSection("RabbitMq").Bind(rabbitOptions);
builder.Services.AddSingleton(new RabbitMqPublisher(rabbitOptions, "restaurant-ordering:kitchen-worker"));
builder.Services.AddHostedService<OutboxPublisherService>();

var grpcAddress = builder.Configuration["KitchenGrpc:Address"] ?? "http://localhost:5301";
builder.Services.AddSingleton(_ => GrpcChannel.ForAddress(grpcAddress));
builder.Services.AddSingleton(serviceProvider =>
    new KitchenEstimator.KitchenEstimatorClient(serviceProvider.GetRequiredService<GrpcChannel>()));
builder.Services.AddHostedService<KitchenOrderConsumer>();

await builder.Build().RunAsync();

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
