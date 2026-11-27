import { useEffect, useState, type FormEvent } from 'react'
import { listelerim, listeyeEkle, type ListeOzet } from '../api/reading'

// Kitabı okuyucunun listelerinden birine, istenen sıraya ekler (boş = sona).
// Kitap rafta yoksa sunucu onu "Okunacak" rafına da ekler (#13). Kitap detay sayfasında (#9) kullanılır.
export default function ListeyeEkle({ kitapId, eklendi }: { kitapId: number; eklendi?: () => void }) {
  const [listeler, setListeler] = useState<ListeOzet[]>([])
  const [listeId, setListeId] = useState('')
  const [sira, setSira] = useState('')
  const [mesaj, setMesaj] = useState<string | null>(null)

  useEffect(() => {
    listelerim().then(setListeler).catch(() => setListeler([]))
  }, [])

  const secili = listeler.find((x) => x.listeId === Number(listeId))

  const ekle = async (e: FormEvent) => {
    e.preventDefault()
    if (!secili) return
    try {
      const s = await listeyeEkle(secili.listeId, kitapId, sira ? Number(sira) : undefined)
      setMesaj(
        `"${secili.ad}" listesine ${s.sira}. sıraya eklendi.` +
          (s.rafaEklendi ? ' Kitap "Okunacak" rafına da eklendi.' : ''),
      )
      setListeler((ls) => ls.map((l) => (l.listeId === secili.listeId ? { ...l, kitapSayisi: l.kitapSayisi + 1 } : l)))
      setListeId('')
      setSira('')
      eklendi?.()
    } catch (err) {
      setMesaj((err as Error).message)
    }
  }

  if (listeler.length === 0) return null
  return (
    <form className="listeye-ekle satir" onSubmit={ekle}>
      <select value={listeId} onChange={(e) => setListeId(e.target.value)} aria-label="Liste">
        <option value="">Listeye ekle…</option>
        {listeler.map((l) => (
          <option key={l.listeId} value={l.listeId}>
            {l.ad}
          </option>
        ))}
      </select>
      {secili && (
        <>
          <input
            type="number"
            min={1}
            max={secili.kitapSayisi + 1}
            value={sira}
            onChange={(e) => setSira(e.target.value)}
            placeholder={`Sıra (sona: ${secili.kitapSayisi + 1})`}
            aria-label="Sıra"
            style={{ width: '9rem' }}
          />
          <button type="submit">Ekle</button>
        </>
      )}
      {mesaj && <span className="not">{mesaj}</span>}
    </form>
  )
}
