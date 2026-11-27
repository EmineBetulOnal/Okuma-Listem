-- #14 Öneri sistemi: benzer okurlara dayalı skorlu kitap önerisi (Oneri_View)
--
-- Tanımlar (puan >= 4 olan review = "beğenilen kitap"):
--   * Benzer okur: u ve v en az bir kitabı birlikte beğenmiş VE en az bir ortak ilgi türü
--     (kullanici_ilgi.tur_id) var.  ortak_kitap(u, v) = birlikte beğendikleri kitap sayısı.
--   * Her okur için en benzer 50 okur kullanılır (ortak_kitap'a göre). Sınır olmazsa popüler
--     kitaplar yüzünden okur çiftleri patlar; hem view hem MV yenilemesi pratikte bitmez.
--   * Öneri skoru(u, b) = b'yi beğenen benzer okurların ortak_kitap toplamı.
--     u ile ne kadar çok ortak kitap beğenen okur b'yi beğenmişse b o kadar üstte.
--   * u'nun rafındaki (TBR dahil) veya review yazdığı kitaplar önerilmez.
--
-- Sıralama: skor DESC, oneren_okur_sayisi DESC, kitap_id.
-- Okuyucu bazında sorgulanır: WHERE kullanici_id = @me. Bu koşul alt sorgulardaki GROUP BY /
-- PARTITION BY anahtarına kadar indirilir (CTE kullanılmamasının nedeni bu), böylece view
-- yalnızca o okurun çiftlerini hesaplar. Performans karşılaştırması: db/analysis/14-oneri.md

-- Beğenilen kitaplar üzerinden çift eşleştirmesi için: kitap_id ile ara, kullanici_id'yi indeksten oku.
CREATE INDEX ix_review_begenilen ON review (kitap_id, kullanici_id) WHERE puan >= 4;

CREATE VIEW oneri_view AS
SELECT s.okur_id                 AS kullanici_id,
       r.kitap_id,
       sum(s.ortak_kitap)::int   AS skor,
       count(*)::int             AS oneren_okur_sayisi
  FROM (
        -- Her okur için ilk 50 benzer okur.
        SELECT okur_id, benzer_id, ortak_kitap
          FROM (
                SELECT c.okur_id, c.benzer_id, c.ortak_kitap,
                       row_number() OVER (PARTITION BY c.okur_id
                                          ORDER BY c.ortak_kitap DESC, c.benzer_id) AS sira
                  FROM (
                        -- Birlikte beğenilen kitap sayısı (okur çifti başına).
                        SELECT a.kullanici_id AS okur_id, b.kullanici_id AS benzer_id,
                               count(*)::int  AS ortak_kitap
                          FROM review a
                          JOIN review b ON b.kitap_id = a.kitap_id
                                       AND b.kullanici_id <> a.kullanici_id
                                       AND b.puan >= 4
                         WHERE a.puan >= 4
                         GROUP BY a.kullanici_id, b.kullanici_id
                       ) c
                 WHERE EXISTS (SELECT 1
                                 FROM kullanici_ilgi ia
                                 JOIN kullanici_ilgi ib ON ib.tur_id = ia.tur_id
                                WHERE ia.kullanici_id = c.okur_id
                                  AND ib.kullanici_id = c.benzer_id)
               ) sirali
         WHERE sira <= 50
       ) s
  JOIN review r ON r.kullanici_id = s.benzer_id AND r.puan >= 4
 WHERE NOT EXISTS (SELECT 1 FROM okuma_durumu od WHERE od.kullanici_id = s.okur_id AND od.kitap_id = r.kitap_id)
   AND NOT EXISTS (SELECT 1 FROM review kendi    WHERE kendi.kullanici_id = s.okur_id AND kendi.kitap_id = r.kitap_id)
 GROUP BY s.okur_id, r.kitap_id;

COMMENT ON VIEW oneri_view IS
    'Okur başına önerilen kitaplar ve skorları (#14). Her sorguda baştan hesaplanır; hızlı okuma için oneri_mv (V204).';
