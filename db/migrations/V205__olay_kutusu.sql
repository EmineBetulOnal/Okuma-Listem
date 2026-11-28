-- #15 Olay kutusu (transactional outbox)
--
-- Servisler RabbitMQ'ya doğrudan yayın yapmaz. Olayı, veriyi değiştiren transaction'ın
-- İÇİNDE bu tabloya yazar (OlayKutusu.EkleAsync). Böylece:
--   * ROLLBACK → olay da yok (yayınlanmamış bir değişiklik için olay gitmez),
--   * COMMIT   → olay kesin kayıtlıdır; RabbitMQ o an kapalı olsa bile kaybolmaz.
-- Arka plandaki aktarıcı (Shared/Olaylar/OutboxAktarici) gönderilmemiş satırları sırayla
-- okur, RabbitMQ'ya yayınlar (publisher confirm), sonra gonderilme_tarihi'ni doldurur.
-- Teslim garantisi "en az bir kez"dir: tüketiciler aynı olayı iki kez almaya dayanıklı olmalı
-- (olay_id = AMQP message-id).

CREATE TABLE olay_kutusu (
    olay_id           uuid         PRIMARY KEY,
    tur               varchar(100) NOT NULL,   -- routing key, ör. reading.review.created
    veri              jsonb        NOT NULL,
    olusturma_tarihi  timestamptz  NOT NULL DEFAULT clock_timestamp(),
    gonderilme_tarihi timestamptz,             -- NULL = henüz yayınlanmadı
    deneme_sayisi     integer      NOT NULL DEFAULT 0,
    son_hata          varchar(2000),

    CONSTRAINT ck_olay_kutusu_tur CHECK (tur ~ '^[a-z]+(\.[a-z]+)+$')
);

COMMENT ON TABLE olay_kutusu IS 'Transactional outbox (#15). Gönderilen satırlar 7 gün sonra aktarıcı tarafından silinir.';

-- Aktarıcının sorgusu: gönderilmemişler, eskiden yeniye.
CREATE INDEX ix_olay_kutusu_bekleyen ON olay_kutusu (olusturma_tarihi) WHERE gonderilme_tarihi IS NULL;

-- Yeni olay → aktarıcıyı uyandır (LISTEN olay_kutusu). NOTIFY yalnızca COMMIT'te teslim
-- edilir; ROLLBACK olan transaction'ın bildirimi hiç gitmez. Aktarıcı ayrıca birkaç
-- saniyede bir tabloyu yoklar, bildirim kaçarsa olay yine gider.
CREATE FUNCTION fn_olay_kutusu_bildir() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
    PERFORM pg_notify('olay_kutusu', '');
    RETURN NULL;
END $$;

CREATE TRIGGER trg_olay_kutusu_bildir AFTER INSERT ON olay_kutusu
    FOR EACH STATEMENT EXECUTE FUNCTION fn_olay_kutusu_bildir();

-- Okuyucu adına çalışan servisler olay yazar; okuyamaz, değiştiremez (aktarıcı sahibin yetkisiyle çalışır).
REVOKE ALL ON olay_kutusu FROM rol_okuyucu;
GRANT INSERT ON olay_kutusu TO rol_okuyucu;
