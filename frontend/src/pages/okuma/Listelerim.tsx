import { useEffect, useState, type FormEvent } from 'react'
import { Link } from 'react-router-dom'
import { listelerim, listeOlustur, type ListeOzet } from '../../api/reading'

// Okuma Listelerim (#12): listelerim + yeni liste oluştur.
export default function Listelerim() {
  const [listeler, setListeler] = useState<ListeOzet[] | null>(null)
  const [ad, setAd] = useState('')
  const [aciklama, setAciklama] = useState('')
  const [gizli, setGizli] = useState(false)
  const [hata, setHata] = useState<string | null>(null)

  useEffect(() => {
    listelerim().then(setListeler).catch((e: Error) => setHata(e.message))
  }, [])

  const olustur = async (e: FormEvent) => {
    e.preventDefault()
    setHata(null)
    try {
      const yeni = await listeOlustur({ ad, aciklama: aciklama.trim() || null, gizli })
      setListeler((ls) => [yeni, ...(ls ?? [])])
      setAd('')
      setAciklama('')
      setGizli(false)
    } catch (err) {
      setHata((err as Error).message)
    }
  }

  return (
    <section>
      <h2>Okuma Listelerim</h2>

      <form className="kart yatay-form" onSubmit={olustur}>
        <h3>Yeni liste</h3>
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
          Gizli (yalnızca ben görürüm)
        </label>
        <button type="submit">Oluştur</button>
      </form>

      {hata && <p className="hata">{hata}</p>}
      {listeler === null && !hata && <p className="not">Yükleniyor…</p>}
      {listeler?.length === 0 && <p className="not">Henüz listen yok.</p>}

      <ul className="liste-sade">
        {listeler?.map((l) => (
          <li key={l.listeId} className="kart-satir">
            <div className="satir">
              <Link to={`/listelerim/${l.listeId}`}>
                <strong>{l.ad}</strong>
              </Link>
              {l.gizli && <span className="etiket">Gizli</span>}
              <span className="not">{l.kitapSayisi} kitap</span>
            </div>
            {l.aciklama && <p className="not">{l.aciklama}</p>}
          </li>
        ))}
      </ul>
    </section>
  )
}
