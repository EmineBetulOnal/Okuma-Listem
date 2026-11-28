-- #14 Oneri_MV: oneri_view'ın materialized hali.
--
-- * Önerilerim sayfası buradan okur: okur başına indeksli bir aralık taraması.
-- * Veri yenilenene kadar sabittir. Yenileme: SELECT fn_oneri_mv_yenile();
--   #15'te worker, okuma/review/ilgi event'lerinden sonra çağırır; o zamana kadar
--   yönetici uç noktası (POST /api/reading/yonetim/oneri/yenile) kullanılır.
-- * REFRESH ... CONCURRENTLY: yenileme sırasında okuyanlar beklemez. Bunun için
--   MV'de tüm satırları kapsayan bir UNIQUE indeks gerekir.

-- Okur başına yalnızca en iyi 100 öneri saklanır (Önerilerim uç noktası en fazla 100 döner).
-- 5.000 okurluk ölçümde tüm öneriler 2,6 M satır / 273 MB tutuyordu (db/analysis/14-oneri.md).
CREATE MATERIALIZED VIEW oneri_mv AS
SELECT kullanici_id, kitap_id, skor, oneren_okur_sayisi, sira
  FROM (SELECT kullanici_id, kitap_id, skor, oneren_okur_sayisi,
               row_number() OVER (PARTITION BY kullanici_id
                                  ORDER BY skor DESC, oneren_okur_sayisi DESC, kitap_id)::int AS sira
          FROM oneri_view) o
 WHERE sira <= 100
WITH DATA;

CREATE UNIQUE INDEX ux_oneri_mv ON oneri_mv (kullanici_id, kitap_id);
-- Önerilerim: WHERE kullanici_id = @me ORDER BY sira LIMIT n → indeks aralık taraması, sıralama yok.
CREATE INDEX ix_oneri_mv_sira ON oneri_mv (kullanici_id, sira) INCLUDE (kitap_id, skor, oneren_okur_sayisi);

COMMENT ON MATERIALIZED VIEW oneri_mv IS
    'oneri_view anlık görüntüsü (#14). fn_oneri_mv_yenile() ile yenilenir; son yenileme: oneri_mv_durum.';

-- Son yenilenme zamanı (tek satır). Arayüz "öneriler şu tarihte güncellendi" gösterir.
CREATE TABLE oneri_mv_durum (
    tek              boolean     PRIMARY KEY DEFAULT true CHECK (tek),
    yenilenme_tarihi timestamptz NOT NULL,
    sure_ms          integer
);
INSERT INTO oneri_mv_durum (yenilenme_tarihi) VALUES (now());

-- MV'yi yalnızca sahibi yenileyebilir. SECURITY DEFINER: çağıran (servis / worker) sahibin
-- yetkisiyle yeniler; search_path sabitlenir (bkz. V202).
CREATE FUNCTION fn_oneri_mv_yenile() RETURNS oneri_mv_durum
LANGUAGE plpgsql SECURITY DEFINER SET search_path = public, pg_temp AS $$
DECLARE
    baslangic timestamptz := clock_timestamp();
    sonuc     oneri_mv_durum;
BEGIN
    REFRESH MATERIALIZED VIEW CONCURRENTLY oneri_mv;
    UPDATE oneri_mv_durum
       SET yenilenme_tarihi = now(),
           sure_ms = (extract(epoch FROM clock_timestamp() - baslangic) * 1000)::int
    RETURNING * INTO sonuc;
    RETURN sonuc;
END $$;

REVOKE EXECUTE ON FUNCTION fn_oneri_mv_yenile() FROM PUBLIC;
GRANT  EXECUTE ON FUNCTION fn_oneri_mv_yenile() TO rol_admin;
