-- #15 fn_oneri_mv_yenile: aynı anda tek yenileme.
--
-- REFRESH MATERIALIZED VIEW CONCURRENTLY aynı MV için ikinci bir eşzamanlı yenilemeye izin
-- vermez, hata verir. Worker'ın birden çok kopyası ya da worker + yönetici uç noktası aynı anda
-- çağırabilir. Advisory lock ile ikinci çağıran birincinin bitmesini bekler, sonra kendi
-- yenilemesini yapar (bu arada gelen değişiklikleri de kapsar). Kilit transaction sonunda bırakılır.

CREATE OR REPLACE FUNCTION fn_oneri_mv_yenile() RETURNS oneri_mv_durum
LANGUAGE plpgsql SECURITY DEFINER SET search_path = public, pg_temp AS $$
DECLARE
    baslangic timestamptz;
    sonuc     oneri_mv_durum;
BEGIN
    PERFORM pg_advisory_xact_lock(hashtext('oneri_mv'));
    baslangic := clock_timestamp();

    REFRESH MATERIALIZED VIEW CONCURRENTLY oneri_mv;
    UPDATE oneri_mv_durum
       SET yenilenme_tarihi = clock_timestamp(),
           sure_ms = (extract(epoch FROM clock_timestamp() - baslangic) * 1000)::int
    RETURNING * INTO sonuc;
    RETURN sonuc;
END $$;
