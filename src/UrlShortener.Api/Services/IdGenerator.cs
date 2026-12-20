using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace UrlShortener.Api.Services;

public interface IIdGenerator
{
    ValueTask<long> NextAsync(CancellationToken ct = default);
}

/// <summary>
/// Dağıtık ID üretimi: her instance Redis'teki global sayaçtan INCRBY ile
/// BlockSize'lık bir aralık "kiralar", sonra o aralığı bellekte tüketir.
/// Böylece instance'lar çakışmaz ve her ID için Redis'e gidilmez.
/// Instance yeniden başlarsa kullanılmamış aralık boşa gider; bu kabul edilen bir tradeoff.
/// </summary>
public sealed class RedisRangeIdGenerator(IConnectionMultiplexer redis, IOptions<ShortenerOptions> options) : IIdGenerator
{
    private readonly SemaphoreSlim _lock = new(1, 1);
    private long _next;
    private long _end; // dahil değil

    public async ValueTask<long> NextAsync(CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            if (_next >= _end)
            {
                var size = options.Value.IdBlockSize;
                var start = options.Value.IdStartOffset;
                var high = await redis.GetDatabase().StringIncrementAsync(options.Value.IdCounterKey, size);
                _end = start + high;
                _next = _end - size;
            }
            return _next++;
        }
        finally
        {
            _lock.Release();
        }
    }
}
