import { useEffect, useState } from 'react'
import { durumEtiketi, durumlar, rafaKoy, rafKaydi, raftanCikar, type Durum } from '../api/reading'

// Bir kitabın okuyucunun rafındaki durumu: rafa ekle / durumu değiştir / raftan çıkar.
// Kitap detay sayfasında (#9) kullanılmak üzere.
export default function RafDurumu({ kitapId }: { kitapId: number }) {
  const [durum, setDurum] = useState<Durum | null | undefined>(undefined) // undefined = yükleniyor
  const [hata, setHata] = useState<string | null>(null)

  useEffect(() => {
    rafKaydi(kitapId)
      .then((k) => setDurum(k.durum))
      .catch(() => setDurum(null)) // 404: rafta değil
  }, [kitapId])

  const degistir = async (yeni: string) => {
    setHata(null)
    try {
      if (yeni === '') {
        await raftanCikar(kitapId)
        setDurum(null)
      } else {
        setDurum((await rafaKoy(kitapId, yeni as Durum)).durum)
      }
    } catch (err) {
      setHata((err as Error).message)
    }
  }

  if (durum === undefined) return null
  return (
    <span className="raf-durumu">
      <select value={durum ?? ''} onChange={(e) => degistir(e.target.value)} aria-label="Raf">
        <option value="">{durum ? 'Raftan çıkar' : 'Rafa ekle…'}</option>
        {durumlar.map((d) => (
          <option key={d} value={d}>
            {durumEtiketi[d]}
          </option>
        ))}
      </select>
      {hata && <span className="hata">{hata}</span>}
    </span>
  )
}
