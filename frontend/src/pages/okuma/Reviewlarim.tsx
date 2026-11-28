import { useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import { reviewlarim, reviewSil, tarih, yildiz, type Review } from '../../api/reading'
import ReviewFormu from '../../components/ReviewFormu'

// Review'larım (#12): yazdığım review'lar; düzenle / sil.
export default function Reviewlarim() {
  const [reviewlar, setReviewlar] = useState<Review[] | null>(null)
  const [duzenlenen, setDuzenlenen] = useState<number | null>(null)
  const [hata, setHata] = useState<string | null>(null)

  useEffect(() => {
    reviewlarim().then(setReviewlar).catch((e: Error) => setHata(e.message))
  }, [])

  const sil = async (r: Review) => {
    if (!confirm(`"${r.baslik}" için yazdığın review silinsin mi?`)) return
    try {
      await reviewSil(r.kitapId)
      setReviewlar((rs) => rs?.filter((x) => x.reviewId !== r.reviewId) ?? null)
    } catch (err) {
      setHata((err as Error).message)
    }
  }

  return (
    <section>
      <h2>Review'larım</h2>
      {hata && <p className="hata">{hata}</p>}
      {reviewlar === null && !hata && <p className="not">Yükleniyor…</p>}
      {reviewlar?.length === 0 && <p className="not">Henüz review yazmadın. Kitap detay sayfasından yazabilirsin.</p>}

      <ul className="liste-sade">
        {reviewlar?.map((r) => (
          <li key={r.reviewId} className="kart-satir">
            <div className="satir">
              <Link to={`/kitap/${r.kitapId}`}>
                <strong>{r.baslik}</strong>
              </Link>
              <span className="not">
                {tarih(r.guncellemeTarihi)} · ♥ {r.begeniSayisi}
              </span>
            </div>

            {duzenlenen === r.reviewId ? (
              <ReviewFormu
                kitapId={r.kitapId}
                mevcut={r}
                kaydedildi={(yeni) => {
                  setReviewlar((rs) => rs?.map((x) => (x.reviewId === yeni.reviewId ? yeni : x)) ?? null)
                  setDuzenlenen(null)
                }}
                iptal={() => setDuzenlenen(null)}
              />
            ) : (
              <>
                <span className="yildiz">{yildiz(r.puan)}</span>
                {r.metin && <p className="review-metin">{r.metin}</p>}
                <div className="satir">
                  <button className="ikincil" onClick={() => setDuzenlenen(r.reviewId)}>
                    Düzenle
                  </button>
                  <button className="ikincil tehlike" onClick={() => sil(r)}>
                    Sil
                  </button>
                </div>
              </>
            )}
          </li>
        ))}
      </ul>
    </section>
  )
}
