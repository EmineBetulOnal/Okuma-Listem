-- #8 İndeksler (2/2): okuma ve review tabloları (Burak; V2xx aralığı Erhan'ın, numara onunla netleştirilmeli)
-- Ölçüm ve gerekçe: db/analysis/8-indeksler.md
--
-- Neden V290: DbUp dosyaları ada göre çalıştırır. Bu indeksler okuma_durumu ve review tablolarına
-- (V201) konduğu için V201'den SONRA çalışmalıdır; Burak'ın aralığındaki V1xx bundan önce çalışır.
-- V290, okuma modülünün kullandığı numaralardan (V201–V206) uzak tutuldu.

-- Kütüphanem: okurun rafı durum filtresiyle (TBR / okunuyor / bitirildi / DNF) ve raf başına sayılar.
-- PK (kullanici_id, kitap_id) okurun tüm satırlarını bulur; durum'u ise satır satır süzer.
CREATE INDEX ix_okuma_durumu_kullanici_durum ON okuma_durumu (kullanici_id, durum);

-- Kitap Detayı "şu an okuyanlar" (kitap_id + durum = 'okunuyor'), Kitap Ara okur sayıları,
-- kitap başına DNF oranı (#10). Bu indeks olmadan her kitap için okuma_durumu baştan sona taranır.
CREATE INDEX ix_okuma_durumu_kitap_durum ON okuma_durumu (kitap_id, durum);

-- Dönemsel istatistikler (#10, ör. son 30 günde en çok bitirilen kitaplar) ve sosyal akış (#4):
-- belirli bir durumun belirli bir tarihten sonraki satırları.
CREATE INDEX ix_okuma_durumu_durum_tarih ON okuma_durumu (durum, guncelleme_tarihi);

-- Kitabın puan dağılımı ve ortalaması: (kitap_id, puan) ile yalnızca indeks okunur (index-only scan).
-- Not: V201'deki ix_review_kitap (kitap_id) bu indeksin ön ekidir, yani artık gereksizdir. Silinmesi
-- okuma modülünün (Erhan) kararı olduğu için burada dokunulmadı.
CREATE INDEX ix_review_kitap_puan ON review (kitap_id, puan);

-- Ek indeks (rapordaki listede yok, uçtan uca denemede bulundu): review başına beğeni sayısı.
-- PK (kullanici_id, review_id) review_id ile başlamadığı için "bu review'u kaç kişi beğendi?" sorusu
-- review_begeni'yi baştan sona tarıyordu. En popüler kitabın detayında öne çıkan review'lar (#9) ve
-- kitabın review listesi (#12, beğeniye göre sıralı) 189 review × tam tarama ile ~600–900 ms sürüyordu.
CREATE INDEX ix_review_begeni_review ON review_begeni (review_id);
