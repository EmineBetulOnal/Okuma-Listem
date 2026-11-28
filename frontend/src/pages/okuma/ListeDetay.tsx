import { useCallback, useEffect, useState, type FormEvent } from 'react'
import { Link, useNavigate, useParams } from 'react-router-dom'
import {
  liste as listeGetir,
  listedenCikar,
  listeGuncelle,
  listeSil,
  listeyiSirala,
  type ListeKitabi,
  type ListeOzet,
} from '../../api/reading'

// Okuma listesi detayı (#12): kitaplar sırayla; sahibi düzenler, sıralar, kitap çıkarır.
// Kitaplar listeye kitap detay sayfasından eklenir (ListeyeEkle bileşeni).
export default function ListeDetay() {
  const listeId = Number(useParams().id)
  const navigate = useNavigate()
  const [liste, setListe] = useState<ListeOzet | null>(null)
  const [kitaplar, setKitaplar] = useState<ListeKitabi[]>([])
  const [duzenleniyor, setDuzenleniyor] = useState(false)
  const [hata, setHata] = useState<string | null>(null)

  const yukle = useCallback(
    () =>
      listeGetir(listeId)
        .then((d) => {
          setListe(d.liste)
          setKitaplar(d.kitaplar)
        })
        .catch((e: Error) => setHata(e.message)),
    [listeId],
  )
  useEffect(() => {
    yukle()
  }, [yukle])

  const calistir = async (is: () => Promise<unknown>) => {
    setHata(null)
    try {
      await is()
    } catch (err) {
      setHata((err as Error).message)
      yukle() // sunucudaki duruma dön
    }
  }

  // Yukarı/aşağı taşı: önce ekranda güncelle, sonra yeni sırayı sunucuya gönder.
  const tasi = (i: number, yon: -1 | 1) => {
    const j = i + yon
    if (j < 0 || j >= kitaplar.length) return
    const yeni = [...kitaplar]
    ;[yeni[i], yeni[j]] = [yeni[j], yeni[i]]
    setKitaplar(yeni.map((k, n) => ({ ...k, sira: n + 1 })))
    calistir(() => listeyiSirala(listeId, yeni.map((k) => k.kitapId)))
  }

  const cikar = (k: ListeKitabi) =>
    calistir(async () => {
      await listedenCikar(listeId, k.kitapId)
      await yukle()
    })

  const sil = () => {
    if (!liste || !confirm(`"${liste.ad}" listesi silinsin mi?`)) return
    calistir(async () => {
      await listeSil(listeId)
      navigate('/listelerim')
    })
  }

  if (!liste) return <section>{hata ? <p className="hata">{hata}</p> : <p className="not">Yükleniyor…</p>}</section>

  return (
    <section>
      <p>
        <Link to="/listelerim">← Listelerim</Link>
      </p>

      {duzenleniyor ? (
        <ListeFormu
          liste={liste}
          kaydet={(istek) =>
            calistir(async () => {
              setListe(await listeGuncelle(listeId, istek))
              setDuzenleniyor(false)
            })
          }
          iptal={() => setDuzenleniyor(false)}
        />
      ) : (
        <>
          <h2>
            {liste.ad} {liste.gizli && <span className="etiket">Gizli</span>}
          </h2>
          {liste.aciklama && <p>{liste.aciklama}</p>}
          <p className="not">
            {liste.sahipKullaniciAdi} · {liste.kitapSayisi} kitap
          </p>
          {liste.benim && (
            <div className="satir">
              <button className="ikincil" onClick={() => setDuzenleniyor(true)}>
                Düzenle
              </button>
              <button className="ikincil tehlike" onClick={sil}>
                Listeyi sil
              </button>
            </div>
          )}
        </>
      )}

      {hata && <p className="hata">{hata}</p>}
      {kitaplar.length === 0 && <p className="not">Listede kitap yok. Kitap detay sayfasından ekleyebilirsin.</p>}

      <ol className="liste-sade sirali">
        {kitaplar.map((k, i) => (
          <li key={k.kitapId} className="kart-satir satir">
            <span className="sira">{k.sira}</span>
            <Link to={`/kitap/${k.kitapId}`}>{k.baslik}</Link>
            <span className="not">{k.ortalamaPuan?.toFixed(2) ?? ''}</span>
            {liste.benim && (
              <span className="sag">
                <button className="ikincil" disabled={i === 0} onClick={() => tasi(i, -1)} aria-label="Yukarı taşı">
                  ↑
                </button>
                <button className="ikincil" disabled={i === kitaplar.length - 1} onClick={() => tasi(i, 1)} aria-label="Aşağı taşı">
                  ↓
                </button>
                <button className="ikincil tehlike" onClick={() => cikar(k)}>
                  Çıkar
                </button>
              </span>
            )}
          </li>
        ))}
      </ol>
    </section>
  )
}

function ListeFormu({
  liste,
  kaydet,
  iptal,
}: {
  liste: ListeOzet
  kaydet: (istek: { ad: string; aciklama: string | null; gizli: boolean }) => void
  iptal: () => void
}) {
  const [ad, setAd] = useState(liste.ad)
  const [aciklama, setAciklama] = useState(liste.aciklama ?? '')
  const [gizli, setGizli] = useState(liste.gizli)

  const gonder = (e: FormEvent) => {
    e.preventDefault()
    kaydet({ ad, aciklama: aciklama.trim() || null, gizli })
  }

  return (
    <form className="kart yatay-form" onSubmit={gonder}>
      <label>
        Ad
        <input value={ad} onChange={(e) => setAd(e.target.value)} maxLength={100} required />
      </label>
      <label>
        Açıklama
        <input value={aciklama} onChange={(e) => setAciklama(e.target.value)} maxLength={1000} />
      </label>
      <label className="onay">
        <input type="checkbox" checked={gizli} onChange={(e) => setGizli(e.target.checked)} />
        Gizli
      </label>
      <div className="satir">
        <button type="submit">Kaydet</button>
        <button type="button" className="ikincil" onClick={iptal}>
          Vazgeç
        </button>
      </div>
    </form>
  )
}
