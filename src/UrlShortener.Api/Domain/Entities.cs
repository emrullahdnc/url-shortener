namespace UrlShortener.Api.Domain;

public sealed class ShortUrl
{
    public long Id { get; set; }
    public required string Code { get; set; }
    public required string LongUrl { get; set; }
    public bool IsCustomAlias { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ExpiresAt { get; set; }

    public bool IsExpired(DateTimeOffset now) => ExpiresAt is { } exp && exp <= now;
}

public sealed class ClickEvent
{
    public long Id { get; set; }
    public required string Code { get; set; }
    public DateTimeOffset ClickedAt { get; set; }
    public string? Referrer { get; set; }
    public string? UserAgent { get; set; }
    public string? IpHash { get; set; }
}
