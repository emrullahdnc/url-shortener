namespace UrlShortener.Api.Models;

/// <summary>Kısa link oluşturma isteği.</summary>
public sealed record CreateUrlRequest(string Url, string? Alias, DateTimeOffset? ExpiresAt);

/// <summary>Kısa link bilgisi.</summary>
public sealed record UrlResponse(string Code, string ShortUrl, string LongUrl, DateTimeOffset CreatedAt, DateTimeOffset? ExpiresAt);

public sealed record ErrorResponse(string Error);
