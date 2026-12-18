using Grpc.Core;
using RestaurantOrdering.Kitchen.Grpc;

namespace Kitchen.GrpcService.Services;

public sealed class KitchenEstimatorService(IConfiguration configuration, ILogger<KitchenEstimatorService> logger)
    : KitchenEstimator.KitchenEstimatorBase
{
    private const string ServiceName = "Kitchen.GrpcService";

    public override async Task<EstimatePreparationReply> EstimatePreparation(
        EstimatePreparationRequest request,
        ServerCallContext context)
    {
        if (request.Items.Count == 0)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Don hang phai co it nhat mot mon."));
        }

        var minutes = 0;
        foreach (var item in request.Items)
        {
            if (item.Quantity is < 1 or > 99)
            {
                throw new RpcException(new Status(StatusCode.InvalidArgument, "So luong moi mon phai tu 1 den 99."));
            }

            var baseMinutes = item.Category switch
            {
                "Mon nuoc" => 10,
                "Com" => 8,
                "Mon xao" => 12,
                "Mon an them" => 7,
                "Do uong" => 2,
                _ => throw new RpcException(new Status(StatusCode.InvalidArgument, "Nhom mon an khong hop le."))
            };
            minutes += baseMinutes + ((item.Quantity - 1) * 2);
        }

        var delay = Math.Clamp(configuration.GetValue("Kitchen:EstimateDelayMilliseconds", 0), 0, 30_000);
        if (delay > 0)
        {
            await Task.Delay(delay, context.CancellationToken);
        }

        var estimatedMinutes = Math.Clamp(minutes, 5, 90);
        logger.LogInformation("Da uoc tinh {Minutes} phut cho {ItemCount} dong mon.", estimatedMinutes, request.Items.Count);
        return new EstimatePreparationReply
        {
            EstimatedPreparationMinutes = estimatedMinutes,
            KitchenNote = $"Uoc tinh dua tren {request.Items.Count} dong mon trong don.",
            KitchenService = ServiceName
        };
    }
}