using Microsoft.AspNetCore.Server.Kestrel.Core;
using Kitchen.GrpcService.Services;

var builder = WebApplication.CreateBuilder(args);
var port = builder.Configuration.GetValue("KitchenGrpc:Port", 5301);
builder.WebHost.ConfigureKestrel(options =>
    options.ListenLocalhost(port, listen => listen.Protocols = HttpProtocols.Http2));
builder.Services.AddGrpc();

var app = builder.Build();
app.MapGrpcService<KitchenEstimatorService>();
app.Run();