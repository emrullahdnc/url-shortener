using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using UrlShortener.Api.Analytics;
using UrlShortener.Api.Domain;
using UrlShortener.Api.Models;
using UrlShortener.Api.Services;

namespace UrlShortener.Api.Controllers;

/// <summary>Kısa link oluşturma, sorgulama, silme ve istatistik.</summary>
[ApiController]
[Route("api/urls")]
public sealed class UrlsController(
    UrlService urlService,
    StatsService statsService,
    IOptions<ShortenerOptions> options) : ControllerBase
{
    /// <summary>Yeni kısa link oluşturur.</summary>
    [HttpPost]
    public async Task<IActionResult> Create(CreateUrlRequest request, CancellationToken ct)
    {
        var result = await urlService.CreateAsync(request.Url, request.Alias, request.ExpiresAt, ct);

        if (result.Url is null)
        {
            var error = new ErrorResponse(result.Error!);
            return result.Conflict ? Conflict(error) : BadRequest(error);
        }

        var response = ToResponse(result.Url);
        return CreatedAtAction(nameof(Get), new { code = response.Code }, response);
    }

    /// <summary>Kısa linkin bilgilerini döner.</summary>
    [HttpGet("{code}")]
    public async Task<IActionResult> Get(string code, CancellationToken ct)
    {
        var url = await urlService.FindAsync(code, ct);
        if (url is null)
            return NotFound();

        return Ok(ToResponse(url));
    }

    /// <summary>Kısa linki siler.</summary>
    [HttpDelete("{code}")]
    public async Task<IActionResult> Delete(string code, CancellationToken ct)
    {
        var deleted = await urlService.DeleteAsync(code, ct);
        if (!deleted)
            return NotFound();

        return NoContent();
    }

    /// <summary>Tıklama istatistikleri (son N gün).</summary>
    [HttpGet("{code}/stats")]
    public async Task<IActionResult> Stats(string code, [FromQuery] int days = 30, CancellationToken ct = default)
    {
        var url = await urlService.FindAsync(code, ct);
        if (url is null)
            return NotFound();

        var stats = await statsService.GetAsync(code, Math.Clamp(days, 1, 365), ct);
        return Ok(stats);
    }

    private UrlResponse ToResponse(ShortUrl url)
    {
        var baseUrl = options.Value.BaseUrl.TrimEnd('/');
        return new UrlResponse(url.Code, $"{baseUrl}/{url.Code}", url.LongUrl, url.CreatedAt, url.ExpiresAt);
    }
}
