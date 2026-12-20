using System.Threading.Channels;
using Microsoft.Extensions.Options;
using UrlShortener.Api.Domain;
using UrlShortener.Api.Services;

namespace UrlShortener.Api.Analytics;

/// <summary>
/// Redirect isteğini bekletmeden tıklamayı kuyruğa bırakır.
/// Kuyruk doluysa olay düşürülür: analytics, redirect gecikmesinden daha az önemlidir.
/// </summary>
public sealed class ClickQueue
{
    private readonly Channel<ClickEvent> _channel;
    private long _dropped;

    public ClickQueue(IOptions<ShortenerOptions> options)
    {
        _channel = Channel.CreateBounded<ClickEvent>(new BoundedChannelOptions(options.Value.ClickQueueCapacity)
        {
            FullMode = BoundedChannelFullMode.DropWrite,
            SingleReader = true,
        }, _ => Interlocked.Increment(ref _dropped));
    }

    public long Dropped => Interlocked.Read(ref _dropped);
    public ChannelReader<ClickEvent> Reader => _channel.Reader;

    public void Enqueue(ClickEvent click) => _channel.Writer.TryWrite(click);
    public void Complete() => _channel.Writer.TryComplete();
}
