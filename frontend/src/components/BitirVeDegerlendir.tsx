import { useState, type FormEvent } from 'react'
import { bitirVeDegerlendir, type RafKaydi, type Review } from '../api/reading'
import PuanSecici from './PuanSecici'

type Props = {
  kitapId: number
  bitti: (sonuc: { raf: RafKaydi; review: Review }) => void
  iptal: () => void
}

// "Bitirdim" formu (#13): kitabı bitirildi rafına taşır ve review'u kaydeder; ikisi tek
// transaction'dır, biri başarısız olursa hiçbiri kaydedilmez.
export default function BitirVeDegerlendir({ kitapId, bitti, iptal }: Props) {
  const [puan, setPuan] = useState(0)
  const [metin, setMetin] = useState('')
  const [bitis, setBitis] = useState(() => new Date().toLocaleDateString('sv-SE')) // YYYY-MM-DD, yerel gün
  const [hata, setHata] = useState<string | null>(null)
  const [gonderiliyor, setGonderiliyor] = useState(false)

  const gonder = async (e: FormEvent) => {
    e.preventDefault()
    if (puan < 1) return setHata('Bir puan seç.')
    setGonderiliyor(true)
    setHata(null)
    try {
      bitti(await bitirVeDegerlendir(kitapId, puan, metin.trim() || null, bitis))
    } catch (err) {
      setHata((err as Error).message)
    } finally {
      setGonderiliyor(false)
    }
  }

  return (
    <form className="review-formu" onSubmit={gonder}>
      <strong>Bitirdim ve değerlendiriyorum</strong>
      <PuanSecici puan={puan} degisti={setPuan} />
      <textarea
        value={metin}
        onChange={(e) => setMetin(e.target.value)}
        maxLength={5000}
        rows={3}
        placeholder="Düşüncelerin (isteğe bağlı)"
      />
      <label className="satir">
        Bitiş tarihi
        <input type="date" value={bitis} onChange={(e) => setBitis(e.target.value)} required />
      </label>
      {hata && <p className="hata">{hata}</p>}
      <div className="satir">
        <button type="submit" disabled={gonderiliyor}>
          Kaydet
        </button>
        <button type="button" className="ikincil" onClick={iptal}>
          Vazgeç
        </button>
      </div>
    </form>
  )
}
