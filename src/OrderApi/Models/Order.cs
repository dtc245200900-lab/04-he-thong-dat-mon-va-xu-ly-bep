
namespace OrderApi.Models;

public class Order
{
    public int Id { get; set; }

    public string CustomerName { get; set; } = "";

    public decimal TotalAmount { get; set; }

    // Processing, Pending (legacy), Preparing, Ready, Cancelled
    public string Status { get; set; } = "Pending";

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public int? EstimatedPreparationMinutes { get; set; }
    public string? KitchenNote { get; set; }
    public string? KitchenService { get; set; }

    public List<OrderDetail> OrderDetails { get; set; } = new();
}
