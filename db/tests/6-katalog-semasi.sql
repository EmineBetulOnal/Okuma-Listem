-- #6 Katalog şeması: kısıt testleri (negatif testler)
--
-- Çalıştırma (migration'lar uygulandıktan sonra):
--   docker compose -f deploy/docker-compose.yml exec -T postgres \
--       psql -U okuma -d okuma_listem -v ON_ERROR_STOP=1 < db/tests/6-katalog-semasi.sql
--
-- Her şey tek transaction'da çalışır ve sonda ROLLBACK edilir; veritabanında iz bırakmaz.
-- Beklenen çıktı: yalnızca "OK ..." NOTICE'ları. Herhangi bir test tutmazsa betik hata verip durur.

\set QUIET on
\o /dev/null
BEGIN;

-- Beklenen hatayı yakalayan yardımcı: sql çalıştırılır, beklenen SQLSTATE gelirse OK.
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
-- Test verisi
-- ---------------------------------------------------------------------------
INSERT INTO yayinevi (yayinevi_id, ad) VALUES (900001, 'Test Yayınları'), (900002, 'Boş Yayınevi');
INSERT INTO yazar (yazar_id, ad_soyad) VALUES (900001, 'Test Yazar'), (900002, 'Kitapsız Yazar');
INSERT INTO tur (tur_id, ad) VALUES (900001, 'Test Türü'), (900002, 'Kullanılmayan Tür');
INSERT INTO kitap (kitap_id, baslik, isbn, yayinevi_id) VALUES
    (900001, 'Test Kitabı 1', '9786050000001', 900001),
    (900002, 'Test Kitabı 2', NULL,            900001);
INSERT INTO kitap_yazar (kitap_id, yazar_id) VALUES (900001, 900001);
INSERT INTO kitap_tur   (kitap_id, tur_id)   VALUES (900001, 900001);

INSERT INTO kullanici (kullanici_id, kullanici_adi, eposta, sifre_hash) VALUES (900001, 'test_katalog', 'k@test.local', 'x');
INSERT INTO okuyucu (kullanici_id) VALUES (900001);
INSERT INTO kullanici_ilgi (kullanici_id, tur_id) VALUES (900001, 900002);

-- ---------------------------------------------------------------------------
-- NOT NULL
-- ---------------------------------------------------------------------------
SELECT pg_temp.hata_bekle('kitap: baslik zorunlu',
    $q$INSERT INTO kitap (isbn) VALUES ('9786050000002')$q$, '23502');
SELECT pg_temp.hata_bekle('yazar: ad_soyad zorunlu',
    $q$INSERT INTO yazar (ulke) VALUES ('TR')$q$, '23502');
SELECT pg_temp.hata_bekle('yayinevi: ad zorunlu',
    $q$INSERT INTO yayinevi (sehir) VALUES ('Ankara')$q$, '23502');
SELECT pg_temp.hata_bekle('tur: ad zorunlu',
    $q$INSERT INTO tur (aciklama) VALUES ('adsız')$q$, '23502');
SELECT pg_temp.hata_bekle('kitap_yazar: yazar_id zorunlu',
    $q$INSERT INTO kitap_yazar (kitap_id) VALUES (900002)$q$, '23502');

-- ---------------------------------------------------------------------------
-- UNIQUE
-- ---------------------------------------------------------------------------
SELECT pg_temp.hata_bekle('kitap: aynı ISBN iki kez',
    $q$INSERT INTO kitap (baslik, isbn) VALUES ('Kopya', '9786050000001')$q$, '23505');
SELECT pg_temp.hata_bekle('yayinevi: aynı ad (büyük/küçük harf farklı)',
    -- lower() Türkçe I/ı eşlemesi yapmaz (lower('I') = 'i'); bu yüzden örnekte ı korunur.
    $q$INSERT INTO yayinevi (ad) VALUES ('test YAYıNLARı')$q$, '23505');
SELECT pg_temp.hata_bekle('tur: aynı ad (büyük/küçük harf farklı)',
    $q$INSERT INTO tur (ad) VALUES ('test türü')$q$, '23505');
SELECT pg_temp.hata_bekle('kitap_yazar: aynı yazar aynı kitaba iki kez',
    $q$INSERT INTO kitap_yazar (kitap_id, yazar_id) VALUES (900001, 900001)$q$, '23505');
SELECT pg_temp.hata_bekle('kitap_tur: aynı tür aynı kitaba iki kez',
    $q$INSERT INTO kitap_tur (kitap_id, tur_id) VALUES (900001, 900001)$q$, '23505');

-- ISBN'siz birden çok kitap olabilir (UNIQUE, NULL'ları eşit saymaz).
INSERT INTO kitap (kitap_id, baslik) VALUES (900003, 'ISBN''siz 2');
DO $$ BEGIN
    ASSERT (SELECT count(*) FROM kitap WHERE isbn IS NULL AND kitap_id >= 900000) = 2, 'ISBN''siz iki kitap olmalı';
    RAISE NOTICE 'OK  kitap: ISBN''siz birden çok kitap eklenebiliyor';
END $$;

-- ---------------------------------------------------------------------------
-- CHECK
-- ---------------------------------------------------------------------------
SELECT pg_temp.hata_bekle('kitap: boş başlık',
    $q$INSERT INTO kitap (baslik) VALUES ('   ')$q$, '23514');
SELECT pg_temp.hata_bekle('kitap: geçersiz ISBN (tireli)',
    $q$INSERT INTO kitap (baslik, isbn) VALUES ('X', '975-000-000')$q$, '23514');
SELECT pg_temp.hata_bekle('kitap: sayfa sayısı 0',
    $q$INSERT INTO kitap (baslik, sayfa_sayisi) VALUES ('X', 0)$q$, '23514');
SELECT pg_temp.hata_bekle('kitap: ortalama puan 6',
    $q$UPDATE kitap SET ortalama_puan = 6 WHERE kitap_id = 900001$q$, '23514');
SELECT pg_temp.hata_bekle('yazar: boş ad',
    $q$INSERT INTO yazar (ad_soyad) VALUES ('')$q$, '23514');
SELECT pg_temp.hata_bekle('kitap_yazar: sıra 0',
    $q$INSERT INTO kitap_yazar (kitap_id, yazar_id, sira) VALUES (900002, 900001, 0)$q$, '23514');

-- ---------------------------------------------------------------------------
-- FK: olmayan kayda bağlanma
-- ---------------------------------------------------------------------------
SELECT pg_temp.hata_bekle('kitap: olmayan yayınevi',
    $q$INSERT INTO kitap (baslik, yayinevi_id) VALUES ('X', -1)$q$, '23503');
SELECT pg_temp.hata_bekle('kitap_yazar: olmayan yazar',
    $q$INSERT INTO kitap_yazar (kitap_id, yazar_id) VALUES (900002, -1)$q$, '23503');
SELECT pg_temp.hata_bekle('kitap_tur: olmayan tür',
    $q$INSERT INTO kitap_tur (kitap_id, tur_id) VALUES (900002, -1)$q$, '23503');
SELECT pg_temp.hata_bekle('kullanici_ilgi: olmayan tür',
    $q$INSERT INTO kullanici_ilgi (kullanici_id, tur_id) VALUES (900001, -1)$q$, '23503');

-- ---------------------------------------------------------------------------
-- FK: ON DELETE kuralları
-- ---------------------------------------------------------------------------
-- Yazar → Kitap_Yazar RESTRICT: kitabı olan yazar silinemez; kitapsız yazar silinir.
SELECT pg_temp.hata_bekle('yazar: kitabı varken silinemez (RESTRICT)',
    $q$DELETE FROM yazar WHERE yazar_id = 900001$q$, '23503');
DELETE FROM yazar WHERE yazar_id = 900002;
DO $$ BEGIN RAISE NOTICE 'OK  yazar: kitapsız yazar silinebiliyor'; END $$;

-- Tur → Kitap_Tur RESTRICT
SELECT pg_temp.hata_bekle('tur: kitabı varken silinemez (RESTRICT)',
    $q$DELETE FROM tur WHERE tur_id = 900001$q$, '23503');

-- Tur → Kullanici_Ilgi CASCADE
DELETE FROM tur WHERE tur_id = 900002;
DO $$ BEGIN
    ASSERT NOT EXISTS (SELECT 1 FROM kullanici_ilgi WHERE tur_id = 900002), 'ilgi CASCADE ile silinmeli';
    RAISE NOTICE 'OK  tur: silinince kullanici_ilgi satırları CASCADE ile siliniyor';
END $$;

-- Yayinevi → Kitap SET NULL
DELETE FROM yayinevi WHERE yayinevi_id = 900001;
DO $$ BEGIN
    ASSERT (SELECT count(*) FROM kitap WHERE kitap_id IN (900001, 900002) AND yayinevi_id IS NULL) = 2,
           'kitapların yayinevi_id''si NULL olmalı';
    RAISE NOTICE 'OK  yayinevi: silinince kitaplar kalıyor, yayinevi_id NULL (SET NULL)';
END $$;

-- Kitap → Kitap_Yazar / Kitap_Tur CASCADE
DELETE FROM kitap WHERE kitap_id = 900001;
DO $$ BEGIN
    ASSERT NOT EXISTS (SELECT 1 FROM kitap_yazar WHERE kitap_id = 900001)
       AND NOT EXISTS (SELECT 1 FROM kitap_tur   WHERE kitap_id = 900001), 'bağlantılar CASCADE ile silinmeli';
    RAISE NOTICE 'OK  kitap: silinince kitap_yazar / kitap_tur CASCADE ile siliniyor';
END $$;

-- ---------------------------------------------------------------------------
-- FK: ON UPDATE CASCADE
-- ---------------------------------------------------------------------------
INSERT INTO yayinevi (yayinevi_id, ad) VALUES (900010, 'Güncellenen Yayınevi');
INSERT INTO yazar (yazar_id, ad_soyad) VALUES (900010, 'Güncellenen Yazar');
INSERT INTO tur (tur_id, ad) VALUES (900010, 'Güncellenen Tür');
INSERT INTO kitap (kitap_id, baslik, yayinevi_id) VALUES (900010, 'Güncellenen Kitap', 900010);
INSERT INTO kitap_yazar (kitap_id, yazar_id) VALUES (900010, 900010);
INSERT INTO kitap_tur (kitap_id, tur_id) VALUES (900010, 900010);
INSERT INTO kullanici_ilgi (kullanici_id, tur_id) VALUES (900001, 900010);

UPDATE yayinevi SET yayinevi_id = 900011 WHERE yayinevi_id = 900010;
UPDATE yazar    SET yazar_id    = 900011 WHERE yazar_id    = 900010;
UPDATE tur      SET tur_id      = 900011 WHERE tur_id      = 900010;
UPDATE kitap    SET kitap_id    = 900011 WHERE kitap_id    = 900010;
DO $$ BEGIN
    ASSERT (SELECT yayinevi_id FROM kitap WHERE kitap_id = 900011) = 900011, 'kitap.yayinevi_id';
    ASSERT EXISTS (SELECT 1 FROM kitap_yazar WHERE kitap_id = 900011 AND yazar_id = 900011), 'kitap_yazar';
    ASSERT EXISTS (SELECT 1 FROM kitap_tur   WHERE kitap_id = 900011 AND tur_id   = 900011), 'kitap_tur';
    ASSERT EXISTS (SELECT 1 FROM kullanici_ilgi WHERE kullanici_id = 900001 AND tur_id = 900011), 'kullanici_ilgi';
    RAISE NOTICE 'OK  ON UPDATE CASCADE: yayinevi / yazar / tur / kitap anahtar değişikliği bağlı tablolara yansıyor';
END $$;

-- ---------------------------------------------------------------------------
-- Yetkiler (V002 varsayılanları): okuyucu katalogda yalnızca okur
-- ---------------------------------------------------------------------------
SET LOCAL ROLE rol_okuyucu;
SELECT count(*) FROM kitap;
SELECT pg_temp.hata_bekle('rol_okuyucu: kitap ekleyemez',
    $q$INSERT INTO kitap (baslik) VALUES ('Yetkisiz')$q$, '42501');
SELECT pg_temp.hata_bekle('rol_okuyucu: tür silemez',
    $q$DELETE FROM tur$q$, '42501');
RESET ROLE;

SET LOCAL ROLE rol_admin;
INSERT INTO tur (ad) VALUES ('Yönetici Türü');
RESET ROLE;
DO $$ BEGIN RAISE NOTICE 'OK  rol_admin: katalog tablolarına yazabiliyor'; END $$;

ROLLBACK;

\o
\echo 'Tüm #6 testleri geçti.'
