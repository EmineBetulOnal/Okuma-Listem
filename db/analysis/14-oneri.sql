-- #14 Oneri_View ve Oneri_MV performans karşılaştırması
--
-- Çalıştırma (migration'lar uygulandıktan sonra):
--   docker compose -f deploy/docker-compose.yml exec -T postgres \
--       psql -U okuma -d okuma_listem -v ON_ERROR_STOP=1 < db/analysis/14-oneri.sql
--
-- #7 seed verisi henüz olmadığı için kendi sentetik verisini üretir (id'ler 1.000.000'dan başlar):
-- 5.000 okur, 3.000 kitap, 25 tür, ~250.000 okuma_durumu, ~100.000 review.
-- Kitap popülerliği çarpık dağılımlıdır (random()^2): az sayıda kitap çok okunur, gerçeğe yakın.
-- Her şey tek transaction'da çalışır ve sonda ROLLBACK edilir; veritabanında iz bırakmaz.
-- Sonuçlar: db/analysis/14-oneri.md
--
-- NOT: kitap tablosunun sütunları #6'da kesinleşecek; gerekirse kitap INSERT'i güncellenmeli.

\set QUIET on
\pset pager off
\set okur 5000
\set kitap 3000
\set tur 25
BEGIN;

-- ---------------------------------------------------------------------------
-- Sentetik veri
-- ---------------------------------------------------------------------------
SELECT setseed(0.14) \g /dev/null

INSERT INTO kitap (kitap_id, baslik)
SELECT 1000000 + i, 'Analiz Kitabı ' || i FROM generate_series(1, :kitap) i;

INSERT INTO kullanici (kullanici_id, kullanici_adi, eposta, sifre_hash)
SELECT 1000000 + i, 'analiz_' || i, 'analiz' || i || '@test.local', 'x' FROM generate_series(1, :okur) i;
INSERT INTO okuyucu (kullanici_id) SELECT 1000000 + i FROM generate_series(1, :okur) i;

-- kullanici_ilgi.tur_id → tur FK'si (#6): analiz türleri yoksa eklenir.
INSERT INTO tur (tur_id, ad) SELECT i, 'Analiz türü ' || i FROM generate_series(1, :tur) i ON CONFLICT DO NOTHING;

-- Her okura 1–3 ilgi türü.
INSERT INTO kullanici_ilgi (kullanici_id, tur_id)
SELECT DISTINCT 1000000 + i, 1 + floor(random() * :tur)::int
  FROM generate_series(1, :okur) i, generate_series(1, 3);

-- Okur başına ~50 farklı kitap; durumların yarısı "bitirildi".
INSERT INTO okuma_durumu (kullanici_id, kitap_id, durum, bitis_tarihi)
SELECT u, k, d, CASE WHEN d IN ('bitirildi', 'DNF') THEN current_date - (random() * 700)::int END
  FROM (SELECT u, k, (ARRAY['TBR', 'okunuyor', 'bitirildi', 'bitirildi', 'bitirildi', 'DNF'])[1 + floor(random() * 6)::int] AS d
          FROM (SELECT DISTINCT 1000000 + i AS u, 1000001 + floor(:kitap * random() ^ 2)::int AS k
                  FROM generate_series(1, :okur) i, generate_series(1, 56)) x) y;

-- Bitirilen kitapların %80'ine review; puanların ~%60'ı 4–5.
INSERT INTO review (kullanici_id, kitap_id, puan)
SELECT kullanici_id, kitap_id, (ARRAY[1, 2, 3, 3, 4, 4, 4, 5, 5, 5])[1 + floor(random() * 10)::int]
  FROM okuma_durumu
 WHERE kullanici_id > 1000000 AND durum = 'bitirildi' AND random() < 0.8;

ANALYZE kitap; ANALYZE okuyucu; ANALYZE kullanici_ilgi; ANALYZE okuma_durumu; ANALYZE review;

\echo
\echo '== Veri boyutu'
SELECT (SELECT count(*) FROM okuyucu        WHERE kullanici_id > 1000000) AS okur,
       (SELECT count(*) FROM kitap          WHERE kitap_id     > 1000000) AS kitap,
       (SELECT count(*) FROM okuma_durumu   WHERE kullanici_id > 1000000) AS okuma_durumu,
       (SELECT count(*) FROM review         WHERE kullanici_id > 1000000) AS review,
       (SELECT count(*) FROM review         WHERE kullanici_id > 1000000 AND puan >= 4) AS begenilen,
       (SELECT count(*) FROM kullanici_ilgi WHERE kullanici_id > 1000000) AS ilgi
\gx

-- ---------------------------------------------------------------------------
-- MV yenileme maliyeti (bütün okurlar için view'ı bir kez hesaplar)
-- ---------------------------------------------------------------------------
\echo '== MV yenileme (REFRESH MATERIALIZED VIEW CONCURRENTLY)'
SELECT sure_ms AS yenileme_ms FROM fn_oneri_mv_yenile();
SELECT count(*) AS mv_satir, count(DISTINCT kullanici_id) AS onerisi_olan_okur FROM oneri_mv;
ANALYZE oneri_mv;

-- En çok kitap beğenen okur: view için en pahalı durum.
SELECT kullanici_id AS en_aktif FROM review WHERE kullanici_id > 1000000 AND puan >= 4
 GROUP BY kullanici_id ORDER BY count(*) DESC, kullanici_id LIMIT 1 \gset

\echo '== Önerilerim sorgusu (ilk 20) – oneri_view, en aktif okur:' :en_aktif
EXPLAIN (ANALYZE, BUFFERS, COSTS OFF, SUMMARY ON)
SELECT kitap_id, skor FROM oneri_view WHERE kullanici_id = :en_aktif
 ORDER BY skor DESC, oneren_okur_sayisi DESC, kitap_id LIMIT 20;

\echo '== Önerilerim sorgusu (ilk 20) – oneri_mv, en aktif okur:' :en_aktif
EXPLAIN (ANALYZE, BUFFERS, COSTS OFF, SUMMARY ON)
SELECT kitap_id, skor FROM oneri_mv WHERE kullanici_id = :en_aktif ORDER BY sira LIMIT 20;

-- ---------------------------------------------------------------------------
-- 100 rastgele okur için ortalama / en kötü süre
-- ---------------------------------------------------------------------------
\echo '== 100 rastgele okur: Önerilerim sorgusu (ilk 20)'
CREATE TEMP TABLE olcum (kaynak text, ms numeric);
DO $$
DECLARE
    u int;
    t timestamptz;
BEGIN
    FOR u IN SELECT kullanici_id FROM okuyucu WHERE kullanici_id > 1000000 ORDER BY random() LIMIT 100 LOOP
        t := clock_timestamp();
        PERFORM 1 FROM (SELECT kitap_id FROM oneri_view WHERE kullanici_id = u
                         ORDER BY skor DESC, oneren_okur_sayisi DESC, kitap_id LIMIT 20) x;
        INSERT INTO olcum VALUES ('oneri_view', extract(epoch FROM clock_timestamp() - t) * 1000);

        t := clock_timestamp();
        PERFORM 1 FROM (SELECT kitap_id FROM oneri_mv WHERE kullanici_id = u ORDER BY sira LIMIT 20) x;
        INSERT INTO olcum VALUES ('oneri_mv', extract(epoch FROM clock_timestamp() - t) * 1000);
    END LOOP;
END $$;

SELECT kaynak,
       round(avg(ms), 2)                                          AS ort_ms,
       round(percentile_cont(0.5)  WITHIN GROUP (ORDER BY ms)::numeric, 2) AS p50_ms,
       round(percentile_cont(0.95) WITHIN GROUP (ORDER BY ms)::numeric, 2) AS p95_ms,
       round(max(ms), 2)                                          AS max_ms
  FROM olcum GROUP BY kaynak ORDER BY kaynak DESC;

\echo '== Disk boyutu'
SELECT pg_size_pretty(pg_total_relation_size('oneri_mv')) AS oneri_mv_toplam,
       pg_size_pretty(pg_relation_size('oneri_mv'))       AS oneri_mv_tablo;

ROLLBACK;
