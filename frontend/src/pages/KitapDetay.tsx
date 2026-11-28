import '../katalog.css'
import { useCallback, useEffect, useState } from 'react'
import { Link, useParams } from 'react-router-dom'
import { useAuth } from '../auth/AuthContext'
import { kitapDetayi, puanYazi, type KitapDetayi } from '../api/katalog'
import { tarih, yildiz } from '../api/reading'
import RafDurumu from '../components/RafDurumu'
import ListeyeEkle from '../components/ListeyeEkle'
import KitapReviewlari from '../components/KitapReviewlari'
import BitirVeDegerlendir from '../components/BitirVeDegerlendir'

// Kitap Detayı (#9): künye, ortalama puan + dağılım, raf sayıları, "şu an okuyanlar".
// Okuyucu için okuma bileşenleri (#12, #13): RafDurumu, ListeyeEkle, BitirVeDegerlendir, KitapReviewlari.
// Yönetici için öne çıkan review'lar (okuma bileşenleri okuyucu uç noktalarını kullanır) ve düzenle bağlantısı.
export default function KitapDetay() {
  const kitapId = Number(useParams().id)
  const { kullanici } = useAuth()
  const [kitap, setKitap] = useState<KitapDetayi | null>(null)
  const [hata, setHata] = useState<string | null>(null)
  const [bitiriliyor, setBitiriliyor] = useState(false)
  // Bir işlem rafı / review'ları değiştirince bileşenler ve sayılar yeniden yüklensin diye.
  const [surum, setSurum] = useState(0)

  const yukle = useCallback(() => {
    kitapDetayi(kitapId)
      .then(setKitap)
      .catch((e: Error) => setHata(e.message))
  }, [kitapId])
  useEffect(() => {
    yukle()
  }, [yukle, surum])
  const yenile = () => setSurum((s) => s + 1)

  if (hata) return <p className="hata">{hata}</p>
  if (!kitap) return <p className="not">Yükleniyor…</p>

  const ist = kitap.istatistik
  const enCok = Math.max(1, ...ist.puanDagilimi)

  return (
    <section>
      <div className="detay-ust">
        <div>
          <h2>{kitap.baslik}</h2>
          <div className="yazar" style={{ fontSize: '1.05rem' }}>
            {kitap.yazarlar.length
              ? kitap.yazarlar.map((y, i) => (
                  <span key={y.yazarId}>
                    {i > 0 && ', '}
                    <Link to={`/kitap-ara?yazar=${encodeURIComponent(y.adSoyad)}`}>{y.adSoyad}</Link>
                  </span>
                ))
              : 'Yazar bilinmiyor'}
          </div>

          <div className="turler-satir" style={{ marginTop: '0.5rem' }}>
            {kitap.turler.map((t) => (
              <Link key={t.id} className="etiket" to={`/kitap-ara?turId=${t.id}`}>
                {t.ad}
              </Link>
            ))}
          </div>

          <dl className="kunye">
            <dt>Yayınevi</dt>
            <dd>{kitap.yayinevi ?? '—'}</dd>
            <dt>Yayın yılı</dt>
            <dd>{kitap.yayinYili ?? '—'}</dd>
            <dt>Sayfa</dt>
            <dd>{kitap.sayfaSayisi ?? '—'}</dd>
            <dt>Dil</dt>
            <dd>{kitap.dil}</dd>
            <dt>ISBN</dt>
            <dd>{kitap.isbn ?? '—'}</dd>
          </dl>
          {kitap.aciklama && <p>{kitap.aciklama}</p>}

          <div className="raf-sayilari">
            <div>
              <strong>{ist.suAnOkuyan}</strong>şu an okuyor
            </div>
            <div>
              <strong>{ist.bitiren}</strong>bitirdi
            </div>
            <div>
              <strong>{ist.okunacak}</strong>okuyacak
            </div>
            <div>
              <strong>{ist.yarimBirakan}</strong>yarım bıraktı
            </div>
          </div>
          {kitap.suAnOkuyanlar.length > 0 && (
            <p className="not">
              Şu an okuyanlar: {kitap.suAnOkuyanlar.join(', ')}
              {ist.suAnOkuyan > kitap.suAnOkuyanlar.length && ` ve ${ist.suAnOkuyan - kitap.suAnOkuyanlar.length} kişi daha`}
            </p>
          )}

          {kullanici?.rol === 'yonetici' && (
            <p>
              <Link to={`/yonetim/katalog?kitap=${kitap.kitapId}`}>Bu kitabı düzenle →</Link>
            </p>
          )}
        </div>

        <aside className="puan-kutu">
          <div className="buyuk">{kitap.ortalamaPuan == null ? '—' : puanYazi(kitap.ortalamaPuan)}</div>
          <div className="not">
            {kitap.ortalamaPuan == null ? 'Henüz puan yok' : `${ist.reviewSayisi} değerlendirme`}
          </div>
          <div className="dagilim">
            {[5, 4, 3, 2, 1].map((p) => (
              <DagilimSatiri key={p} puan={p} adet={ist.puanDagilimi[p - 1]} enCok={enCok} />
            ))}
          </div>
        </aside>
      </div>

      {kullanici?.rol === 'okuyucu' && (
        <div className="okuma-alani">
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
        </div>
      )}

      {kullanici?.rol === 'yonetici' && (
        <div className="okuma-alani">
          <h3>Öne çıkan review'lar</h3>
          {kitap.oneCikanReviewlar.length === 0 && <p className="not">Metinli review yok.</p>}
          <ul className="liste-sade">
            {kitap.oneCikanReviewlar.map((r) => (
              <li key={r.reviewId} className="kart-satir">
                <div className="satir">
                  <strong>{r.kullaniciAdi}</strong>
                  <span className="yildiz">{yildiz(r.puan)}</span>
                  <span className="not">
                    {tarih(r.olusturmaTarihi)} · ♥ {r.begeniSayisi}
                  </span>
                </div>
                <p className="review-metin">{r.metin}</p>
              </li>
            ))}
          </ul>
          <p className="not">
            Review silmek için: <Link to="/yonetim/moderasyon">Review Moderasyonu</Link>
          </p>
        </div>
      )}
    </section>
  )
}

function DagilimSatiri({ puan, adet, enCok }: { puan: number; adet: number; enCok: number }) {
  return (
    <>
      <span>{puan}★</span>
      <span className="cubuk">
        <span style={{ width: `${(100 * adet) / enCok}%` }} />
      </span>
      <span>{adet}</span>
    </>
  )
}
