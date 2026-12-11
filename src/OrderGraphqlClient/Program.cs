using System.Net.Http.Json;
using System.Text.Json;

var apiBaseUrl = args.Length > 0 ? args[0].TrimEnd('/') : "http://localhost:5258";
using var http = new HttpClient { BaseAddress = new Uri(apiBaseUrl) };
http.Timeout = TimeSpan.FromSeconds(15);

var compactMenuQuery = """
    query CompactMenu {
      menu {
        id
        name
        price
      }
    }
    """;

var kitchenDashboardQuery = """
    query KitchenDashboard {
      orders {
        id
        customerName
        status
        totalAmount
        items {
          menuItemName
          quantity
          lineTotal
        }
      }
    }
    """;

await SendGraphqlQueryAsync(http, "Truy van gon cho thuc don", compactMenuQuery);
await SendGraphqlQueryAsync(http, "Truy van bang dieu khien don hang", kitchenDashboardQuery);

static async Task SendGraphqlQueryAsync(HttpClient http, string title, string query)
{
    Console.WriteLine();
    Console.WriteLine(title);
    Console.WriteLine(new string('-', title.Length));
    Console.WriteLine(query);

    try
    {
        using var response = await http.PostAsJsonAsync("/graphql", new GraphqlRequest(query));
        var body = await response.Content.ReadFromJsonAsync<GraphqlResponse>();
        if (body is null)
        {
            Console.WriteLine($"API tra {(int)response.StatusCode} nhung khong co noi dung GraphQL.");
            return;
        }

        if (body.Errors is { Length: > 0 })
        {
            Console.WriteLine($"GraphQL error ({(int)response.StatusCode}):");
            foreach (var error in body.Errors)
            {
                Console.WriteLine($"- {error.Message}");
            }
            return;
        }

        if (!response.IsSuccessStatusCode)
        {
            Console.WriteLine($"HTTP {(int)response.StatusCode} {response.StatusCode}");
            return;
        }

        Console.WriteLine(JsonSerializer.Serialize(
            body.Data,
            new JsonSerializerOptions { WriteIndented = true }));
    }
    catch (HttpRequestException exception)
    {
        Console.WriteLine($"Khong the ket noi GraphQL API tai {http.BaseAddress}: {exception.Message}");
    }
    catch (TaskCanceledException)
    {
        Console.WriteLine("Het thoi gian cho GraphQL API phan hoi.");
    }
    catch (JsonException exception)
    {
        Console.WriteLine($"Phan hoi GraphQL khong doc duoc: {exception.Message}");
    }
}

record GraphqlRequest(string Query);
record GraphqlResponse(JsonElement? Data, GraphqlError[]? Errors);
record GraphqlError(string Message);