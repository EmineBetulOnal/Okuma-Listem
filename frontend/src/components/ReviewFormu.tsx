import { useState, type FormEvent } from 'react'
import { reviewKaydet, type Review } from '../api/reading'
import PuanSecici from './PuanSecici'

type Props = {
  kitapId: number
  mevcut?: Review | null
  kaydedildi: (r: Review) => void
  iptal?: () => void
}

// Review yaz / düzenle. Aynı kitaba ikinci kez yazmak mevcut review'u günceller.
export default function ReviewFormu({ kitapId, mevcut, kaydedildi, iptal }: Props) {
  const [puan, setPuan] = useState(mevcut?.puan ?? 0)
  const [metin, setMetin] = useState(mevcut?.metin ?? '')
  const [hata, setHata] = useState<string | null>(null)
  const [gonderiliyor, setGonderiliyor] = useState(false)

  const gonder = async (e: FormEvent) => {
    e.preventDefault()
    if (puan < 1) return setHata('Bir puan seç.')
    setGonderiliyor(true)
    setHata(null)
    try {
      kaydedildi(await reviewKaydet(kitapId, puan, metin.trim() || null))
    } catch (err) {
      setHata((err as Error).message)
    } finally {
      setGonderiliyor(false)
    }
  }

  return (
    <form className="review-formu" onSubmit={gonder}>
      <PuanSecici puan={puan} degisti={setPuan} />
      <textarea
        value={metin}
        onChange={(e) => setMetin(e.target.value)}
        maxLength={5000}
        rows={4}
        placeholder="Düşüncelerin (isteğe bağlı)"
      />
      {hata && <p className="hata">{hata}</p>}
      <div className="satir">
        <button type="submit" disabled={gonderiliyor}>
          {mevcut ? 'Güncelle' : 'Kaydet'}
        </button>
        {iptal && (
          <button type="button" className="ikincil" onClick={iptal}>
            Vazgeç
          </button>
        )}
      </div>
    </form>
  )
}
