-- #14 Oneri_View ve Oneri_MV karşılaştırması, seed verisi yüklü veritabanında (son rapor, Bölüm 5.9 S5).
--
-- 14-oneri.sql geliştirme sırasında, seed verisi yokken kendi verisini üretiyordu. Bu betik ise
-- mevcut veritabanını (db/seed) kullanır ve hiçbir şeyi değiştirmez; yalnızca MV'yi yeniler.
--
-- Çalıştırma (repo kökünde, seed yüklendikten sonra):
--   docker compose -f deploy/docker-compose.yml exec -T postgres \
--       psql -U okuma -d okuma_listem < db/analysis/14-oneri-seed.sql
-- Sonuçlar: db/analysis/14-oneri.md
--
\set QUIET on
\pset pager off
\pset footer off
SELECT kullanici_id AS okur FROM kullanici WHERE kullanici_adi = 'okur' \gset
\echo == demo okur: rafi, begendigi
SELECT (SELECT count(*) FROM okuma_durumu WHERE kullanici_id = :okur) raf,
       (SELECT count(*) FROM review WHERE kullanici_id = :okur AND puan >= 4) begendigi,
       (SELECT count(*) FROM kullanici_ilgi WHERE kullanici_id = :okur) ilgi;
EXPLAIN (ANALYZE, BUFFERS, COSTS OFF)
SELECT kitap_id, skor FROM oneri_view WHERE kullanici_id = :okur ORDER BY skor DESC, oneren_okur_sayisi DESC, kitap_id LIMIT 20;

\echo == 100 rastgele okur, EXPLAIN ANALYZE Execution Time (her okur icin 1 isinma + 1 olcum)
SELECT setseed(0.372) \g /dev/null
CREATE TEMP TABLE olcum (kaynak text, ms numeric);
DO $$
DECLARE u int; j jsonb;
BEGIN
  FOR u IN SELECT kullanici_id FROM okuyucu ORDER BY random() LIMIT 100 LOOP
    FOR i IN 1..2 LOOP
      EXECUTE format('EXPLAIN (ANALYZE, FORMAT JSON) SELECT kitap_id FROM oneri_view WHERE kullanici_id = %s ORDER BY skor DESC, oneren_okur_sayisi DESC, kitap_id LIMIT 20', u) INTO j;
    END LOOP;
    INSERT INTO olcum VALUES ('oneri_view', (j -> 0 ->> 'Execution Time')::numeric);
    FOR i IN 1..2 LOOP
      EXECUTE format('EXPLAIN (ANALYZE, FORMAT JSON) SELECT kitap_id FROM oneri_mv WHERE kullanici_id = %s ORDER BY sira LIMIT 20', u) INTO j;
    END LOOP;
    INSERT INTO olcum VALUES ('oneri_mv', (j -> 0 ->> 'Execution Time')::numeric);
  END LOOP;
END $$;
SELECT kaynak, round(avg(ms), 3) ort, round(percentile_cont(0.5) WITHIN GROUP (ORDER BY ms)::numeric, 3) p50,
       round(percentile_cont(0.95) WITHIN GROUP (ORDER BY ms)::numeric, 3) p95, round(max(ms), 3) maks
  FROM olcum GROUP BY kaynak ORDER BY kaynak DESC;
\echo == en aktif begenen okur
SELECT kullanici_id AS aktif FROM review WHERE puan >= 4 GROUP BY kullanici_id ORDER BY count(*) DESC, kullanici_id LIMIT 1 \gset
SELECT :aktif aktif, (SELECT count(*) FROM review WHERE kullanici_id = :aktif AND puan >= 4) begendigi;
EXPLAIN (ANALYZE, COSTS OFF, SUMMARY ON) SELECT kitap_id FROM oneri_view WHERE kullanici_id = :aktif ORDER BY skor DESC, oneren_okur_sayisi DESC, kitap_id LIMIT 20;

\echo == MV yenileme x3 (sure_ms) ve boyut
SELECT sure_ms FROM fn_oneri_mv_yenile();
SELECT sure_ms FROM fn_oneri_mv_yenile();
SELECT sure_ms FROM fn_oneri_mv_yenile();
SELECT count(*) satir, count(DISTINCT kullanici_id) okur, (SELECT count(*) FROM okuyucu) toplam_okur,
       pg_size_pretty(pg_total_relation_size('oneri_mv')) toplam, pg_size_pretty(pg_relation_size('oneri_mv')) tablo
  FROM oneri_mv;
