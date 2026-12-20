using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using UrlShortener.Api.Analytics;
using UrlShortener.Api.Domain;
using UrlShortener.Api.Services;

namespace UrlShortener.Api.Controllers;

/// <summary>
/// Kısa linkten asıl adrese yönlendirme. Sıcak yol: Redis → (gerekirse) DB → 302.
/// Tıklama kaydı kuyruğa bırakılır, yönlendirme onu beklemez.
/// </summary>
[ApiController]
public sealed class RedirectController(
    UrlService urlService,
    ClickQueue clickQueue,
    TimeProvider clock) : ControllerBase
{
    private const int MaxCodeLength = 32;
    private const int MaxHeaderLength = 512;

    /// <summary>Kısa linki asıl adrese yönlendirir (302).</summary>
    /// <remarks>Tarayıcıdan denendiğinde yönlendirme takip edip hedef sayfayı açmaya çalışır; 302'yi görmek için curl ya da Postman kullan.</remarks>
    [HttpGet("/{code}")]
    public async Task<IActionResult> Go(string code, CancellationToken ct)
    {
        if (code.Length > MaxCodeLength)
            return NotFound();

        var target = await urlService.ResolveAsync(code, ct);
        if (target is null)
            return NotFound();

        clickQueue.Enqueue(new ClickEvent
        {
            Code = code,
            ClickedAt = clock.GetUtcNow(),
            Referrer = Truncate(Request.Headers.Referer.ToString()),
            UserAgent = Truncate(Request.Headers.UserAgent.ToString()),
            IpHash = HashIp(HttpContext.Connection.RemoteIpAddress?.ToString()),
        });

        return Redirect(target); // 302
    }

    private static string? Truncate(string value)
    {
        if (string.IsNullOrEmpty(value))
            return null;

        return value.Length <= MaxHeaderLength ? value : value[..MaxHeaderLength];
    }

    /// <summary>Ham IP saklanmaz; tekil ziyaretçi tahmini için kısaltılmış hash yeterli.</summary>
    private static string? HashIp(string? ip)
    {
        if (ip is null)
            return null;

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(ip));
        return Convert.ToHexString(hash)[..16];
    }
}
