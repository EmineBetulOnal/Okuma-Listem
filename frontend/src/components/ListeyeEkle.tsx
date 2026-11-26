import { useEffect, useState } from 'react'
import { listelerim, listeyeEkle, type ListeOzet } from '../api/reading'

// Kitabı okuyucunun listelerinden birine ekler. Kitap detay sayfasında (#9) kullanılmak üzere.
export default function ListeyeEkle({ kitapId }: { kitapId: number }) {
  const [listeler, setListeler] = useState<ListeOzet[]>([])
  const [mesaj, setMesaj] = useState<string | null>(null)

  useEffect(() => {
    listelerim().then(setListeler).catch(() => setListeler([]))
  }, [])

  const ekle = async (listeId: string) => {
    if (!listeId) return
    const l = listeler.find((x) => x.listeId === Number(listeId))
    try {
      await listeyeEkle(Number(listeId), kitapId)
      setMesaj(`"${l?.ad}" listesine eklendi.`)
    } catch (err) {
      setMesaj((err as Error).message)
    }
  }

  if (listeler.length === 0) return null
  return (
    <span className="listeye-ekle">
      <select value="" onChange={(e) => ekle(e.target.value)} aria-label="Listeye ekle">
        <option value="">Listeye ekle…</option>
        {listeler.map((l) => (
          <option key={l.listeId} value={l.listeId}>
            {l.ad}
          </option>
        ))}
      </select>
      {mesaj && <span className="not">{mesaj}</span>}
    </span>
  )
}
