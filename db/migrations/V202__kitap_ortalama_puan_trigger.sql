-- #11 Kitap.ortalama_puan: review eklenince / puanı değişince / silinince yeniden hesaplanır.
--
-- * Kitabın review'u yoksa ortalama_puan NULL'dır (0 değil: "henüz puan yok").
-- * Değer her seferinde AVG ile baştan hesaplanır; artımlı toplam tutulmaz. Böylece
--   değer kaymaz, review(kitap_id) indeksi (V201) sayesinde maliyet kitabın review sayısı kadardır.
-- * SECURITY DEFINER: rol_okuyucu kitap tablosunu güncelleyemez (yalnızca SELECT, V002);
--   trigger, review yazan okuyucu adına değil fonksiyon sahibi (migrator) adına çalışır.
--   search_path sabitlenir ki çağıran kendi şemasındaki bir "kitap" ile fonksiyonu kandıramasın.

-- Sütun #6'da tanımlandıysa dokunulmaz.
ALTER TABLE kitap ADD COLUMN IF NOT EXISTS ortalama_puan numeric(3,2);

COMMENT ON COLUMN kitap.ortalama_puan IS 'Review puanlarının ortalaması (1.00–5.00), NULL = review yok. Trigger ile tutulur (V202); elle güncellenmez.';

CREATE FUNCTION fn_kitap_puan_yenile(p_kitap_id integer) RETURNS void
LANGUAGE plpgsql AS $$
BEGIN
    -- Eşzamanlılık: aynı kitaba aynı anda iki review gelirse ikincisi burada birincinin
    -- COMMIT'ini bekler. READ COMMITTED'da sonraki deyim yeni snapshot aldığı için AVG,
    -- birincinin review'unu da görür. Kilit almadan doğrudan UPDATE ... SET = (SELECT avg ...)
    -- yazılsaydı alt sorgu eski snapshot'la çalışır ve bir review ortalamaya girmezdi.
    PERFORM 1 FROM kitap WHERE kitap_id = p_kitap_id FOR UPDATE;

    UPDATE kitap
       SET ortalama_puan = (SELECT round(avg(puan), 2) FROM review WHERE kitap_id = p_kitap_id)
     WHERE kitap_id = p_kitap_id;
END $$;

CREATE FUNCTION fn_review_ortalama_puan() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = public, pg_temp AS $$
BEGIN
    IF TG_OP IN ('INSERT', 'UPDATE') THEN
        PERFORM fn_kitap_puan_yenile(NEW.kitap_id);
    END IF;
    -- Silinen review'un ya da başka kitaba taşınan review'un eski kitabı da yenilenir.
    IF TG_OP = 'DELETE' OR (TG_OP = 'UPDATE' AND OLD.kitap_id IS DISTINCT FROM NEW.kitap_id) THEN
        PERFORM fn_kitap_puan_yenile(OLD.kitap_id);
    END IF;
    RETURN NULL;
END $$;

CREATE TRIGGER trg_review_ortalama_puan
    AFTER INSERT OR DELETE OR UPDATE OF puan, kitap_id ON review
    FOR EACH ROW EXECUTE FUNCTION fn_review_ortalama_puan();

-- Yardımcı fonksiyon yalnızca trigger'dan (sahibinin yetkisiyle) çağrılsın; okuyucu
-- doğrudan çağırıp kitap satırını kilitleyemesin. Trigger fonksiyonunun EXECUTE yetkisi
-- yalnızca CREATE TRIGGER anında denetlenir, tetiklenirken denetlenmez.
REVOKE EXECUTE ON FUNCTION fn_kitap_puan_yenile(integer) FROM PUBLIC;
