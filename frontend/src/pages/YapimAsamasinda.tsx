import { useEffect, useState } from 'react'
import { api } from '../api/client'

type Ping = { service: string; dbTime: string }
const servisler = ['identity', 'catalog', 'reading', 'social']

export default function YapimAsamasinda({ baslik, sorumlu }: { baslik: string; sorumlu: string }) {
  const [durum, setDurum] = useState<Record<string, string>>({})

  useEffect(() => {
    servisler.forEach((s) =>
      api<Ping>(`/${s}/ping`)
        .then(() => setDurum((d) => ({ ...d, [s]: 'ayakta' })))
        .catch((e: Error) => setDurum((d) => ({ ...d, [s]: `hata: ${e.message}` }))),
    )
  }, [])

  return (
    <section>
      <h2>{baslik}</h2>
      <p className="not">Bu sayfa henüz yapılmadı ({sorumlu}).</p>
      <h3>Servis durumu</h3>
      <ul>
        {servisler.map((s) => (
          <li key={s}>
            {s}: {durum[s] ?? 'kontrol ediliyor…'}
          </li>
        ))}
      </ul>
    </section>
  )
}
