using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using StackExchange.Redis;
using UrlShortener.Api.Data;
using UrlShortener.Api.Domain;

namespace UrlShortener.Api.Services;

public sealed record CreateResult(ShortUrl? Url, string? Error, bool Conflict = false);

public sealed partial class UrlService(
    AppDbContext db,
    IConnectionMultiplexer redis,
    IIdGenerator ids,
    TimeProvider clock,
    IOptions<ShortenerOptions> options)
{
    private const string NotFoundMarker = "!";
    private const int MaxGeneratedAttempts = 5;
    private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
        { "api", "health", "openapi", "scalar", "swagger", "favicon.ico" };

    [GeneratedRegex("^[A-Za-z0-9_-]{3,32}$")]
    private static partial Regex AliasRegex();

    private static string CacheKey(string code) => $"url:{code}";

    /// <summary>
    /// Location başlığına yalnızca ASCII girebilir. AbsoluteUri yolu kaçışlar ama Unicode alan adlarını (bücher.example)
    /// olduğu gibi bırakır; bu yüzden alan adı punycode'a (xn--...) çevrilir.
    /// </summary>
    private static string ToRedirectSafeUrl(Uri uri)
    {
        if (uri.HostNameType == UriHostNameType.Dns && uri.IdnHost != uri.Host)
            return new UriBuilder(uri) { Host = uri.IdnHost }.Uri.AbsoluteUri;

        return uri.AbsoluteUri;
    }

    public async Task<CreateResult> CreateAsync(string longUrl, string? alias, DateTimeOffset? expiresAt, CancellationToken ct)
    {
        if (!Uri.TryCreate(longUrl, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            return new(null, "url geçerli bir http/https adresi olmalı.");

        // Ham metin değil normalleştirilmiş adres saklanır: yoldaki boşluk, Türkçe karakter gibi karakterler kaçışlanır.
        // Aksi halde link kaydedilir ama yönlendirme (Location başlığı) 500 verir.
        longUrl = ToRedirectSafeUrl(uri);

        var now = clock.GetUtcNow();
        if (expiresAt is { } exp && exp <= now)
            return new(null, "expiresAt gelecekte bir zaman olmalı.");

        if (alias is not null)
        {
            if (!AliasRegex().IsMatch(alias) || Reserved.Contains(alias))
                return new(null, "alias 3-32 karakter olmalı, yalnızca harf, rakam, '-' ve '_' içerebilir.");

            var entity = new ShortUrl { Id = await ids.NextAsync(ct), Code = alias, LongUrl = longUrl, IsCustomAlias = true, CreatedAt = now, ExpiresAt = expiresAt };
            return await TryInsertAsync(entity, ct)
                ? new(entity, null)
                : new(null, $"'{alias}' zaten kullanımda.", Conflict: true);
        }

        // Üretilen kod, daha önce aynı metinle alınmış bir custom alias'a denk gelebilir; o durumda sıradaki ID ile tekrar dene.
        for (var attempt = 0; attempt < MaxGeneratedAttempts; attempt++)
        {
            var id = await ids.NextAsync(ct);
            var entity = new ShortUrl { Id = id, Code = Base62.Encode(id), LongUrl = longUrl, CreatedAt = now, ExpiresAt = expiresAt };
            if (await TryInsertAsync(entity, ct))
                return new(entity, null);
        }
        throw new InvalidOperationException("Benzersiz kod üretilemedi.");
    }

    public async Task<string?> ResolveAsync(string code, CancellationToken ct)
    {
        var cache = redis.GetDatabase();
        var cached = await cache.StringGetAsync(CacheKey(code));
        if (cached.HasValue)
            return cached == NotFoundMarker ? null : (string?)cached;

        var now = clock.GetUtcNow();
        var entity = await db.ShortUrls.AsNoTracking().FirstOrDefaultAsync(x => x.Code == code, ct);

        if (entity is null || entity.IsExpired(now))
        {
            await cache.StringSetAsync(CacheKey(code), NotFoundMarker, options.Value.NegativeCacheTtl);
            return null;
        }

        var ttl = options.Value.CacheTtl;
        if (entity.ExpiresAt is { } exp && exp - now < ttl) ttl = exp - now;
        await cache.StringSetAsync(CacheKey(code), entity.LongUrl, ttl);
        return entity.LongUrl;
    }

    public Task<ShortUrl?> FindAsync(string code, CancellationToken ct) =>
        db.ShortUrls.AsNoTracking().FirstOrDefaultAsync(x => x.Code == code, ct);

    public async Task<bool> DeleteAsync(string code, CancellationToken ct)
    {
        var deleted = await db.ShortUrls.Where(x => x.Code == code).ExecuteDeleteAsync(ct);
        await redis.GetDatabase().KeyDeleteAsync(CacheKey(code));
        return deleted > 0;
    }

    private async Task<bool> TryInsertAsync(ShortUrl entity, CancellationToken ct)
    {
        db.ShortUrls.Add(entity);
        try
        {
            await db.SaveChangesAsync(ct);
            // Bu kod için önceden yazılmış olası "bulunamadı" cache kaydını temizle.
            await redis.GetDatabase().KeyDeleteAsync(CacheKey(entity.Code));
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            db.Entry(entity).State = EntityState.Detached;
            return false;
        }
    }
}
