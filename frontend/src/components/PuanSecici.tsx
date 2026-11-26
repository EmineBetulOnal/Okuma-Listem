// 1–5 yıldız puan seçici.
export default function PuanSecici({ puan, degisti }: { puan: number; degisti: (p: number) => void }) {
  return (
    <span className="puan-secici" role="radiogroup" aria-label="Puan">
      {[1, 2, 3, 4, 5].map((p) => (
        <button
          key={p}
          type="button"
          role="radio"
          aria-checked={p === puan}
          aria-label={`${p} yıldız`}
          className={p <= puan ? 'dolu' : ''}
          onClick={() => degisti(p)}
        >
          ★
        </button>
      ))}
    </span>
  )
}
