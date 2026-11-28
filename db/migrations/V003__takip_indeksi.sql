-- #4 Sosyal servis: takipçi sorguları için indeks.
--
-- takip tablosunun PK'si (takip_eden_id, takip_edilen_id) "kimi takip ediyorum" sorgusunu
-- (akış, takip edilen sayısı) karşılar. Ters yön ("beni kimler takip ediyor", takipçi sayısı)
-- PK'nin ikinci sütunu olduğu için onu kullanamaz; her profil açılışında tam tablo taraması olur.
CREATE INDEX ix_takip_takip_edilen ON takip (takip_edilen_id);
