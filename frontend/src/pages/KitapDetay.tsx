import { useState } from 'react'
import { useParams } from 'react-router-dom'
import { useAuth } from '../auth/AuthContext'
import RafDurumu from '../components/RafDurumu'
import ListeyeEkle from '../components/ListeyeEkle'
import KitapReviewlari from '../components/KitapReviewlari'
import BitirVeDegerlendir from '../components/BitirVeDegerlendir'

// Kitap Detayı sayfası (#9, Burak).
// Okuma bileşenleri (#12, #13): RafDurumu, ListeyeEkle, BitirVeDegerlendir, KitapReviewlari.
// Sayfa yapılırken istenen yere taşınabilir; her biri yalnızca kitapId alır.
export default function KitapDetay() {
  const kitapId = Number(useParams().id)
  const { kullanici } = useAuth()
  const [bitiriliyor, setBitiriliyor] = useState(false)
  // Bir işlem rafı / review'ları değiştirince bileşenler yeniden yüklensin diye.
  const [surum, setSurum] = useState(0)
  const yenile = () => setSurum((s) => s + 1)

  return (
    <section>
      <h2>Kitap #{kitapId}</h2>
      <p className="not">Kitap bilgileri henüz yapılmadı (Burak · #9).</p>

      {kullanici?.rol === 'okuyucu' && (
        <>
          <div className="satir">
            <RafDurumu key={`raf-${surum}`} kitapId={kitapId} />
            {!bitiriliyor && (
              <button className="ikincil" onClick={() => setBitiriliyor(true)}>
                Bitirdim…
              </button>
            )}
            <ListeyeEkle kitapId={kitapId} eklendi={yenile} />
          </div>
          {bitiriliyor && (
            <BitirVeDegerlendir
              kitapId={kitapId}
              bitti={() => {
                setBitiriliyor(false)
                yenile()
              }}
              iptal={() => setBitiriliyor(false)}
            />
          )}
          <KitapReviewlari key={`review-${surum}`} kitapId={kitapId} />
        </>
      )}
    </section>
  )
}
