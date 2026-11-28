import { useState } from 'react'
import { takibiBirak, takipEt } from '../api/social'

// Takip et / bırak. Sunucu idempotent: tekrar basılması hata vermez.
export default function TakipButonu({
  kullaniciId,
  takipEdiyorum,
  onDegisti,
}: {
  kullaniciId: number
  takipEdiyorum: boolean
  onDegisti: (takipEdiyorum: boolean) => void
}) {
  const [bekliyor, setBekliyor] = useState(false)
  const [hata, setHata] = useState<string | null>(null)

  const tikla = async () => {
    setBekliyor(true)
    setHata(null)
    try {
      await (takipEdiyorum ? takibiBirak(kullaniciId) : takipEt(kullaniciId))
      onDegisti(!takipEdiyorum)
    } catch (err) {
      setHata((err as Error).message)
    } finally {
      setBekliyor(false)
    }
  }

  return (
    <>
      <button className={takipEdiyorum ? 'ikincil' : ''} onClick={tikla} disabled={bekliyor}>
        {takipEdiyorum ? 'Takibi bırak' : 'Takip et'}
      </button>
      {hata && <span className="hata">{hata}</span>}
    </>
  )
}
