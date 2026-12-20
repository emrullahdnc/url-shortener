using Microsoft.Extensions.Options;
using UrlShortener.Api.Data;
using UrlShortener.Api.Domain;
using UrlShortener.Api.Services;

namespace UrlShortener.Api.Analytics;

/// <summary>Kuyruktaki tıklamaları toplu (batch) halde veritabanına yazar.</summary>
public sealed class ClickWriter(
    ClickQueue queue,
    IServiceScopeFactory scopes,
    IOptions<ShortenerOptions> options,
    ILogger<ClickWriter> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var opts = options.Value;
        var batch = new List<ClickEvent>(opts.ClickBatchSize);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                // İlk olay gelene kadar bekle, sonra flush süresi dolana ya da batch dolana kadar topla.
                if (!await queue.Reader.WaitToReadAsync(stoppingToken)) break;

                using var window = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                window.CancelAfter(opts.ClickFlushInterval);
                try
                {
                    while (batch.Count < opts.ClickBatchSize)
                    {
                        if (queue.Reader.TryRead(out var click)) { batch.Add(click); continue; }
                        if (!await queue.Reader.WaitToReadAsync(window.Token)) break;
                    }
                }
                catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested) { }

                await FlushAsync(batch, CancellationToken.None);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "{Count} tıklama yazılamadı, batch atlandı.", batch.Count);
                batch.Clear();
            }
        }

        // Kapanışta kuyrukta kalanları yaz.
        while (queue.Reader.TryRead(out var rest)) batch.Add(rest);
        await FlushAsync(batch, CancellationToken.None);
    }

    private async Task FlushAsync(List<ClickEvent> batch, CancellationToken ct)
    {
        if (batch.Count == 0) return;
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.ClickEvents.AddRange(batch);
        await db.SaveChangesAsync(ct);
        logger.LogDebug("{Count} tıklama yazıldı.", batch.Count);
        batch.Clear();
    }
}
