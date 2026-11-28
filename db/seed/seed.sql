-- #7 Sentetik veri (seed)
--
-- Tek komutla yükleme (migration'lar uygulandıktan sonra, depo kökünden):
--   docker compose -f deploy/docker-compose.yml run --rm seed
-- Ayrıntılar ve hacimler: db/seed/README.md
--
-- * Saf SQL: generate_series + random(). setseed sayesinde her çalıştırmada aynı dağılım üretilir
--   (satır işleme sırası plana bağlı olduğundan bazı sayılar birkaç yüz satır oynayabilir).
-- * Hepsi TEK transaction'dır: hata olursa hiçbir şey yazılmaz. kullanici + okuyucu/yonetici
--   satırları aynı transaction'da olduğu için tam katılım kontrolü (V001, COMMIT anında) geçer.
-- * Boş katalog / okuyucu tablosu bekler; dolu bir veritabanında hata verip durur.
-- * Hacimler psql değişkenleriyle değiştirilebilir, ör.: psql -v okur_sayisi=1000 -f seed.sql

\set ON_ERROR_STOP on
\if :{?tur_sayisi}     \else \set tur_sayisi 30         \endif
\if :{?yayinevi_sayisi} \else \set yayinevi_sayisi 150  \endif
\if :{?yazar_sayisi}   \else \set yazar_sayisi 4000     \endif
\if :{?kitap_sayisi}   \else \set kitap_sayisi 20000    \endif
\if :{?okur_sayisi}    \else \set okur_sayisi 6000      \endif
\if :{?okuma_hedefi}   \else \set okuma_hedefi 260000   \endif

\timing on
BEGIN;

SELECT setseed(0.372);

-- Parametreler DO bloklarından da okunabilsin diye geçici tabloda tutulur.
CREATE TEMP TABLE ayar ON COMMIT DROP AS
SELECT least(:tur_sayisi, 30)::int AS tur, :yayinevi_sayisi::int AS yayinevi, :yazar_sayisi::int AS yazar,
       :kitap_sayisi::int AS kitap, :okur_sayisi::int AS okur, :okuma_hedefi::int AS okuma,
       -- Seed hesaplarının şifresi: okuma123 (BCrypt, iş faktörü 11; identity servisiyle uyumlu).
       '$2a$11$oAeeX8p81tm4I/oc1fvhL.Xa50/rM0XQthlq8u8tVy4qmEFjP4ji6'::text AS sifre_hash;

DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM kitap) OR EXISTS (SELECT 1 FROM okuyucu) THEN
        RAISE EXCEPTION 'Veritabanı boş değil (kitap veya okuyucu satırı var). Seed yalnızca temiz veritabanına yüklenir.'
            USING HINT = 'Sıfırlamak için: docker compose -f deploy/docker-compose.yml down -v';
    END IF;
END $$;

-- Türkçe karakterleri ASCII'ye çevirir (kullanici_adi yalnızca [A-Za-z0-9_.] kabul eder, V001).
CREATE FUNCTION pg_temp.ascii_ad(t text) RETURNS text LANGUAGE sql IMMUTABLE AS
$$ SELECT lower(translate(t, 'ÇĞİÖŞÜçğıöşüÂâÎîÛû ', 'CGIOSUcgiosuAaIiUu.')) $$;

-- Dizi içinden rastgele eleman (1 tabanlı). r ∈ [0,1).
CREATE FUNCTION pg_temp.sec(a text[], r double precision) RETURNS text LANGUAGE sql IMMUTABLE AS
$$ SELECT a[1 + floor(r * cardinality(a))::int] $$;

-- ===========================================================================
-- 1. Katalog
-- ===========================================================================

-- Tür (30 sabit tür) ----------------------------------------------------------
INSERT INTO tur (tur_id, ad, aciklama)
SELECT i, ad, ad || ' türündeki kitaplar'
  FROM unnest(ARRAY[
        'Roman', 'Bilim Kurgu', 'Fantastik', 'Polisiye', 'Gerilim', 'Korku', 'Tarih', 'Biyografi',
        'Anı', 'Deneme', 'Şiir', 'Felsefe', 'Psikoloji', 'Popüler Bilim', 'Kişisel Gelişim', 'Çocuk',
        'Gençlik', 'Klasik', 'Distopya', 'Macera', 'Romantik', 'Mizah', 'Öykü', 'Tiyatro', 'Sanat',
        'Ekonomi', 'Siyaset', 'Mitoloji', 'Yemek', 'Seyahat']) WITH ORDINALITY AS t(ad, i)
 WHERE i <= (SELECT tur FROM ayar);

-- Yayınevi (kelime × ek; adlar benzersiz) --------------------------------------
INSERT INTO yayinevi (yayinevi_id, ad, sehir, web_sitesi)
SELECT row_number() OVER (ORDER BY s.i, k.i), k.kelime || ' ' || s.ek,
       pg_temp.sec(ARRAY['İstanbul', 'İstanbul', 'İstanbul', 'Ankara', 'Ankara', 'İzmir', 'Eskişehir', 'Bursa', 'Konya'], random()),
       CASE WHEN random() < 0.7 THEN 'https://' || pg_temp.ascii_ad(k.kelime) || '-' || pg_temp.ascii_ad(s.ek) || '.example' END
  FROM unnest(ARRAY['Ada', 'Yapı', 'Pegasus', 'Kırmızı', 'Mavi', 'Martı', 'Defne', 'Çınar', 'Ilgaz', 'Pusula',
                    'Kuzey', 'Güney', 'Deniz', 'Ayna', 'Kumru', 'Lale', 'Toprak', 'Akdeniz', 'Kaynak', 'Ekin',
                    'Yaprak', 'Altın', 'Gece', 'Işık', 'Dergah', 'Kalem', 'Mürekkep', 'Sayfa', 'Kitaphane', 'Fener'])
       WITH ORDINALITY AS k(kelime, i)
 CROSS JOIN unnest(ARRAY['Yayınları', 'Yayınevi', 'Kitap', 'Yayıncılık', 'Basım']) WITH ORDINALITY AS s(ek, i)
 ORDER BY s.i, k.i
 LIMIT (SELECT yayinevi FROM ayar);

-- Yazar --------------------------------------------------------------------------
CREATE TEMP TABLE isimler ON COMMIT DROP AS
SELECT ARRAY['Ahmet', 'Mehmet', 'Ayşe', 'Fatma', 'Ali', 'Zeynep', 'Mustafa', 'Elif', 'Hasan', 'Emine',
             'Hüseyin', 'Merve', 'İbrahim', 'Selin', 'Murat', 'Deniz', 'Can', 'Ece', 'Burak', 'Esra',
             'Emre', 'Gizem', 'Oğuz', 'Seda', 'Kerem', 'Derya', 'Kaan', 'Melis', 'Cem', 'Pınar',
             'Barış', 'Aslı', 'Tolga', 'Buse', 'Serkan', 'İrem', 'Volkan', 'Nazlı', 'Onur', 'Ceren',
             'Erhan', 'Betül', 'Sinan', 'Gül', 'Umut', 'Ebru', 'Yusuf', 'Hande', 'Orhan', 'Leyla',
             'Sabahattin', 'Yaşar', 'Halide', 'Oya', 'Tezer', 'Sait', 'Adalet', 'Füruzan', 'Necati', 'Sevgi'] AS ad,
       ARRAY['Yılmaz', 'Kaya', 'Demir', 'Şahin', 'Çelik', 'Yıldız', 'Yıldırım', 'Öztürk', 'Aydın', 'Özdemir',
             'Arslan', 'Doğan', 'Kılıç', 'Aslan', 'Çetin', 'Kara', 'Koç', 'Kurt', 'Özkan', 'Şimşek',
             'Polat', 'Erdoğan', 'Güneş', 'Aksoy', 'Ekinci', 'Tekin', 'Karaca', 'Uçar', 'Sarı', 'Bulut',
             'Ateş', 'Bozkurt', 'Erdem', 'Korkmaz', 'Önal', 'Mersin', 'Bingöl', 'Tunç', 'Akın', 'Uysal',
             'Sezer', 'Karakaya', 'Altun', 'Ünal', 'Duman', 'Işık', 'Turan', 'Gündoğdu', 'Toprak', 'Ağaoğlu'] AS soyad;

INSERT INTO yazar (yazar_id, ad_soyad, dogum_yili, ulke, biyografi)
SELECT g,
       pg_temp.sec(i.ad, random()) || ' ' || pg_temp.sec(i.soyad, random()),
       CASE WHEN random() < 0.9 THEN (1850 + floor(random() * 150))::smallint END,
       pg_temp.sec(ARRAY['Türkiye', 'Türkiye', 'Türkiye', 'Türkiye', 'Türkiye', 'Türkiye',
                         'Almanya', 'Fransa', 'İngiltere', 'Rusya', 'ABD', 'Japonya', 'Kolombiya', 'İtalya'], random()),
       CASE WHEN random() < 0.4 THEN 'Eserleri birçok dile çevrilmiş yazar.' END
  FROM generate_series(1, (SELECT yazar FROM ayar)) g, isimler i;

-- Kitap ---------------------------------------------------------------------------
-- Küçük kitap_id = popüler kitap: okuma seçimleri küçük id'lere doğru çarpıktır (aşağıda r^2).
-- kitap_ozellik yalnızca üretim için: kalite (ortalama puanı belirler) ve DNF eğilimi.
CREATE TEMP TABLE kitap_ozellik ON COMMIT DROP AS
SELECT g AS kitap_id,
       least(4.9, 2.3 + 2.2 * random() + 0.5 * (1 - g::float / a.kitap)) AS kalite,
       0.03 + 0.40 * power(random(), 3) AS dnf
  FROM generate_series(1, (SELECT kitap FROM ayar)) g, ayar a;
ALTER TABLE kitap_ozellik ADD PRIMARY KEY (kitap_id);

INSERT INTO kitap (kitap_id, baslik, isbn, yayinevi_id, yayin_yili, sayfa_sayisi, dil, aciklama, eklenme_tarihi)
SELECT g,
       CASE floor(r.b * 5)::int
           WHEN 0 THEN s1 || ' ' || s2
           WHEN 1 THEN s2 || ' ve ' || s3
           WHEN 2 THEN s1 || ' ' || s2 || ' Üzerine'
           WHEN 3 THEN 'Bir ' || s2 || ' Hikâyesi'
           ELSE s1 || ' ' || s3
       END,
       -- 978-975 öneki + 7 hane: benzersiz ISBN-13. %4 kitapta ISBN yok (eski baskılar).
       CASE WHEN r.i < 0.96 THEN '978975' || lpad(g::text, 7, '0') END,
       CASE WHEN r.y < 0.95 THEN 1 + floor(power(r.y2, 1.5) * (SELECT yayinevi FROM ayar))::int END,
       (2026 - floor(power(r.t, 2.5) * 170))::smallint,
       (60 + floor(power(r.s, 1.6) * 840))::int,
       CASE WHEN r.d < 0.88 THEN 'Türkçe' ELSE pg_temp.sec(ARRAY['İngilizce', 'Almanca', 'Fransızca'], r.d2) END,
       CASE WHEN r.a < 0.6 THEN 'Okurları ' || lower(s2) || ' ile ' || lower(s3) || ' arasında bir yolculuğa çıkaran eser.' END,
       now() - random() * interval '3 years'
  FROM generate_series(1, (SELECT kitap FROM ayar)) g
 CROSS JOIN LATERAL (SELECT random() b, random() i, random() y, random() y2, random() t, random() s,
                            random() d, random() d2, random() a, g AS _g) r
 CROSS JOIN LATERAL (SELECT
        pg_temp.sec(ARRAY['Sessiz', 'Kayıp', 'Son', 'Kırmızı', 'Uzak', 'Gizli', 'Unutulmuş', 'Karanlık', 'Mavi', 'Eski',
                          'Yalnız', 'Büyük', 'Küçük', 'Sonsuz', 'Kırık', 'Altın', 'Gece', 'Sabah', 'Yabancı', 'Beyaz',
                          'Sisli', 'Derin', 'Yasak', 'İlk', 'Yeni'], random()) AS s1,
        pg_temp.sec(ARRAY['Ev', 'Nehir', 'Şehir', 'Bahçe', 'Zaman', 'Yolculuk', 'Ada', 'Rüya', 'Ayna', 'Kapı',
                          'Mektup', 'Saat', 'Harita', 'Kuyu', 'Orman', 'Deniz', 'Gökyüzü', 'Köprü', 'Sokak', 'Liman',
                          'Fener', 'Kule', 'Göl', 'Dağ', 'Yıldız', 'Kar', 'Yağmur', 'Rüzgâr', 'Tren', 'Kitap'], random()) AS s2,
        pg_temp.sec(ARRAY['Hafıza', 'Gölge', 'Işık', 'Sessizlik', 'Yalnızlık', 'Umut', 'Korku', 'Aşk', 'Sır', 'Kader',
                          'Savaş', 'Barış', 'Özlem', 'Sürgün', 'Masal'], random()) AS s3,
        g AS _g) w;

-- Kitap_Yazar: %88 tek yazar, %10 iki, %2 üç. Üretken yazarlar küçük id'lere doğru çarpık.
INSERT INTO kitap_yazar (kitap_id, yazar_id, sira)
SELECT DISTINCT ON (kitap_id, yazar_id) kitap_id, yazar_id, sira
  FROM (SELECT k.kitap_id, n AS sira,
               1 + floor(power(random(), 1.8) * (SELECT yazar FROM ayar))::int AS yazar_id
          FROM kitap k
         CROSS JOIN LATERAL (SELECT CASE WHEN r < 0.88 THEN 1 WHEN r < 0.98 THEN 2 ELSE 3 END AS adet
                               FROM (SELECT random() r, k.kitap_id) x) a
         CROSS JOIN LATERAL generate_series(1, a.adet) n) s
 ORDER BY kitap_id, yazar_id, sira;

-- Kitap_Tur: 1–3 tür. Romanlar ve popüler türler daha sık.
INSERT INTO kitap_tur (kitap_id, tur_id)
SELECT DISTINCT kitap_id, tur_id
  FROM (SELECT k.kitap_id, 1 + floor(power(random(), 1.4) * (SELECT tur FROM ayar))::int AS tur_id
          FROM kitap k
         CROSS JOIN LATERAL generate_series(1, 1 + floor(random() * random() * 3)::int + (k.kitap_id % 2)) n) s;

-- ===========================================================================
-- 2. Kullanıcılar
-- ===========================================================================
-- kullanici_id'ler sabit verilmez (identity servisi seed'den önce "admin" hesabını açmış olabilir).
-- okur_profil.n (1..okur) → kullanici_id eşlemesi rastgele seçimler için kullanılır.

CREATE TEMP TABLE okur_profil (
    n            integer PRIMARY KEY,
    kullanici_id integer UNIQUE,
    kayit        timestamptz NOT NULL,
    aktiflik     double precision NOT NULL,  -- 0..1; çok okuyan okurlar 1'e yakın
    ilgiler      integer[]
) ON COMMIT DROP;

INSERT INTO okur_profil (n, kayit, aktiflik)
SELECT g,
       -- Okurların çoğu son iki yılda kaydoldu.
       now() - power(random(), 1.3) * interval '3 years',
       power(random(), 2.2)
  FROM generate_series(1, (SELECT okur FROM ayar)) g;

-- Demo hesabı: "okur" (n = 1) çok aktif bir okur.
UPDATE okur_profil SET aktiflik = 0.9, kayit = now() - interval '2 years' WHERE n = 1;

WITH yeni AS (
    INSERT INTO kullanici (kullanici_adi, eposta, sifre_hash, ad_soyad, kayit_tarihi, son_giris)
    SELECT CASE WHEN p.n = 1 THEN 'okur' ELSE pg_temp.ascii_ad(ad) || '_' || pg_temp.ascii_ad(soyad) || p.n END,
           CASE WHEN p.n = 1 THEN 'okur' ELSE pg_temp.ascii_ad(ad) || '_' || pg_temp.ascii_ad(soyad) || p.n END
               || '@okumalistem.test',
           (SELECT sifre_hash FROM ayar),
           ad || ' ' || soyad,
           p.kayit,
           -- Son giriş: hiç giriş yapmamış hesaplar (NULL) yalnızca pasif okurlar arasında.
           CASE WHEN p.aktiflik > 0.05 OR random() < 0.7 THEN p.kayit + (1 - power(random(), 3) * (1 - p.aktiflik)) * (now() - p.kayit) END
      FROM okur_profil p
     CROSS JOIN LATERAL (SELECT pg_temp.sec(i.ad, random()) ad, pg_temp.sec(i.soyad, random()) soyad, p.n FROM isimler i) x
     ORDER BY p.n
    RETURNING kullanici_id, kullanici_adi
)
UPDATE okur_profil p
   SET kullanici_id = y.kullanici_id
  FROM yeni y
 -- kullanici_adi'nin sonundaki sayı n'dir ("okur" = 1).
 WHERE p.n = CASE WHEN y.kullanici_adi = 'okur' THEN 1
                  ELSE substring(y.kullanici_adi FROM '([0-9]+)$')::int END;

DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM okur_profil WHERE kullanici_id IS NULL) THEN
        RAISE EXCEPTION 'okur_profil eşlemesi eksik';
    END IF;
END $$;

INSERT INTO okuyucu (kullanici_id, biyografi, profil_gizli)
SELECT kullanici_id,
       CASE WHEN random() < 0.3 THEN pg_temp.sec(ARRAY['Kitap kurdu.', 'Çoğunlukla bilim kurgu okurum.',
                                     'Polisiye hayranı.', 'Yılda 50 kitap hedefliyorum.', 'Klasikler ve kahve.'], random()) END,
       n <> 1 AND random() < 0.08
  FROM okur_profil;

-- Yöneticiler
WITH yeni AS (
    INSERT INTO kullanici (kullanici_adi, eposta, sifre_hash, ad_soyad, kayit_tarihi, son_giris)
    SELECT 'yonetici' || g, 'yonetici' || g || '@okumalistem.test', (SELECT sifre_hash FROM ayar),
           'Katalog Yöneticisi ' || g, now() - interval '3 years', now() - random() * interval '10 days'
      FROM generate_series(1, 3) g
    RETURNING kullanici_id
)
INSERT INTO yonetici (kullanici_id, atanma_tarihi)
SELECT kullanici_id, now() - interval '3 years' FROM yeni;

-- Kullanici_Ilgi: okur başına 1–5 tür ---------------------------------------------
INSERT INTO kullanici_ilgi (kullanici_id, tur_id, eklenme_tarihi)
SELECT DISTINCT ON (p.kullanici_id, t) p.kullanici_id, t, p.kayit + random() * (now() - p.kayit)
  FROM okur_profil p
 CROSS JOIN LATERAL generate_series(1, 1 + floor(random() * 5)::int + 0 * p.n) g
 CROSS JOIN LATERAL (SELECT 1 + floor(power(random(), 1.3) * (SELECT tur FROM ayar))::int AS t, g) x
 ORDER BY p.kullanici_id, t;

UPDATE okur_profil p
   SET ilgiler = i.turler
  FROM (SELECT kullanici_id, array_agg(tur_id) turler FROM kullanici_ilgi GROUP BY kullanici_id) i
 WHERE i.kullanici_id = p.kullanici_id;

-- Takip: okur başına 0–40, popüler okurlar (küçük n) daha çok takip edilir ---------
INSERT INTO takip (takip_eden_id, takip_edilen_id, takip_tarihi)
SELECT DISTINCT ON (p.kullanici_id, h.kullanici_id) p.kullanici_id, h.kullanici_id,
       greatest(p.kayit, h.kayit) + random() * (now() - greatest(p.kayit, h.kayit))
  FROM okur_profil p
 CROSS JOIN LATERAL (SELECT 1 + floor(power(random(), 2.5) * (SELECT okur FROM ayar))::int AS hedef_n
                       FROM generate_series(1, floor(40 * power(random(), 2) * (0.3 + p.aktiflik))::int + 0 * p.n)) s
  JOIN okur_profil h ON h.n = s.hedef_n
 WHERE h.kullanici_id <> p.kullanici_id
 ORDER BY p.kullanici_id, h.kullanici_id;

-- Okuma_Hedefi: 2025 ve 2026 için bir kısım okur -----------------------------------
INSERT INTO okuma_hedefi (kullanici_id, yil, hedef_kitap, hedef_sayfa)
SELECT p.kullanici_id, y.yil,
       (5 + floor(random() * 50))::int,
       CASE WHEN random() < 0.3 THEN (2000 + floor(random() * 15000))::int END
  FROM okur_profil p
 CROSS JOIN (VALUES (2025::smallint, 0.25), (2026::smallint, 0.40)) y(yil, oran)
 WHERE random() + 0 * p.n < y.oran   -- p'ye bağlı: aksi halde koşul VALUES'a itilir, yıl başına bir kez hesaplanır
   AND extract(year FROM p.kayit) <= y.yil;

-- ===========================================================================
-- 3. Okuma_Durumu (raf)
-- ===========================================================================
-- Okur başına kitap sayısı aktifliğe ve üyelik süresine bağlı (yeni üye az, eski ve aktif üye çok kitap). Seçimlerin %60'ı okurun ilgi türlerinden,
-- kalanı tüm katalogdan; ikisinde de popüler kitaplar (küçük id) daha sık seçilir.

CREATE TEMP TABLE tur_kitap ON COMMIT DROP AS
SELECT tur_id, array_agg(kitap_id ORDER BY kitap_id) AS kitaplar FROM kitap_tur GROUP BY tur_id;
ALTER TABLE tur_kitap ADD PRIMARY KEY (tur_id);

CREATE TEMP TABLE secim ON COMMIT DROP AS
SELECT DISTINCT p.kullanici_id, p.kayit,
       CASE WHEN x.r1 < 0.6 AND tk.kitaplar IS NOT NULL
            THEN tk.kitaplar[1 + floor(power(x.r3, 2) * cardinality(tk.kitaplar))::int]
            ELSE 1 + floor(power(x.r3, 2.2) * (SELECT kitap FROM ayar))::int
       END AS kitap_id
  FROM okur_profil p
 CROSS JOIN LATERAL (SELECT g, random() r1, random() r2, random() r3
                       FROM generate_series(1, 3 + floor(p.aktiflik * (SELECT okuma FROM ayar)::float
                                                         / (SELECT okur FROM ayar) * 7.6
                                                         -- üyelik süresiyle orantılı (3 yıl = 1)
                                                         * greatest(0.05, extract(epoch FROM now() - p.kayit)
                                                                          / extract(epoch FROM interval '3 years')))::int) g) x
  LEFT JOIN tur_kitap tk ON tk.tur_id = p.ilgiler[1 + floor(x.r2 * cardinality(p.ilgiler))::int];

INSERT INTO okuma_durumu (kullanici_id, kitap_id, durum, baslama_tarihi, bitis_tarihi, eklenme_tarihi, guncelleme_tarihi)
SELECT s.kullanici_id, s.kitap_id, f.durum, t.baslama, f.bitis, d.eklenme,
       -- Son durum değişikliği: bitiş > başlama > rafa ekleme; rafa eklemeden önce olamaz.
       greatest(d.eklenme,
                least(now(), coalesce(f.bitis + make_interval(hours => (8 + floor(random() * 14))::int),
                                      t.baslama + make_interval(hours => (8 + floor(random() * 14))::int),
                                      d.eklenme)))
  FROM secim s
  JOIN kitap k          ON k.kitap_id = s.kitap_id
  JOIN kitap_ozellik ko ON ko.kitap_id = s.kitap_id
 CROSS JOIN LATERAL (
        SELECT CASE WHEN r < 0.27 THEN 'TBR'
                    WHEN r < 0.31 THEN 'okunuyor'
                    WHEN random() < ko.dnf THEN 'DNF'
                    ELSE 'bitirildi' END AS durum,
               s.kayit + random() * (now() - s.kayit) AS eklenme
          FROM (SELECT random() r, s.kitap_id) x) d
 CROSS JOIN LATERAL (
        SELECT CASE WHEN d.durum = 'TBR' THEN NULL ELSE b END AS baslama,
               CASE d.durum
                   WHEN 'bitirildi' THEN b + greatest(1, ceil(coalesce(k.sayfa_sayisi, 300) / (15 + random() * 60)))::int
                   WHEN 'DNF'       THEN b + (1 + floor(random() * 30))::int
               END AS ham_bitis
          FROM (SELECT CASE WHEN d.durum = 'okunuyor'
                            THEN greatest(d.eklenme, now() - random() * interval '75 days')::date
                            ELSE (d.eklenme + random() * (now() - d.eklenme) * 0.7)::date
                       END AS b) y) t
 -- Bitiş günü bugünden sonraya düşen okuma henüz bitmemiştir: "okunuyor" olur, bitiş tarihi boş kalır.
 -- (Bugüne sabitlemek, bugün için sahte bir "bitirme" yığılması yaratıyordu: ~23 bin satır.)
 CROSS JOIN LATERAL (
        SELECT CASE WHEN t.ham_bitis > current_date THEN 'okunuyor' ELSE d.durum END AS durum,
               CASE WHEN t.ham_bitis > current_date THEN NULL ELSE t.ham_bitis END AS bitis) f;

-- ===========================================================================
-- 4. Review, beğeni, liste
-- ===========================================================================
-- Ortalama puan trigger'ı (V202) satır başına çalışır; toplu yüklemede kapatılır, ortalama
-- sonda tek seferde hesaplanır.
ALTER TABLE review DISABLE TRIGGER trg_review_ortalama_puan;

-- Review: bitirilenlerin %40'ı, yarım bırakılanların %25'i. Okur-kitap başına en fazla bir
-- (okuma_durumu PK'sinden gelir). Puan kitabın kalitesine yakın; DNF'de daha düşük.
INSERT INTO review (kullanici_id, kitap_id, puan, metin, olusturma_tarihi, guncelleme_tarihi)
SELECT od.kullanici_id, od.kitap_id, p.puan,
       CASE WHEN random() < 0.65 THEN
           CASE p.puan
               WHEN 5 THEN pg_temp.sec(ARRAY['Bayıldım, herkese öneririm.', 'Son yılların en iyisi.',
                                             'Bir solukta okudum.', 'Karakterler unutulmaz.'], random())
               WHEN 4 THEN pg_temp.sec(ARRAY['Çok beğendim, sonu biraz aceleye gelmiş.', 'Akıcı ve sürükleyici.',
                                             'Keyifle okudum.'], random())
               WHEN 3 THEN pg_temp.sec(ARRAY['Fena değil ama beklentimin altında.', 'Orta kısmı uzun.',
                                             'Okunur, o kadar.'], random())
               WHEN 2 THEN pg_temp.sec(ARRAY['Pek sarmadı.', 'Karakterlere bağlanamadım.'], random())
               ELSE pg_temp.sec(ARRAY['Hiç beğenmedim.', 'Vakit kaybı.', 'Bitiremedim.'], random())
           END
       END,
       o.t, o.t
  FROM okuma_durumu od
  JOIN kitap_ozellik ko ON ko.kitap_id = od.kitap_id
 CROSS JOIN LATERAL (SELECT greatest(1, least(5, round(ko.kalite + (random() + random() - 1) * 1.8
                                                       - CASE WHEN od.durum = 'DNF' THEN 1.6 ELSE 0 END)))::smallint AS puan,
                            od.kitap_id) p
 CROSS JOIN LATERAL (SELECT least(now(), od.bitis_tarihi + random() * interval '7 days') AS t, od.kitap_id) o
 WHERE (od.durum = 'bitirildi' AND random() < 0.40)
    OR (od.durum = 'DNF' AND random() < 0.25);

UPDATE kitap k
   SET ortalama_puan = s.ort
  FROM (SELECT kitap_id, round(avg(puan), 2) AS ort FROM review GROUP BY kitap_id) s
 WHERE s.kitap_id = k.kitap_id;

ALTER TABLE review ENABLE TRIGGER trg_review_ortalama_puan;

-- Review_Begeni: popüler review'lar (popüler kitapların, metinli olanlar) daha çok beğeni alır.
CREATE TEMP TABLE review_sira ON COMMIT DROP AS
SELECT row_number() OVER (ORDER BY (metin IS NULL), kitap_id, review_id) AS n, review_id, kullanici_id, olusturma_tarihi
  FROM review;
ALTER TABLE review_sira ADD PRIMARY KEY (n);

INSERT INTO review_begeni (kullanici_id, review_id, begeni_tarihi)
SELECT DISTINCT ON (p.kullanici_id, r.review_id) p.kullanici_id, r.review_id,
       greatest(r.olusturma_tarihi, p.kayit) + random() * (now() - greatest(r.olusturma_tarihi, p.kayit))
  FROM okur_profil p
 CROSS JOIN LATERAL (SELECT 1 + floor(power(random(), 3) * (SELECT count(*) FROM review_sira))::int AS rn
                       FROM generate_series(1, floor(160 * power(p.aktiflik, 1.2) * random())::int + 0 * p.n)) s
  JOIN review_sira r ON r.n = s.rn
 WHERE r.kullanici_id <> p.kullanici_id   -- kendi review'unu beğenemez (#12 kuralı)
 ORDER BY p.kullanici_id, r.review_id;

-- Okuma_Listesi: okurların ~%35'inin 1–3 listesi; ad okur içinde benzersiz.
INSERT INTO okuma_listesi (kullanici_id, ad, aciklama, gizli, olusturma_tarihi)
SELECT p.kullanici_id,
       (ARRAY['Favorilerim', 'Yaz tatili', 'Bu yıl okuyacaklarım', 'Klasikler', 'Tekrar okunacaklar',
              'Hediye fikirleri', 'Kitap kulübü seçkisi', 'Bilim kurgu rafım'])[1 + (p.n + k) % 8],
       CASE WHEN random() < 0.4 THEN 'Zamanla güncellediğim liste.' END,
       random() < 0.2,
       p.kayit + random() * (now() - p.kayit)
  FROM okur_profil p
 CROSS JOIN LATERAL generate_series(1, 1 + floor(random() * 3)::int + 0 * p.n) k
 WHERE (p.n * 7919) % 100 < 35;

-- Liste_Kitap: listeye okurun rafından 3–20 kitap; sira 1'den başlar, listede benzersiz.
INSERT INTO liste_kitap (liste_id, kitap_id, sira, eklenme_tarihi)
SELECT l.liste_id, s.kitap_id, row_number() OVER (PARTITION BY l.liste_id ORDER BY s.r),
       l.olusturma_tarihi + random() * (now() - l.olusturma_tarihi)
  FROM okuma_listesi l
 CROSS JOIN LATERAL (SELECT od.kitap_id, random() r
                       FROM okuma_durumu od
                      WHERE od.kullanici_id = l.kullanici_id
                      ORDER BY random()
                      LIMIT 3 + floor(random() * 18)::int) s;

-- ===========================================================================
-- 5. Sıralar (identity), kontroller
-- ===========================================================================
SELECT setval(pg_get_serial_sequence('tur', 'tur_id'),           (SELECT max(tur_id) FROM tur));
SELECT setval(pg_get_serial_sequence('yayinevi', 'yayinevi_id'), (SELECT max(yayinevi_id) FROM yayinevi));
SELECT setval(pg_get_serial_sequence('yazar', 'yazar_id'),       (SELECT max(yazar_id) FROM yazar));
SELECT setval(pg_get_serial_sequence('kitap', 'kitap_id'),       (SELECT max(kitap_id) FROM kitap));

DO $$
DECLARE
    n bigint;
BEGIN
    SELECT count(*) INTO n FROM okuma_durumu;
    IF n < 250000 AND (SELECT okuma FROM ayar) >= 250000 THEN
        RAISE EXCEPTION 'okuma_durumu yalnızca % satır; en az 250.000 bekleniyordu', n;
    END IF;
END $$;

COMMIT;

-- Toplu yüklemeden sonra planlayıcı istatistikleri ve görünürlük haritası (index-only scan için;
-- yoksa ilk otomatik VACUUM çalışana kadar sayaç sorguları tabloya da gider).
VACUUM (ANALYZE);

-- Öneri MV'si (#14): seed olay üretmez, worker tetiklenmez; elle yenilenir.
SELECT CASE WHEN to_regproc('fn_oneri_mv_yenile') IS NOT NULL THEN 'oneri_mv yenileniyor…' ELSE 'oneri_mv yok, atlandı' END AS oneri;
SELECT to_regproc('fn_oneri_mv_yenile') IS NOT NULL AS oneri_var \gset
\if :oneri_var
SELECT fn_oneri_mv_yenile();
\endif

\timing off
SELECT 'tur' AS tablo, count(*) AS satir FROM tur
UNION ALL SELECT 'yayinevi', count(*) FROM yayinevi
UNION ALL SELECT 'yazar', count(*) FROM yazar
UNION ALL SELECT 'kitap', count(*) FROM kitap
UNION ALL SELECT 'kitap_yazar', count(*) FROM kitap_yazar
UNION ALL SELECT 'kitap_tur', count(*) FROM kitap_tur
UNION ALL SELECT 'okuyucu', count(*) FROM okuyucu
UNION ALL SELECT 'yonetici', count(*) FROM yonetici
UNION ALL SELECT 'kullanici_ilgi', count(*) FROM kullanici_ilgi
UNION ALL SELECT 'takip', count(*) FROM takip
UNION ALL SELECT 'okuma_hedefi', count(*) FROM okuma_hedefi
UNION ALL SELECT 'okuma_durumu', count(*) FROM okuma_durumu
UNION ALL SELECT 'review', count(*) FROM review
UNION ALL SELECT 'review_begeni', count(*) FROM review_begeni
UNION ALL SELECT 'okuma_listesi', count(*) FROM okuma_listesi
UNION ALL SELECT 'liste_kitap', count(*) FROM liste_kitap;

SELECT durum, count(*) AS satir, round(100.0 * count(*) / sum(count(*)) OVER (), 1) AS yuzde
  FROM okuma_durumu GROUP BY durum ORDER BY satir DESC;
