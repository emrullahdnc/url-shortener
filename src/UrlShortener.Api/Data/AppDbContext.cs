using Microsoft.EntityFrameworkCore;
using UrlShortener.Api.Domain;

namespace UrlShortener.Api.Data;

/// <summary>
/// Şema db/init.sql ile oluşturulur (birden fazla instance aynı anda migration çalıştırmasın diye).
/// Buradaki eşleme o şemayla birebir aynıdır.
/// </summary>
public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<ShortUrl> ShortUrls => Set<ShortUrl>();
    public DbSet<ClickEvent> ClickEvents => Set<ClickEvent>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<ShortUrl>(e =>
        {
            e.ToTable("short_urls");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            e.Property(x => x.Code).HasColumnName("code").HasMaxLength(32);
            e.Property(x => x.LongUrl).HasColumnName("long_url");
            e.Property(x => x.IsCustomAlias).HasColumnName("is_custom_alias");
            e.Property(x => x.CreatedAt).HasColumnName("created_at");
            e.Property(x => x.ExpiresAt).HasColumnName("expires_at");
            e.HasIndex(x => x.Code).IsUnique();
        });

        b.Entity<ClickEvent>(e =>
        {
            e.ToTable("click_events");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id").UseIdentityAlwaysColumn();
            e.Property(x => x.Code).HasColumnName("code").HasMaxLength(32);
            e.Property(x => x.ClickedAt).HasColumnName("clicked_at");
            e.Property(x => x.Referrer).HasColumnName("referrer");
            e.Property(x => x.UserAgent).HasColumnName("user_agent");
            e.Property(x => x.IpHash).HasColumnName("ip_hash");
            e.HasIndex(x => new { x.Code, x.ClickedAt });
        });
    }
}
