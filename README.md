# Distributed URL Shortener 

Uzun adresleri kısa linklere çeviren, düşük gecikmeli yönlendirme ve temel tıklama analitiği sunan bir servis.
Kısa linke gelen istek önce Redis'e bakar; sıcak linkler veritabanına hiç uğramaz.

.NET 10 Web API (controller'lar), PostgreSQL ve Redis.

## Proje yapısı

```
src/UrlShortener.Api/
├── Controllers/   UrlsController (oluştur/sorgula/sil/istatistik), RedirectController (/{code})
├── Models/        istek/cevap modelleri
├── Services/      UrlService, RedisRangeIdGenerator, Base62, ShortenerOptions
├── Analytics/     ClickQueue, ClickWriter (arka plan), StatsService
├── Data/          AppDbContext (EF Core)
└── Domain/        ShortUrl, ClickEvent
```

## Akış

```
 POST /api/urls ─► doğrula ─► ID al (Redis sayacı) ─► Base62 kod ─► Postgres'e yaz ─► kısa link

 GET /{code} ─► Redis'te var mı? ──evet──► 302 yönlendirme
                      │ hayır
                      ▼
               Postgres'te ara ─► bulundu ─► Redis'e yaz ─► 302 yönlendirme
                      │ bulunamadı / süresi dolmuş
                      ▼
               Redis'e "yok" işareti (1 dk) ─► 404

 Her yönlendirmede: tıklama bellek içi kuyruğa ─► arka planda toplu yazılır (Postgres)
```

| Katman | Ne tutar | Neden |
|---|---|---|
| Redis `url:{code}` | Kod → asıl adres (24 saat) ya da "bulunamadı" işareti (1 dk) | Sıcak linkler DB'ye gitmez; rastgele kod taraması DB'yi yormaz |
| Redis `shortener:id-counter` | Global ID sayacı | Birden fazla instance'ta kodlar çakışmaz |
| Postgres `short_urls` | Kod, asıl adres, alias mı, oluşturma ve son kullanma zamanı | Kalıcılık |
| Postgres `click_events` | Kod, zaman, referrer, user-agent, IP hash'i | Tıklama analitiği |

```
             ┌──────────┐ cache / ID sayacı ┌──────────┐
 client ───► │   API    │ ─────────────────►│  Redis   │
             └────┬─────┘                   └──────────┘
                  │  short_urls, click_events
                  ▼
             ┌──────────┐
             │ Postgres │
             └──────────┘
```

API stateless'tır: ID'ler Redis'teki ortak sayaçtan blok halinde alındığı için
ileride birden fazla instance çalıştırılsa bile kodlar çakışmaz.

### Önemli kararlar

| Konu | Karar | Neden |
|---|---|---|
| Kod üretimi | Global sayaç → **Base62** | Çakışma yok, kısa ve tahmin edilebilir uzunluk |
| Dağıtık ID | Her instance Redis `INCRBY` ile **1000'lik blok** kiralar | Instance'lar çakışmaz, her ID için Redis'e gidilmez |
| İlk kodlar | Sayaç 238328'den (62³) başlar | İlk kodlar 1-2 karakter olmasın; ilk link `1000` olur |
| Redirect yolu | **Cache-aside**: Redis → yoksa DB → Redis'e yaz | Sıcak linkler DB'ye hiç uğramaz |
| Olmayan kodlar | 1 dk **negatif cache** | Rastgele kod taraması DB'yi yormaz |
| Analytics | Tıklama bellek içi kuyruğa → arka planda **batch insert** (500 olay ya da 2 sn) | Redirect yazma işlemini beklemez |
| Kuyruk doluysa | Olay düşürülür (kapasite 100.000) | Redirect gecikmesi analitikten önemlidir |
| Şema | `db/init.sql` | Postgres container'ı ilk açılışta oluşturur, uygulama migration çalıştırmaz |
| Kaydedilen adres | Normalleştirilmiş adres: yoldaki boşluk/Türkçe karakter kaçışlanır, alan adı punycode'a çevrilir | `Location` başlığına yalnızca ASCII girebilir; ham metin saklansaydı yönlendirme 500 verirdi |
| IP | Ham IP değil, kısaltılmış SHA-256 hash | Tekil ziyaretçi tahmini için yeterli. **Tam anonim değildir**: tuzsuz hash, IPv4'te kaba kuvvetle çözülebilir |

### Alias kuralları

- 3-32 karakter; yalnızca harf, rakam, `-` ve `_`.
- Şu isimler rezerve ve alias olarak alınamaz: `api`, `health`, `openapi`, `scalar`, `swagger`, `favicon.ico` (büyük/küçük harf fark etmez).
- Aynı alias ikinci kez alınırsa `409 Conflict` döner.
- `expiresAt` verilirse gelecekte bir zaman olmalı; süresi dolan link yönlendirmede (`GET /{code}`) `404` verir.
  `GET /api/urls/{code}` süreye bakmaz, süresi dolmuş linkin bilgisini de döner.
- Yalnızca `http` ve `https` adresleri kabul edilir.

### Bilinen sınırlar (MVP)

- **Kimlik doğrulama yok:** herkes herhangi bir linki silebilir. API portu (8080) `docker-compose.yml`'de localhost ile
  sınırlı değildir, aynı ağdaki başkaları da erişebilir.
- **Rate limiting yok** ve **adres uzunluğu sınırı yok** (çok uzun adresler kabul edilir).
- Instance yeniden başlarsa kiraladığı ID bloğunun kalanı boşa gider (kodlarda boşluk olur).
- Bir instance çökerse bellek kuyruğundaki işlenmemiş tıklamalar kaybolur; daha sağlam bir sürümde Redis Streams veya Kafka kullanılabilir.
- Ters proxy arkasında çalışırsa IP hash'i proxy'nin IP'sinden hesaplanır (forwarded header işlenmiyor).
- Otomatik test yok.

## Gereksinimler

- Docker Desktop **veya** Podman (compose desteğiyle)
- Proje hafiftir (Postgres, Redis ve bir .NET API); özel bir bellek ayarı gerekmez, GPU gerekmez.
- Kodu Docker dışında derlemek/çalıştırmak istersen: .NET 10 SDK

## Kurulum (sıfırdan)

Temiz bir makinede (hiç konteyner, hiç volume yok) adım adım. Docker **veya** Podman'dan birini seç.

### Seçenek A: Docker Desktop

1. **Kur ve aç:** [Docker Desktop](https://www.docker.com/products/docker-desktop/) kurulumundan sonra uygulamayı başlat.
   Sol altta "Engine running" yazana kadar bekle. Windows'ta WSL 2 arka ucu gerekir; kurulum sihirbazı ister.
2. **Engine'in çalıştığını doğrula:**
   ```bash
   docker version      # hem Client hem Server bölümü görünmeli
   ```
   `failed to connect to the docker API` hatası, Docker Desktop'ın açık olmadığı anlamına gelir.
3. **Projeyi al:**
   ```bash
   git clone https://github.com/emrullahdnc/url-shortener
   cd url-shortener
   ```
4. **(İsteğe bağlı) Portları değiştir:** `.env.example` dosyasını `.env` olarak kopyala ve düzenle.
5. **Ayağa kaldır:**
   ```bash
   docker compose up -d --build
   ```
   İlk seferde image'lar çekilir ve API derlenir; internet hızına göre birkaç dakika sürer.
6. **Doğrula:**
   ```bash
   docker compose ps                  # api, postgres, redis "Up" olmalı
   curl localhost:8080/health         # Healthy
   ```
   Sonra tarayıcıda http://localhost:8080 aç (Scalar arayüzü).
7. **Durdur / sıfırla:**
   ```bash
   docker compose down        # konteynerleri siler; linkler ve istatistikler volume'da kalır
   docker compose down -v     # volume'ları da siler: tüm linkler, tıklamalar ve ID sayacı gider
   ```

### Seçenek B: Podman

1. **Kur:** [Podman](https://podman.io/) (Windows'ta Podman Desktop veya `winget install RedHat.Podman`).
2. **Compose desteği:** `podman compose` komutu arka planda `docker-compose` ya da `podman-compose` kullanır.
   Biri kurulu değilse `pip install podman-compose` ile ekle. Kontrol: `podman compose version`
3. **Podman makinesini oluştur** (Windows ve macOS'ta Podman bir sanal makinede çalışır; Linux'ta bu adım yok):
   ```bash
   podman machine init
   podman machine start
   ```
   - Windows'ta iki sağlayıcı vardır: **WSL** (önerilen, yönetici yetkisi gerekmez) ve **Hyper-V**.
     `hyperv machines require admin authority` hatası alırsan terminali yönetici olarak aç ya da WSL sağlayıcısını kullan.
   - Mevcut makineleri görmek için: `podman machine ls`. Windows'ta bu komut varsayılan olarak Hyper-V'ye bakıp
     yönetici hatası verebilir; WSL makinelerini yetkisiz görmek için `podman machine ls --all-providers` kullan.
4. **Çalıştığını doğrula:**
   ```bash
   podman info        # Client ve Server/host bilgisi gelmeli
   podman ps
   ```
5. **Projeyi al:**
   ```bash
   git clone https://github.com/emrullahdnc/url-shortener
   cd url-shortener
   ```
6. **(İsteğe bağlı) Portları değiştir:** `.env.example` → `.env` (Docker bölümündeki 4. adımla aynı).
7. **Ayağa kaldır:**
   ```bash
   podman compose up -d --build
   ```
   Image'lar `docker.io/...` adresinden çekilir. İlk seferde bir kayıt defteri (registry) seçme sorusu çıkarsa `docker.io` seç.
8. **Doğrula:**
   ```bash
   podman compose ps
   curl localhost:8080/health
   ```
9. **Durdur / sıfırla:**
   ```bash
   podman compose down        # konteynerleri siler; veriler kalır
   podman compose down -v     # volume'larla birlikte her şeyi siler
   ```

### Adresler

| Servis | Adres |
|---|---|
| **API arayüzü (Scalar)** | http://localhost:8080 → `/scalar`'a yönlendirir |
| OpenAPI | http://localhost:8080/openapi/v1.json |
| Health (Postgres, Redis) | http://localhost:8080/health |
| Postgres (yalnızca localhost) | 127.0.0.1:5434, kullanıcı/şifre/db: `shortener` |
| Redis (yalnızca localhost) | 127.0.0.1:6380 |

> **Güvenlik:** Postgres ve Redis portları yalnızca localhost'a bağlıdır, ama **API portu (8080) sınırlanmamıştır** ve API'de
> kimlik doğrulama yoktur. Paylaşımlı bir ağda çalıştırıyorsan `docker-compose.yml`'deki `api` portunu
> `"127.0.0.1:${API_PORT:-8080}:8080"` yap. Veritabanı şifresi (`shortener`) örnek bir değerdir.

> Aynı makinede başka konteynerler çalışıyorsa portlar çakışmasın diye kontrol et: bu proje 8080, 5434 ve 6380'i kullanır.

### Sık karşılaşılan sorunlar

| Belirti | Neden / çözüm |
|---|---|
| `failed to connect to the docker API` | Docker Desktop kapalı; uygulamayı aç ve motorun başlamasını bekle. |
| `hyperv machines require admin authority` | Podman Hyper-V sağlayıcısı yönetici yetkisi ister; yönetici terminali kullan, WSL makinelerini görmek için `podman machine ls --all-providers` çalıştır ya da WSL sağlayıcısına geç. |
| `port is already allocated` / `address already in use` | Port başka bir uygulamada (8080 sık kullanılır); `.env.example` dosyasını `.env` olarak kopyala, ilgili portu değiştir ve `compose up -d` komutunu tekrar çalıştır. |
| API konteyneri başlamıyor | Postgres ve Redis'in sağlıklı olmasını bekler; `compose ps` ve `compose logs api` ile bak. |
| `/health` içinde `postgres` ya da `redis` hatalı | Servis henüz kalkmadı ya da port/şifre değişti; birkaç saniye bekleyip tekrar dene. |
| Linkler "yok" oluyor | `compose down -v` volume'ları siler; yalnızca `compose down` kullan. |

**Denemek için:** tarayıcıda http://localhost:8080 adresini aç; Scalar arayüzünden tüm endpoint'leri
görüp doğrudan istek atabilirsin. Postman tercih edersen `postman_collection.json` dosyasını import et.

## API

```bash
# Kısa link oluştur
curl -X POST localhost:8080/api/urls -H "Content-Type: application/json" \
  -d '{"url":"https://example.com/cok/uzun/bir/adres"}'

# Custom alias ve son kullanma tarihi
curl -X POST localhost:8080/api/urls -H "Content-Type: application/json" \
  -d '{"url":"https://example.com","alias":"kampanya","expiresAt":"2027-01-01T00:00:00Z"}'

# Redirect (302)
curl -i localhost:8080/kampanya

# Bilgi / istatistik / silme
curl localhost:8080/api/urls/kampanya
curl "localhost:8080/api/urls/kampanya/stats?days=7"
curl -X DELETE localhost:8080/api/urls/kampanya
```

Örnek cevap (oluşturma, `201 Created`):

```json
{
  "code": "1000",
  "shortUrl": "http://localhost:8080/1000",
  "longUrl": "https://example.com/cok/uzun/bir/adres",
  "createdAt": "2026-12-20T14:30:56.9523183+00:00",
  "expiresAt": null
}
```

`longUrl` normalleştirilmiş haliyle döner: örneğin `https://example.com` → `https://example.com/`,
`/a b/çay` → `/a%20b/%C3%A7ay`, `bücher.example` → `xn--bcher-kva.example`.

Örnek cevap (istatistik; `days` 1-365 arası, varsayılan 30):

```json
{
  "code": "1000",
  "totalClicks": 2,
  "daily": [{ "day": "2026-12-20", "count": 2 }],
  "topReferrers": [{ "label": "(direct)", "count": 2 }],
  "topUserAgents": [{ "label": "curl/8.19.0", "count": 2 }]
}
```

| İstek | Cevap |
|---|---|
| `POST /api/urls` | `201` oluşturuldu · `400` geçersiz adres/alias/tarih · `409` alias kullanımda |
| `GET /{code}` | `302` yönlendirme · `404` yok, süresi dolmuş ya da kod 32 karakterden uzun |
| `GET /api/urls/{code}` | `200` · `404` |
| `GET /api/urls/{code}/stats` | `200` · `404` |
| `DELETE /api/urls/{code}` | `204` · `404` |

> Tarayıcıdan `/{code}` denendiğinde yönlendirme takip edilip hedef sayfa açılır; 302'yi görmek için `curl -i` ya da Postman kullan.

## Sonraki adımlar

- Kimlik doğrulama (özellikle silme için) ve link oluşturmada rate limiting
- Adres uzunluğu sınırı
- IP hash'inde gizli anahtarlı HMAC; ters proxy için forwarded header desteği
- Tıklama olaylarını Redis Streams'e taşımak
- Otomatik testler
