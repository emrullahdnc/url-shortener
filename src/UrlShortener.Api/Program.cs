using Microsoft.EntityFrameworkCore;
using Scalar.AspNetCore;
using StackExchange.Redis;
using UrlShortener.Api.Analytics;
using UrlShortener.Api.Data;
using UrlShortener.Api.Services;

var builder = WebApplication.CreateBuilder(args);

var postgresConnection = builder.Configuration.GetConnectionString("Postgres")
    ?? throw new InvalidOperationException("ConnectionStrings:Postgres tanımlı değil.");
var redisConnection = builder.Configuration.GetConnectionString("Redis")
    ?? throw new InvalidOperationException("ConnectionStrings:Redis tanımlı değil.");

// Ayarlar
builder.Services.Configure<ShortenerOptions>(builder.Configuration.GetSection("Shortener"));
builder.Services.AddSingleton(TimeProvider.System);

// Postgres ve Redis
builder.Services.AddDbContextPool<AppDbContext>(o => o.UseNpgsql(postgresConnection));
builder.Services.AddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect(redisConnection));

// Kısa link servisleri
builder.Services.AddSingleton<IIdGenerator, RedisRangeIdGenerator>();
builder.Services.AddScoped<UrlService>();

// Tıklama analitiği: kuyruk + arka planda toplu yazan servis
builder.Services.AddSingleton<ClickQueue>();
builder.Services.AddHostedService<ClickWriter>();
builder.Services.AddScoped<StatsService>();

// API
builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddHealthChecks()
    .AddNpgSql(postgresConnection, name: "postgres")
    .AddRedis(redisConnection, name: "redis");

var app = builder.Build();

// API tanımı /openapi/v1.json'da; Scalar arayüzü /scalar'da, ana sayfa oraya yönlendirir.
app.MapOpenApi();
app.MapScalarApiReference(o => o.WithTitle("URL Shortener"));
app.MapGet("/", () => Results.Redirect("/scalar")).ExcludeFromDescription();

app.MapHealthChecks("/health");
app.MapControllers();

app.Run();

public partial class Program;
