using Microsoft.EntityFrameworkCore;
using UrlShortener.Api.Data;

namespace UrlShortener.Api.Analytics;

public sealed record DailyCount(DateOnly Day, long Count);
public sealed record LabelCount(string Label, long Count);
public sealed record UrlStats(string Code, long TotalClicks, IReadOnlyList<DailyCount> Daily, IReadOnlyList<LabelCount> TopReferrers, IReadOnlyList<LabelCount> TopUserAgents);

public sealed class StatsService(AppDbContext db)
{
    public async Task<UrlStats> GetAsync(string code, int days, CancellationToken ct)
    {
        var since = DateTimeOffset.UtcNow.Date.AddDays(-(days - 1));

        var total = await db.ClickEvents.LongCountAsync(x => x.Code == code, ct);

        var daily = await db.Database.SqlQuery<DailyCount>($"""
            SELECT (clicked_at AT TIME ZONE 'UTC')::date AS "Day", count(*) AS "Count"
            FROM click_events
            WHERE code = {code} AND clicked_at >= {new DateTimeOffset(since, TimeSpan.Zero)}
            GROUP BY 1 ORDER BY 1
            """).ToListAsync(ct);

        var referrers = await TopAsync(code, "referrer", ct);
        var agents = await TopAsync(code, "user_agent", ct);

        return new UrlStats(code, total, daily, referrers, agents);
    }

    private Task<List<LabelCount>> TopAsync(string code, string column, CancellationToken ct)
    {
        // column yalnızca bu sınıftaki sabit değerlerden gelir; kullanıcı girdisi değildir.
        var sql = $"""
            SELECT COALESCE(NULLIF({column}, ''), '(direct)') AS "Label", count(*) AS "Count"
            FROM click_events WHERE code = @p0
            GROUP BY 1 ORDER BY 2 DESC LIMIT 5
            """;
        return db.Database.SqlQueryRaw<LabelCount>(sql, new Npgsql.NpgsqlParameter("p0", code)).ToListAsync(ct);
    }
}
