-- #11 Okuma şeması: kısıt ve trigger testleri
--
-- Çalıştırma (migration'lar uygulandıktan sonra):
--   docker compose -f deploy/docker-compose.yml exec -T postgres \
--       psql -U okuma -d okuma_listem -v ON_ERROR_STOP=1 < db/tests/11-okuma-semasi.sql
--
-- Her şey tek transaction'da çalışır ve sonda ROLLBACK edilir; veritabanında iz bırakmaz.
-- Beklenen çıktı: yalnızca "OK ..." NOTICE'ları. Herhangi bir test tutmazsa betik hata verip durur.
--
-- NOT: kitap tablosunun sütunları #6'da kesinleşecek. Aşağıdaki kitap INSERT'leri
-- (yalnızca kitap_id + baslik) #6 merge olunca gerekirse güncellenmeli.

\set QUIET on
-- Sorgu sonuçları gizlenir; test sonuçları NOTICE olarak (stderr) görünür.
\o /dev/null
BEGIN;

-- ---------------------------------------------------------------------------
-- Test verisi: 2 okuyucu, 2 kitap
-- ---------------------------------------------------------------------------
INSERT INTO kullanici (kullanici_id, kullanici_adi, eposta, sifre_hash) VALUES
    (900001, 'test_okur1', 'okur1@test.local', 'x'),
    (900002, 'test_okur2', 'okur2@test.local', 'x');
INSERT INTO okuyucu (kullanici_id) VALUES (900001), (900002);

INSERT INTO kitap (kitap_id, baslik) VALUES
    (900001, 'Test Kitabı 1'),
    (900002, 'Test Kitabı 2');

-- Beklenen hatayı yakalayan küçük yardımcı: sql çalıştırılır, beklenen SQLSTATE gelirse OK.
CREATE FUNCTION pg_temp.hata_bekle(ad text, sql text, beklenen text) RETURNS void
LANGUAGE plpgsql AS $$
BEGIN
    BEGIN
        EXECUTE sql;
    EXCEPTION WHEN OTHERS THEN
        IF SQLSTATE = beklenen THEN
            RAISE NOTICE 'OK  %', ad;
            RETURN;
        END IF;
        RAISE EXCEPTION 'HATA  %: beklenen %, gelen % (%)', ad, beklenen, SQLSTATE, SQLERRM;
    END;
    RAISE EXCEPTION 'HATA  %: hata bekleniyordu ama deyim başarılı oldu', ad;
END $$;

-- SQLSTATE: 23514 check_violation · 23505 unique_violation · 23503 foreign_key_violation
--           23502 not_null_violation · 42501 insufficient_privilege

-- ---------------------------------------------------------------------------
-- Okuma_Durumu
-- ---------------------------------------------------------------------------
INSERT INTO okuma_durumu (kullanici_id, kitap_id, durum) VALUES (900001, 900001, 'okunuyor');

SELECT pg_temp.hata_bekle('okuma_durumu: geçersiz durum',
    $q$INSERT INTO okuma_durumu (kullanici_id, kitap_id, durum) VALUES (900001, 900002, 'okundu')$q$, '23514');
SELECT pg_temp.hata_bekle('okuma_durumu: aynı kitap iki kez rafta',
    $q$INSERT INTO okuma_durumu (kullanici_id, kitap_id, durum) VALUES (900001, 900001, 'TBR')$q$, '23505');
SELECT pg_temp.hata_bekle('okuma_durumu: bitiş başlamadan önce',
    $q$UPDATE okuma_durumu SET durum = 'bitirildi', baslama_tarihi = '2026-05-10', bitis_tarihi = '2026-05-01'
       WHERE kullanici_id = 900001 AND kitap_id = 900001$q$, '23514');
SELECT pg_temp.hata_bekle('okuma_durumu: okunurken bitiş tarihi',
    $q$UPDATE okuma_durumu SET bitis_tarihi = '2026-05-01'
       WHERE kullanici_id = 900001 AND kitap_id = 900001$q$, '23514');
SELECT pg_temp.hata_bekle('okuma_durumu: olmayan kitap',
    $q$INSERT INTO okuma_durumu (kullanici_id, kitap_id, durum) VALUES (900001, -1, 'TBR')$q$, '23503');
SELECT pg_temp.hata_bekle('okuma_durumu: guncelleme_tarihi NULL olamaz',
    $q$INSERT INTO okuma_durumu (kullanici_id, kitap_id, durum, guncelleme_tarihi) VALUES (900001, 900002, 'TBR', NULL)$q$, '23502');

-- guncelleme_tarihi trigger'ı: elle verilen (eski) değer UPDATE'te yok sayılır, now() olur.
UPDATE okuma_durumu SET eklenme_tarihi = '2000-01-01', guncelleme_tarihi = '2000-01-01'
 WHERE kullanici_id = 900001 AND kitap_id = 900001;
DO $$ BEGIN
    ASSERT (SELECT guncelleme_tarihi FROM okuma_durumu WHERE kullanici_id = 900001 AND kitap_id = 900001) = now(),
           'guncelleme_tarihi trigger ile now() olmalı';
    RAISE NOTICE 'OK  okuma_durumu: guncelleme_tarihi trigger ile tazeleniyor';
END $$;

-- ---------------------------------------------------------------------------
-- Review + Kitap.ortalama_puan trigger'ı
-- ---------------------------------------------------------------------------
SELECT pg_temp.hata_bekle('review: puan 0',
    $q$INSERT INTO review (kullanici_id, kitap_id, puan) VALUES (900001, 900001, 0)$q$, '23514');
SELECT pg_temp.hata_bekle('review: puan 6',
    $q$INSERT INTO review (kullanici_id, kitap_id, puan) VALUES (900001, 900001, 6)$q$, '23514');
SELECT pg_temp.hata_bekle('review: puan zorunlu',
    $q$INSERT INTO review (kullanici_id, kitap_id, metin) VALUES (900001, 900001, 'puansız')$q$, '23502');

DO $$ BEGIN
    ASSERT (SELECT ortalama_puan FROM kitap WHERE kitap_id = 900001) IS NULL, 'review yokken NULL olmalı';
    RAISE NOTICE 'OK  ortalama_puan: review yokken NULL';
END $$;

INSERT INTO review (review_id, kullanici_id, kitap_id, puan) VALUES (900001, 900001, 900001, 4);
INSERT INTO review (review_id, kullanici_id, kitap_id, puan) VALUES (900002, 900002, 900001, 5);

SELECT pg_temp.hata_bekle('review: aynı okuyucu aynı kitaba ikinci review',
    $q$INSERT INTO review (kullanici_id, kitap_id, puan) VALUES (900001, 900001, 3)$q$, '23505');

DO $$ BEGIN
    ASSERT (SELECT ortalama_puan FROM kitap WHERE kitap_id = 900001) = 4.50, 'insert sonrası 4.50 olmalı';
    RAISE NOTICE 'OK  ortalama_puan: insert (4, 5) -> 4.50';
END $$;

UPDATE review SET puan = 3 WHERE review_id = 900001;
DO $$ BEGIN
    ASSERT (SELECT ortalama_puan FROM kitap WHERE kitap_id = 900001) = 4.00, 'update sonrası 4.00 olmalı';
    RAISE NOTICE 'OK  ortalama_puan: update (3, 5) -> 4.00';
END $$;

-- Review başka kitaba taşınırsa iki kitap da yenilenir.
UPDATE review SET kitap_id = 900002 WHERE review_id = 900001;
DO $$ BEGIN
    ASSERT (SELECT ortalama_puan FROM kitap WHERE kitap_id = 900001) = 5.00, 'eski kitap 5.00 olmalı';
    ASSERT (SELECT ortalama_puan FROM kitap WHERE kitap_id = 900002) = 3.00, 'yeni kitap 3.00 olmalı';
    RAISE NOTICE 'OK  ortalama_puan: kitap değişince iki kitap da yenileniyor';
END $$;

DELETE FROM review WHERE review_id = 900001;
DO $$ BEGIN
    ASSERT (SELECT ortalama_puan FROM kitap WHERE kitap_id = 900002) IS NULL, 'son review silinince NULL olmalı';
    RAISE NOTICE 'OK  ortalama_puan: son review silinince NULL';
END $$;

-- ---------------------------------------------------------------------------
-- FK kuralları
-- ---------------------------------------------------------------------------
SELECT pg_temp.hata_bekle('kitap: review''u varken silinemez (RESTRICT)',
    $q$DELETE FROM kitap WHERE kitap_id = 900001$q$, '23503');
SELECT pg_temp.hata_bekle('kitap: rafta varken silinemez (RESTRICT)',
    $q$DELETE FROM review WHERE kitap_id = 900001; DELETE FROM kitap WHERE kitap_id = 900001$q$, '23503');

-- ---------------------------------------------------------------------------
-- Review_Begeni
-- ---------------------------------------------------------------------------
INSERT INTO review_begeni (kullanici_id, review_id) VALUES (900001, 900002);
SELECT pg_temp.hata_bekle('review_begeni: aynı review iki kez beğenilemez',
    $q$INSERT INTO review_begeni (kullanici_id, review_id) VALUES (900001, 900002)$q$, '23505');

-- ---------------------------------------------------------------------------
-- Okuma_Listesi / Liste_Kitap
-- ---------------------------------------------------------------------------
INSERT INTO okuma_listesi (liste_id, kullanici_id, ad) VALUES (900001, 900001, 'Yaz Okumaları');

SELECT pg_temp.hata_bekle('okuma_listesi: aynı ad (büyük/küçük harf duyarsız)',
    $q$INSERT INTO okuma_listesi (kullanici_id, ad) VALUES (900001, 'yaz okumaları')$q$, '23505');
SELECT pg_temp.hata_bekle('okuma_listesi: boş ad',
    $q$INSERT INTO okuma_listesi (kullanici_id, ad) VALUES (900001, '   ')$q$, '23514');

INSERT INTO liste_kitap (liste_id, kitap_id, sira) VALUES (900001, 900001, 1), (900001, 900002, 2);

SELECT pg_temp.hata_bekle('liste_kitap: aynı kitap iki kez',
    $q$INSERT INTO liste_kitap (liste_id, kitap_id, sira) VALUES (900001, 900001, 3)$q$, '23505');
SELECT pg_temp.hata_bekle('liste_kitap: aynı sıra iki kez',
    $q$UPDATE liste_kitap SET sira = 1 WHERE liste_id = 900001 AND kitap_id = 900002$q$, '23505');
SELECT pg_temp.hata_bekle('liste_kitap: sıra 0',
    $q$UPDATE liste_kitap SET sira = 0 WHERE liste_id = 900001 AND kitap_id = 900002$q$, '23514');

-- Toplu kaydırma (DEFERRABLE UNIQUE sayesinde ara durumda çakışma hata vermez).
UPDATE liste_kitap SET sira = sira + 1 WHERE liste_id = 900001;
-- Yer değiştirme: kısıt COMMIT'e ertelenir.
SET CONSTRAINTS uq_liste_kitap_sira DEFERRED;
UPDATE liste_kitap SET sira = 3 WHERE liste_id = 900001 AND kitap_id = 900001;
UPDATE liste_kitap SET sira = 2 WHERE liste_id = 900001 AND kitap_id = 900002;
SET CONSTRAINTS uq_liste_kitap_sira IMMEDIATE;
DO $$ BEGIN
    ASSERT (SELECT sira FROM liste_kitap WHERE liste_id = 900001 AND kitap_id = 900002) = 2, 'sıra 2 olmalı';
    RAISE NOTICE 'OK  liste_kitap: sira kaydırma ve yer değiştirme çalışıyor';
END $$;

-- ---------------------------------------------------------------------------
-- Silme kuralları (CASCADE)
-- ---------------------------------------------------------------------------
-- Okuyucu silinince rafı, review'ları, beğenileri ve listeleri gider; ortalama yenilenir.
DELETE FROM kullanici WHERE kullanici_id = 900002;
DO $$ BEGIN
    ASSERT NOT EXISTS (SELECT 1 FROM review WHERE kullanici_id = 900002), 'review silinmeli';
    ASSERT NOT EXISTS (SELECT 1 FROM review_begeni WHERE review_id = 900002), 'beğeni silinmeli';
    ASSERT (SELECT ortalama_puan FROM kitap WHERE kitap_id = 900001) IS NULL, 'ortalama NULL olmalı';
    RAISE NOTICE 'OK  okuyucu silinince review, beğeni CASCADE; ortalama yenileniyor';
END $$;

DELETE FROM kullanici WHERE kullanici_id = 900001;
DO $$ BEGIN
    ASSERT NOT EXISTS (SELECT 1 FROM okuma_durumu  WHERE kullanici_id = 900001), 'raf silinmeli';
    ASSERT NOT EXISTS (SELECT 1 FROM okuma_listesi WHERE kullanici_id = 900001), 'liste silinmeli';
    ASSERT NOT EXISTS (SELECT 1 FROM liste_kitap   WHERE liste_id = 900001),     'liste içeriği silinmeli';
    RAISE NOTICE 'OK  okuyucu silinince raf, liste, liste_kitap CASCADE';
END $$;

-- Liste_Kitap → Kitap CASCADE: listede olan kitap silinebilir.
INSERT INTO kullanici (kullanici_id, kullanici_adi, eposta, sifre_hash) VALUES (900003, 'test_okur3', 'okur3@test.local', 'x');
INSERT INTO okuyucu (kullanici_id) VALUES (900003);
INSERT INTO okuma_listesi (liste_id, kullanici_id, ad) VALUES (900002, 900003, 'Liste');
INSERT INTO liste_kitap (liste_id, kitap_id, sira) VALUES (900002, 900002, 1);
DELETE FROM kitap WHERE kitap_id = 900002;
DO $$ BEGIN
    ASSERT NOT EXISTS (SELECT 1 FROM liste_kitap WHERE kitap_id = 900002), 'liste satırı silinmeli';
    RAISE NOTICE 'OK  kitap silinince listeden düşüyor (CASCADE)';
END $$;

-- ---------------------------------------------------------------------------
-- Yetkiler (rol_okuyucu)
-- ---------------------------------------------------------------------------
INSERT INTO review (review_id, kullanici_id, kitap_id, puan) VALUES (900003, 900003, 900001, 2);

SET LOCAL ROLE rol_okuyucu;

-- Okuyucu review yazabilir; ortalama, kitap tablosunda yazma yetkisi olmadığı halde
-- SECURITY DEFINER trigger sayesinde güncellenir.
UPDATE review SET puan = 4 WHERE review_id = 900003;
DO $$ BEGIN
    ASSERT (SELECT ortalama_puan FROM kitap WHERE kitap_id = 900001) = 4.00, 'okuyucu güncellemesi ortalamaya yansımalı';
    RAISE NOTICE 'OK  rol_okuyucu: review güncellemesi ortalamayı yeniliyor';
END $$;

SELECT pg_temp.hata_bekle('rol_okuyucu: review sahibini değiştiremez',
    $q$UPDATE review SET kullanici_id = 1 WHERE review_id = 900003$q$, '42501');
SELECT pg_temp.hata_bekle('rol_okuyucu: ortalama_puan elle güncellenemez',
    $q$UPDATE kitap SET ortalama_puan = 5 WHERE kitap_id = 900001$q$, '42501');
SELECT pg_temp.hata_bekle('rol_okuyucu: yardımcı fonksiyonu doğrudan çağıramaz',
    $q$SELECT fn_kitap_puan_yenile(900001)$q$, '42501');

RESET ROLE;

\o
\echo 'Tüm #11 testleri geçti.'
ROLLBACK;
