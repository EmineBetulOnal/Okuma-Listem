-- #8 İndeks analizi: her indeks için indeksli / indekssiz EXPLAIN ANALYZE karşılaştırması.
--
-- Çalıştırma (migration'lar + seed yüklendikten sonra, depo kökünden):
--   docker compose -f deploy/docker-compose.yml exec -T postgres \
--       psql -U okuma -d okuma_listem -v ON_ERROR_STOP=1 < db/analysis/8-indeksler.sql
--
-- Yöntem ("indekssiz" = yalnızca o satırın indeksi kaldırılmış; diğer indeksler yerinde):
--   * Her sorgu önce 2 kez ısınma için çalıştırılır, sonra 5 kez ölçülür; medyan süre raporlanır.
--   * "İndekssiz" ölçümde indeks bir alt-transaction içinde DROP edilir, ölçülür ve geri alınır.
--     (DROP INDEX transactional'dır; betik sonunda hiçbir şey değişmemiş olur.)
--   * Ayrıntılı planlar (EXPLAIN ANALYZE, BUFFERS) en sonda, rapor için ayrıca yazdırılır.
-- Sonuçlar ve yorum: db/analysis/8-indeksler.md

\set QUIET on
\pset pager off
\pset footer off

-- Görünürlük haritası ve istatistikler güncel olsun (index-only scan, doğru satır tahminleri).
-- VACUUM transaction içinde çalışamadığı için BEGIN'den önce.
VACUUM (ANALYZE) okuma_durumu, review, review_begeni, kitap, kitap_tur;

BEGIN;

-- Parametreler: en popüler kitap, orta popülerlikte bir kitap, demo okur ("okur"), bir tür.
SELECT (SELECT kitap_id FROM okuma_durumu GROUP BY kitap_id ORDER BY count(*) DESC LIMIT 1)     AS populer_kitap,
       (SELECT kitap_id FROM okuma_durumu GROUP BY kitap_id ORDER BY count(*) DESC OFFSET 500 LIMIT 1) AS orta_kitap,
       (SELECT kullanici_id FROM kullanici WHERE kullanici_adi = 'okur')                         AS okur,
       (SELECT tur_id FROM tur WHERE ad = 'Bilim Kurgu')                                         AS tur
\gset

-- Bir sorgunun planını ve süresini ölçer. sure: medyan Execution Time (ms); plan: kullanılan düğümler.
CREATE FUNCTION pg_temp.olc(sorgu text, OUT sure numeric, OUT plan text, OUT bellek_okuma bigint)
LANGUAGE plpgsql AS $$
DECLARE
    j jsonb;
    sureler numeric[] := '{}';
BEGIN
    FOR i IN 1..7 LOOP
        EXECUTE 'EXPLAIN (ANALYZE, BUFFERS, FORMAT JSON) ' || sorgu INTO j;
        IF i > 2 THEN
            sureler := sureler || (j -> 0 ->> 'Execution Time')::numeric;
        END IF;
    END LOOP;
    SELECT percentile_cont(0.5) WITHIN GROUP (ORDER BY s) INTO sure FROM unnest(sureler) s;
    sure := round(sure, 3);

    -- Taranan tablolar/indeksler: "Seq Scan okuma_durumu", "Index Only Scan ix_…" gibi.
    SELECT string_agg(DISTINCT d ->> 'Node Type' || ' ' || coalesce(d ->> 'Index Name', d ->> 'Relation Name'), ', ')
      INTO plan
      FROM jsonb_path_query(j -> 0 -> 'Plan', '$.**') d
     WHERE jsonb_typeof(d) = 'object' AND d ? 'Node Type' AND (d ? 'Relation Name' OR d ? 'Index Name');

    -- Okunan sayfa sayısı (paylaşılan önbellek + disk), son ölçümden.
    bellek_okuma := (j -> 0 -> 'Plan' ->> 'Shared Hit Blocks')::bigint + (j -> 0 -> 'Plan' ->> 'Shared Read Blocks')::bigint;
END $$;

CREATE TEMP TABLE sonuc (
    no int, indeks text, senaryo text,
    olmadan_ms numeric, olmadan_plan text, olmadan_sayfa bigint,
    ile_ms numeric, ile_plan text, ile_sayfa bigint
) ON COMMIT DROP;

-- Bir senaryoyu indeksli ve (indeks(ler) geçici olarak kaldırılmış) indekssiz ölçer.
CREATE FUNCTION pg_temp.karsilastir(no int, indeks text, senaryo text, sorgu text, kaldir text[] DEFAULT NULL)
RETURNS void LANGUAGE plpgsql AS $$
DECLARE
    ile record;
    olmadan record;
    ix text;
BEGIN
    ile := pg_temp.olc(sorgu);
    BEGIN
        FOREACH ix IN ARRAY coalesce(kaldir, ARRAY[indeks]) LOOP
            EXECUTE format('DROP INDEX %I', ix);
        END LOOP;
        olmadan := pg_temp.olc(sorgu);
        RAISE EXCEPTION USING ERRCODE = 'P0001', MESSAGE = 'geri al';   -- DROP INDEX'i geri alır
    EXCEPTION WHEN raise_exception THEN
        NULL;
    END;
    INSERT INTO sonuc VALUES (no, indeks, senaryo, olmadan.sure, olmadan.plan, olmadan.bellek_okuma,
                              ile.sure, ile.plan, ile.bellek_okuma);
END $$;

-- ---------------------------------------------------------------------------
-- 1. okuma_durumu (kullanici_id, durum)
-- ---------------------------------------------------------------------------
SELECT pg_temp.karsilastir(1, 'ix_okuma_durumu_kullanici_durum', 'Kütüphanem: okurun "bitirildi" rafı',
    format($q$SELECT od.kitap_id, k.baslik, od.bitis_tarihi FROM okuma_durumu od JOIN kitap k USING (kitap_id)
               WHERE od.kullanici_id = %s AND od.durum = 'bitirildi' ORDER BY od.guncelleme_tarihi DESC$q$, :okur));
SELECT pg_temp.karsilastir(1, 'ix_okuma_durumu_kullanici_durum', 'Tüm okurların raf özeti (durum başına sayı)',
    $q$SELECT kullanici_id, durum, count(*) FROM okuma_durumu GROUP BY kullanici_id, durum$q$);

-- ---------------------------------------------------------------------------
-- 2. okuma_durumu (kitap_id, durum)
-- ---------------------------------------------------------------------------
SELECT pg_temp.karsilastir(2, 'ix_okuma_durumu_kitap_durum', 'Kitap Detayı: şu an okuyan sayısı (popüler kitap)',
    format($q$SELECT count(*) FROM okuma_durumu od JOIN okuyucu o USING (kullanici_id)
               WHERE od.kitap_id = %s AND od.durum = 'okunuyor' AND NOT o.profil_gizli$q$, :populer_kitap));
SELECT pg_temp.karsilastir(2, 'ix_okuma_durumu_kitap_durum', 'Kitap Detayı: raf sayıları (orta kitap)',
    format($q$SELECT durum, count(*) FROM okuma_durumu WHERE kitap_id = %s GROUP BY durum$q$, :orta_kitap));
SELECT pg_temp.karsilastir(2, 'ix_okuma_durumu_kitap_durum', 'Kitap Ara: bir sayfadaki 20 kitabın okur sayısı',
    $q$SELECT k.kitap_id, (SELECT count(*) FROM okuma_durumu od WHERE od.kitap_id = k.kitap_id)
         FROM kitap k ORDER BY k.kitap_id LIMIT 20$q$);

-- ---------------------------------------------------------------------------
-- 3. okuma_durumu (durum, guncelleme_tarihi)
-- ---------------------------------------------------------------------------
SELECT pg_temp.karsilastir(3, 'ix_okuma_durumu_durum_tarih', 'Son 30 günde en çok bitirilen 10 kitap',
    $q$SELECT kitap_id, count(*) FROM okuma_durumu
        WHERE durum = 'bitirildi' AND guncelleme_tarihi >= now() - interval '30 days'
        GROUP BY kitap_id ORDER BY count(*) DESC LIMIT 10$q$);
SELECT pg_temp.karsilastir(3, 'ix_okuma_durumu_durum_tarih', 'Son 7 günde yarım bırakılanlar (DNF)',
    $q$SELECT kullanici_id, kitap_id, guncelleme_tarihi FROM okuma_durumu
        WHERE durum = 'DNF' AND guncelleme_tarihi >= now() - interval '7 days'
        ORDER BY guncelleme_tarihi DESC$q$);

-- ---------------------------------------------------------------------------
-- 4. review (kitap_id, puan)
-- ---------------------------------------------------------------------------
SELECT pg_temp.karsilastir(4, 'ix_review_kitap_puan', 'Kitap Detayı: puan dağılımı (popüler kitap) — ix_review_kitap varken',
    format($q$SELECT puan, count(*) FROM review WHERE kitap_id = %s GROUP BY puan$q$, :populer_kitap));
SELECT pg_temp.karsilastir(4, 'ix_review_kitap_puan', 'Kitap Detayı: puan dağılımı (popüler kitap) — review''da hiç kitap indeksi yokken',
    format($q$SELECT puan, count(*) FROM review WHERE kitap_id = %s GROUP BY puan$q$, :populer_kitap),
    ARRAY['ix_review_kitap_puan', 'ix_review_kitap', 'ix_review_begenilen']);
SELECT pg_temp.karsilastir(4, 'ix_review_kitap_puan', 'En az 4,5 ortalamalı ve 10+ review''lı kitaplar',
    $q$SELECT kitap_id, round(avg(puan), 2) FROM review GROUP BY kitap_id
        HAVING count(*) >= 10 AND avg(puan) >= 4.5$q$);

-- ---------------------------------------------------------------------------
-- 5. kitap (baslik)
-- ---------------------------------------------------------------------------
SELECT pg_temp.karsilastir(5, 'ix_kitap_baslik', 'Tam başlık araması (yönetici: aynı kitap var mı?)',
    $q$SELECT kitap_id FROM kitap WHERE baslik = 'Sonsuz Bahçe'$q$);
SELECT pg_temp.karsilastir(5, 'ix_kitap_baslik', 'Alfabetik katalog, 51. sayfa (20''şer)',
    $q$SELECT kitap_id, baslik FROM kitap ORDER BY baslik, kitap_id LIMIT 20 OFFSET 1000$q$);
SELECT pg_temp.karsilastir(5, 'ix_kitap_baslik', 'İçerik araması ILIKE ''%bahçe%'' (B-tree kullanılamaz)',
    $q$SELECT kitap_id FROM kitap WHERE baslik ILIKE '%bahçe%'$q$);

-- ---------------------------------------------------------------------------
-- 6. kitap_tur (tur_id)
-- ---------------------------------------------------------------------------
SELECT pg_temp.karsilastir(6, 'ix_kitap_tur_tur', 'Kitap Ara: bir türün en yüksek puanlı 20 kitabı',
    format($q$SELECT k.kitap_id, k.baslik, k.ortalama_puan FROM kitap_tur kt JOIN kitap k USING (kitap_id)
               WHERE kt.tur_id = %s ORDER BY k.ortalama_puan DESC NULLS LAST LIMIT 20$q$, :tur));
SELECT pg_temp.karsilastir(6, 'ix_kitap_tur_tur', 'Kitabı olmayan bir tür silinirken RESTRICT denetimi',
    $q$SELECT EXISTS (SELECT 1 FROM kitap_tur WHERE tur_id = 0)$q$);

-- ---------------------------------------------------------------------------
-- 7. Ek: review_begeni (review_id) — rapordaki listede yok, uçtan uca denemede bulundu
-- ---------------------------------------------------------------------------
SELECT pg_temp.karsilastir(7, 'ix_review_begeni_review', 'Kitap Detayı: popüler kitabın en çok beğenilen 3 review''u',
    format($q$SELECT r.review_id, (SELECT count(*) FROM review_begeni b WHERE b.review_id = r.review_id) AS begeni
               FROM review r WHERE r.kitap_id = %s AND r.metin IS NOT NULL ORDER BY begeni DESC LIMIT 3$q$, :populer_kitap));

-- ---------------------------------------------------------------------------
-- Özet tablo
-- ---------------------------------------------------------------------------
\echo
\echo '=== İndeksli / indekssiz karşılaştırma (medyan, ms) ==='
SELECT no AS "#", indeks, senaryo,
       olmadan_ms AS "indekssiz ms", ile_ms AS "indeksli ms",
       CASE WHEN ile_ms > 0 THEN round(olmadan_ms / ile_ms, 1) END AS "kat",
       olmadan_sayfa AS "indekssiz sayfa", ile_sayfa AS "indeksli sayfa",
       olmadan_plan AS "indekssiz plan", ile_plan AS "indeksli plan"
  FROM sonuc ORDER BY no, senaryo;

\echo
\echo '=== İndeks boyutları ==='
SELECT c.relname AS indeks, t.relname AS tablo, pg_size_pretty(pg_relation_size(c.oid)) AS boyut
  FROM pg_index i JOIN pg_class c ON c.oid = i.indexrelid JOIN pg_class t ON t.oid = i.indrelid
 WHERE c.relname IN ('ix_okuma_durumu_kullanici_durum', 'ix_okuma_durumu_kitap_durum', 'ix_okuma_durumu_durum_tarih',
                     'ix_review_kitap_puan', 'ix_kitap_baslik', 'ix_kitap_tur_tur', 'ix_review_begeni_review')
 ORDER BY t.relname, c.relname;

-- ---------------------------------------------------------------------------
-- Rapor için örnek ayrıntılı plan: "şu an okuyanlar", indeksli ve indekssiz
-- ---------------------------------------------------------------------------
\echo
\echo '=== Ayrıntılı plan: şu an okuyanlar (indeksli) ==='
EXPLAIN (ANALYZE, BUFFERS, COSTS OFF)
SELECT count(*) FROM okuma_durumu od JOIN okuyucu o USING (kullanici_id)
 WHERE od.kitap_id = :populer_kitap AND od.durum = 'okunuyor' AND NOT o.profil_gizli;

SAVEPOINT plan;
DROP INDEX ix_okuma_durumu_kitap_durum;
\echo '=== Ayrıntılı plan: şu an okuyanlar (indekssiz) ==='
EXPLAIN (ANALYZE, BUFFERS, COSTS OFF)
SELECT count(*) FROM okuma_durumu od JOIN okuyucu o USING (kullanici_id)
 WHERE od.kitap_id = :populer_kitap AND od.durum = 'okunuyor' AND NOT o.profil_gizli;
ROLLBACK TO SAVEPOINT plan;

ROLLBACK;
