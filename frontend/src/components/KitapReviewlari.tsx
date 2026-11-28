import { useCallback, useEffect, useState } from 'react'
import { begen, benimReviewum, kitapReviewlari, reviewSil, tarih, yildiz, type Review } from '../api/reading'
import ReviewFormu from './ReviewFormu'

// Bir kitabın review'ları + okuyucunun kendi review'unu yazma/düzenleme/silme + beğeni.
// Kitap detay sayfasında (#9) kullanılmak üzere.
export default function KitapReviewlari({ kitapId }: { kitapId: number }) {
  const [reviewlar, setReviewlar] = useState<Review[]>([])
  // Kendi review'um ayrıca çekilir: liste beğeniye göre sayfalı olduğu için ilk sayfada olmayabilir.
  const [benim, setBenim] = useState<Review | null>(null)
  const [duzenleniyor, setDuzenleniyor] = useState(false)
  const [hata, setHata] = useState<string | null>(null)

  const yukle = useCallback(() => {
    kitapReviewlari(kitapId).then(setReviewlar).catch((e: Error) => setHata(e.message))
    benimReviewum(kitapId).then(setBenim).catch(() => setBenim(null)) // 404: henüz yazmadım
  }, [kitapId])
  useEffect(() => {
    yukle()
  }, [yukle])

  const begeniDegistir = async (r: Review) => {
    try {
      const d = await begen(r.reviewId, !r.benBegendim)
      setReviewlar((rs) => rs.map((x) => (x.reviewId === r.reviewId ? { ...x, ...d } : x)))
    } catch (err) {
      setHata((err as Error).message)
    }
  }

  const sil = async () => {
    if (!confirm("Review'un silinsin mi?")) return
    await reviewSil(kitapId)
    yukle()
  }

  return (
    <section className="kitap-reviewlari">
      <h3>Review'lar</h3>
      {hata && <p className="hata">{hata}</p>}

      {(!benim || duzenleniyor) && (
        <ReviewFormu
          key={benim?.reviewId ?? 'yeni'}
          kitapId={kitapId}
          mevcut={benim}
          kaydedildi={() => {
            setDuzenleniyor(false)
            yukle()
          }}
          iptal={duzenleniyor ? () => setDuzenleniyor(false) : undefined}
        />
      )}

      {reviewlar.length === 0 && <p className="not">Henüz review yok.</p>}
      <ul className="liste-sade">
        {reviewlar.map((r) => (
          <li key={r.reviewId} className="kart-satir">
            <div className="satir">
              <strong>{r.kullaniciAdi}</strong>
              <span className="yildiz">{yildiz(r.puan)}</span>
              <span className="not">{tarih(r.olusturmaTarihi)}</span>
            </div>
            {r.metin && <p className="review-metin">{r.metin}</p>}
            <div className="satir">
              {r.benim ? (
                <>
                  <span className="not">♥ {r.begeniSayisi}</span>
                  <button className="ikincil" onClick={() => setDuzenleniyor(true)}>
                    Düzenle
                  </button>
                  <button className="ikincil tehlike" onClick={sil}>
                    Sil
                  </button>
                </>
              ) : (
                <button className={r.benBegendim ? 'begeni aktif' : 'begeni'} onClick={() => begeniDegistir(r)}>
                  ♥ {r.begeniSayisi}
                </button>
              )}
            </div>
          </li>
        ))}
      </ul>
    </section>
  )
}
