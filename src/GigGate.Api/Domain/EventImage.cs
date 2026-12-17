namespace GigGate.Api.Domain;

/// <summary>Durable event cover image bytes stored in PostgreSQL.</summary>
public sealed class EventImage
{
    public string FileName { get; set; } = "";
    public string ContentType { get; set; } = "";
    public byte[] Data { get; set; } = [];
    public DateTimeOffset CreatedAt { get; set; }
}
