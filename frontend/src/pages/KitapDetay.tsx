import { useParams } from 'react-router-dom'
import { useAuth } from '../auth/AuthContext'
import RafDurumu from '../components/RafDurumu'
import ListeyeEkle from '../components/ListeyeEkle'
import KitapReviewlari from '../components/KitapReviewlari'

// Kitap Detayı sayfası (#9, Burak).
// Okuma bileşenleri (#12): RafDurumu, ListeyeEkle, KitapReviewlari. Sayfa yapılırken
// istenen yere taşınabilir; her biri yalnızca kitapId alır.
export default function KitapDetay() {
  const kitapId = Number(useParams().id)
  const { kullanici } = useAuth()

  return (
    <section>
      <h2>Kitap #{kitapId}</h2>
      <p className="not">Kitap bilgileri henüz yapılmadı (Burak · #9).</p>

      {kullanici?.rol === 'okuyucu' && (
        <>
          <div className="satir">
            <RafDurumu kitapId={kitapId} />
            <ListeyeEkle kitapId={kitapId} />
          </div>
          <KitapReviewlari kitapId={kitapId} />
        </>
      )}
    </section>
  )
}
