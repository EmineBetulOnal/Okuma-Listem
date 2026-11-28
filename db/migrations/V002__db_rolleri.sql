-- #2 Veritabanı rolleri: rol_admin, rol_okuyucu
--
-- Kural (sonraki migration'lar için):
--   * Bundan sonra oluşturulan her tabloda rol_admin tam CRUD, rol_okuyucu yalnızca SELECT
--     yetkisini OTOMATİK alır (ALTER DEFAULT PRIVILEGES). Katalog tabloları (#6) için
--     ek bir şey yazmaya gerek yoktur.
--   * Okuyucunun yazması gereken tablolarda (#11: okuma_durumu, review, liste...) yazma
--     yetkisi o tabloyu oluşturan migration'da açıkça GRANT edilir.
--
-- Roller NOLOGIN'dir: doğrudan bağlanılmaz, giriş yapan kullanıcılara (GRANT rol_x TO ...)
-- verilir veya SET ROLE ile kullanılır. Roller cluster genelindedir; bu yüzden varsa
-- yeniden oluşturulmaz.

DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'rol_admin') THEN
        CREATE ROLE rol_admin NOLOGIN;
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'rol_okuyucu') THEN
        CREATE ROLE rol_okuyucu NOLOGIN;
    END IF;
END $$;

-- Şemayı yalnızca migration sahibi değiştirebilir.
REVOKE CREATE ON SCHEMA public FROM PUBLIC;
GRANT USAGE ON SCHEMA public TO rol_admin, rol_okuyucu;

-- ---------------------------------------------------------------------------
-- rol_admin: tüm tablolarda tam CRUD (mevcut + gelecek)
-- ---------------------------------------------------------------------------
GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES    IN SCHEMA public TO rol_admin;
GRANT USAGE, SELECT                  ON ALL SEQUENCES IN SCHEMA public TO rol_admin;

ALTER DEFAULT PRIVILEGES IN SCHEMA public
    GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO rol_admin;
ALTER DEFAULT PRIVILEGES IN SCHEMA public
    GRANT USAGE, SELECT ON SEQUENCES TO rol_admin;

-- ---------------------------------------------------------------------------
-- rol_okuyucu: gelecekteki tablolarda varsayılan olarak yalnızca okuma
-- ---------------------------------------------------------------------------
ALTER DEFAULT PRIVILEGES IN SCHEMA public
    GRANT SELECT ON TABLES TO rol_okuyucu;

-- rol_okuyucu: kullanıcı tabloları
-- kullanici: şifre özeti ve e-posta okunamaz; yalnızca kendi profil alanları güncellenebilir.
-- Hesap oluşturma/silme okuyucuya kapalıdır (kayıt identity servisi, silme yönetici işi).
REVOKE ALL ON kullanici FROM rol_okuyucu;
GRANT SELECT (kullanici_id, kullanici_adi, ad_soyad, kayit_tarihi, son_giris) ON kullanici TO rol_okuyucu;
GRANT UPDATE (kullanici_adi, eposta, sifre_hash, ad_soyad)                  ON kullanici TO rol_okuyucu;

GRANT SELECT, UPDATE                 ON okuyucu       TO rol_okuyucu;
GRANT SELECT, INSERT, DELETE         ON takip          TO rol_okuyucu;
GRANT SELECT, INSERT, DELETE         ON kullanici_ilgi TO rol_okuyucu;
GRANT SELECT, INSERT, UPDATE, DELETE ON okuma_hedefi   TO rol_okuyucu;

-- Yönetici bilgileri okuyuculara tamamen kapalı.
REVOKE ALL ON yonetici FROM rol_okuyucu;
