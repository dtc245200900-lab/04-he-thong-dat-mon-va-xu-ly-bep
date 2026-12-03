namespace OrderApi.Models;

public sealed class OrderOutboxMessage
{
    public int Id { get; set; }
    public Guid MessageId { get; set; } = Guid.NewGuid();
    public string SourceService { get; set; } = "";
    public string EventName { get; set; } = "";
    public string Payload { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? PublishedAt { get; set; }
}
