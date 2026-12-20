namespace UrlShortener.Api.Services;

public sealed class ShortenerOptions
{
    /// <summary>Kısa linklerin önüne konacak taban adres, örn. http://localhost:8080</summary>
    public string BaseUrl { get; set; } = "http://localhost:8080";

    /// <summary>Global ID sayacının Redis anahtarı.</summary>
    public string IdCounterKey { get; set; } = "shortener:id-counter";

    /// <summary>Her instance'ın Redis'ten tek seferde aldığı ID adedi.</summary>
    public int IdBlockSize { get; set; } = 1000;

    /// <summary>İlk kodlar 1-2 karakterlik olmasın diye sayaç bu değerden başlar (62^3 = 238328).</summary>
    public long IdStartOffset { get; set; } = 238_328;

    public TimeSpan CacheTtl { get; set; } = TimeSpan.FromHours(24);
    public TimeSpan NegativeCacheTtl { get; set; } = TimeSpan.FromMinutes(1);

    public int ClickBatchSize { get; set; } = 500;
    public TimeSpan ClickFlushInterval { get; set; } = TimeSpan.FromSeconds(2);
    public int ClickQueueCapacity { get; set; } = 100_000;
}
