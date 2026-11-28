-- #8 İndeksler (1/2): katalog tabloları
-- Ölçüm ve gerekçe: db/analysis/8-indeksler.md
-- Okuma tablolarının indeksleri V290'dadır: V1xx dosyaları V201'den (okuma_durumu, review) önce
-- çalıştığı için o tablolara burada indeks konamaz.

-- Başlığa göre alfabetik gezinme (Kitap Ara "Başlık (A–Z)", Katalog Yönetimi listesi) ve tam başlık
-- araması (yönetici aynı kitabı ikinci kez eklemeden önce). Not: ILIKE '%…%' içerik araması B-tree
-- kullanamaz; analiz belgesine bakın.
CREATE INDEX ix_kitap_baslik ON kitap (baslik);

-- Türe göre kitaplar: Kitap Ara tür filtresi, tür bazında okuma raporu (#10) ve tür silinirken
-- Kitap_Tur RESTRICT denetimi. PK (kitap_id, tur_id) tur_id ile başlamadığı için bu aramalarda kullanılamaz.
CREATE INDEX ix_kitap_tur_tur ON kitap_tur (tur_id);
