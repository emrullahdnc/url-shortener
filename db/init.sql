-- Postgres container ilk kez oluşturulurken bir kez çalışır.
CREATE TABLE IF NOT EXISTS short_urls (
    id              BIGINT       PRIMARY KEY,
    code            VARCHAR(32)  NOT NULL,
    long_url        TEXT         NOT NULL,
    is_custom_alias BOOLEAN      NOT NULL DEFAULT FALSE,
    created_at      TIMESTAMPTZ  NOT NULL,
    expires_at      TIMESTAMPTZ  NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_short_urls_code ON short_urls (code);

CREATE TABLE IF NOT EXISTS click_events (
    id          BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    code        VARCHAR(32)  NOT NULL,
    clicked_at  TIMESTAMPTZ  NOT NULL,
    referrer    TEXT         NULL,
    user_agent  TEXT         NULL,
    ip_hash     VARCHAR(16)  NULL
);
CREATE INDEX IF NOT EXISTS ix_click_events_code_clicked_at ON click_events (code, clicked_at);
