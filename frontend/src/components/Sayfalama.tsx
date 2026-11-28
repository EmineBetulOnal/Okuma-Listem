// Basit sayfa gezgini: ‹ Önceki · n / N · Sonraki ›
export default function Sayfalama({
  sayfa,
  toplam,
  boyut,
  degistir,
}: {
  sayfa: number
  toplam: number
  boyut: number
  degistir: (sayfa: number) => void
}) {
  const sayfaSayisi = Math.max(1, Math.ceil(toplam / boyut))
  if (sayfaSayisi <= 1) return null
  return (
    <div className="satir" style={{ marginTop: '1rem' }}>
      <button className="ikincil" disabled={sayfa <= 1} onClick={() => degistir(sayfa - 1)}>
        ‹ Önceki
      </button>
      <span className="not">
        {sayfa} / {sayfaSayisi}
      </span>
      <button className="ikincil" disabled={sayfa >= sayfaSayisi} onClick={() => degistir(sayfa + 1)}>
        Sonraki ›
      </button>
    </div>
  )
}
