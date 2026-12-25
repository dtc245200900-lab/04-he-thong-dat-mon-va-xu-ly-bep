using Microsoft.EntityFrameworkCore;
using Order.Contracts;
using OrderApi.Data;
using OrderEntity = OrderApi.Models.Order;

namespace OrderApi.GraphQL;

public sealed class RestaurantQuery
{
    public IReadOnlyList<MenuItemDto> GetMenu() => RestaurantMenu.Items;

    public async Task<IReadOnlyList<OrderResponseDto>> GetOrdersAsync(
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        var orders = await db.Orders
            .AsNoTracking()
            .Include(order => order.OrderDetails)
            .OrderByDescending(order => order.Id)
            .ToListAsync(cancellationToken);

        return orders.Select(ToResponse).ToArray();
    }

    public async Task<OrderResponseDto?> GetOrderByIdAsync(
        int id,
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        var order = await db.Orders
            .AsNoTracking()
            .Include(item => item.OrderDetails)
            .FirstOrDefaultAsync(item => item.Id == id, cancellationToken);

        return order is null ? null : ToResponse(order);
    }

    private static OrderResponseDto ToResponse(OrderEntity order)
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
            new DateTimeOffset(DateTime.SpecifyKind(order.CreatedAt, DateTimeKind.Utc)),
            order.EstimatedPreparationMinutes,
            order.KitchenNote,
            order.KitchenService);
    }
}
