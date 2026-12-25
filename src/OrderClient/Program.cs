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
    if (response.StatusCode != HttpStatusCode.Accepted)
    {
        await PrintApiErrorAsync(response);
        return;
    }

    var accepted = await response.Content.ReadFromJsonAsync<OrderAcceptedResponseDto>();
    if (accepted is null)
    {
        Console.WriteLine("API khong tra ve thong tin tiep nhan don.");
        return;
    }

    var orderId = accepted.OrderId;
    Console.WriteLine();
    Console.WriteLine($"API da tiep nhan don #{orderId} (HTTP 202 Accepted).");
    Console.WriteLine($"Trang thai ban dau: {accepted.Status}. ETA se duoc KitchenWorker cap nhat sau.");

    // Subscribe immediately, then read REST once to cover a status change during subscription.
    watchedOrderId = orderId;
    await connection.InvokeAsync("WatchOrder", orderId);
    Console.WriteLine("Dang theo doi trang thai don qua SignalR...");

    var current = await http.GetFromJsonAsync<OrderResponseDto>($"/orders/{orderId}");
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

    var latestOrder = await http.GetFromJsonAsync<OrderResponseDto>($"/orders/{orderId}");
    Console.WriteLine($"Trang thai hien tai: {latestOrder?.Status ?? "khong doc duoc"}");
    Console.WriteLine($"Tra cuu lai: {apiBaseUrl}/orders/{orderId}");

    await connection.InvokeAsync("UnwatchOrder", orderId);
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
