using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.SignalR.Client;
using Order.Contracts;

var apiBaseUrl = args.Length > 0 ? args[0].TrimEnd('/') : "http://localhost:5258";
var notificationBaseUrl = args.Length > 1 ? args[1].TrimEnd('/') : "http://localhost:5270";
using var http = new HttpClient { BaseAddress = new Uri(apiBaseUrl) };

await using var connection = new HubConnectionBuilder()
    .WithUrl($"{notificationBaseUrl}/hubs/orders")
    .WithAutomaticReconnect()
    .Build();

int? watchedOrderId = null;
var terminalStatusReceived = new TaskCompletionSource<string>(
    TaskCreationOptions.RunContinuationsAsynchronously);

connection.On<OrderStatusChangedMessage>(OrderEventNames.OrderStatusChanged, message =>
{
    Console.WriteLine($"\nDon #{message.OrderId}: {message.OldStatus} -> {message.NewStatus}");
    Console.WriteLine(message.Message);
    Console.WriteLine($"Cap nhat luc: {message.UpdatedAt:HH:mm:ss}");

    if (message.NewStatus is OrderStatuses.Ready or OrderStatuses.Cancelled)
    {
        terminalStatusReceived.TrySetResult(message.NewStatus);
    }
});

connection.Reconnecting += _ =>
{
    Console.WriteLine("SignalR dang ket noi lai...");
    return Task.CompletedTask;
};

connection.Reconnected += async _ =>
{
    Console.WriteLine("SignalR da ket noi lai.");
    if (watchedOrderId is int orderId)
    {
        await connection.InvokeAsync("WatchOrder", orderId);
    }
};

connection.Closed += _ =>
{
    Console.WriteLine("SignalR da ngat ket noi.");
    return Task.CompletedTask;
};

try
{
    await connection.StartAsync();
    Console.WriteLine($"Da ket noi Notification Service tai {notificationBaseUrl}.");

    var menu = await http.GetFromJsonAsync<List<MenuItemDto>>("/menu");
    if (menu is null || menu.Count == 0)
    {
        Console.WriteLine("Thuc don dang trong.");
        return;
    }

    Console.WriteLine("\n===== THUC DON =====");
    foreach (var item in menu)
    {
        Console.WriteLine($"{item.Id,2}. {item.Name,-30} {item.Price,10:N0} VND  ({item.Category})");
    }

    Console.Write("\nTen khach hang: ");
    var customerName = Console.ReadLine() ?? "";
    Console.Write("Mon muon dat (maMon:soLuong, phan cach bang dau phay; vi du 1:2, 26:1): ");
    var itemInput = Console.ReadLine() ?? "";
    var requestedItems = new List<OrderItemRequest>();

    foreach (var entry in itemInput.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
    {
        var parts = entry.Split(':', 2, StringSplitOptions.TrimEntries);
        if (parts.Length != 2 ||
            !int.TryParse(parts[0], out var menuItemId) ||
            !int.TryParse(parts[1], out var quantity))
        {
            Console.WriteLine($"Dong mon '{entry}' khong dung dinh dang maMon:soLuong.");
            return;
        }

        requestedItems.Add(new OrderItemRequest(menuItemId, quantity));
    }

    if (requestedItems.Count == 0)
    {
        Console.WriteLine("Ban chua chon mon nao.");
        return;
    }

    var request = new CreateOrderRequest(
        customerName,
        requestedItems);

    using var response = await http.PostAsJsonAsync("/orders", request);
    if (response.StatusCode != HttpStatusCode.Created)
    {
        await PrintApiErrorAsync(response);
        return;
    }

    var order = await response.Content.ReadFromJsonAsync<OrderCreatedResponseDto>();
    if (order is null)
    {
        Console.WriteLine("API khong tra ve duoc thong tin don hang.");
        return;
    }

    Console.WriteLine($"\nDa tao don #{order.Id} cho {order.CustomerName}.");
    Console.WriteLine($"Tong tien: {order.TotalAmount:N0} VND");
    Console.WriteLine($"Trang thai ban dau: {order.Status}");
    Console.WriteLine($"Bep uoc tinh: {order.EstimatedPreparationMinutes} phut ({order.KitchenService})");
    Console.WriteLine(order.KitchenNote);

    // Subscribe immediately, then read REST once to cover a status change during subscription.
    watchedOrderId = order.Id;
    await connection.InvokeAsync("WatchOrder", order.Id);
    Console.WriteLine("Dang theo doi trang thai don qua SignalR...");

    var current = await http.GetFromJsonAsync<OrderResponseDto>($"/orders/{order.Id}");
    if (current?.Status is OrderStatuses.Ready or OrderStatuses.Cancelled)
    {
        terminalStatusReceived.TrySetResult(current.Status);
    }

    var completed = await Task.WhenAny(
        terminalStatusReceived.Task,
        Task.Delay(TimeSpan.FromSeconds(30)));

    if (completed != terminalStatusReceived.Task)
    {
        Console.WriteLine("Het thoi gian cho thong bao. Dang doc lai don bang REST...");
    }

    var latestOrder = await http.GetFromJsonAsync<OrderResponseDto>($"/orders/{order.Id}");
    Console.WriteLine($"Trang thai hien tai: {latestOrder?.Status ?? "khong doc duoc"}");
    Console.WriteLine($"Tra cuu lai: {apiBaseUrl}/orders/{order.Id}");

    await connection.InvokeAsync("UnwatchOrder", order.Id);
    watchedOrderId = null;
}
catch (HttpRequestException exception)
{
    Console.WriteLine("Khong the ket noi Order API. Hay kiem tra API va dia chi co so du lieu.");
    Console.WriteLine(exception.Message);
}
catch (Exception exception)
{
    Console.WriteLine("Khong the hoan tat luong dat mon.");
    Console.WriteLine(exception.Message);
}

static async Task PrintApiErrorAsync(HttpResponseMessage response)
{
    var error = await response.Content.ReadFromJsonAsync<ApiError>();
    if (error is not null)
    {
        Console.WriteLine($"API tra {(int)response.StatusCode} {response.StatusCode}: {error.Code} - {error.Message}");
        return;
    }

    Console.WriteLine($"API tra {(int)response.StatusCode} {response.StatusCode}.");
    Console.WriteLine(await response.Content.ReadAsStringAsync());
}
