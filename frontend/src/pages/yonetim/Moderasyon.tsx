import { useCallback, useEffect, useState, type FormEvent } from 'react'
import { tarih, yildiz } from '../../api/reading'
import { moderasyonlaSil, moderasyonReviewlari, type ModerasyonReview, type ModerasyonSayfasi } from '../../api/yonetim'

// Yönetici: Review Moderasyonu (#13). Review'ları kitap / kullanıcı / metne göre arar, puana göre
// filtreler, uygunsuz olanları siler. Silme; beğeniler + review + kitabın ortalama puanı tek transaction'dır.
export default function Moderasyon() {
  const [aramaKutusu, setAramaKutusu] = useState('')
  const [ara, setAra] = useState('')
  const [puan, setPuan] = useState(0)
  const [sayfa, setSayfa] = useState(1)
  const [veri, setVeri] = useState<ModerasyonSayfasi | null>(null)
  const [hata, setHata] = useState<string | null>(null)
  const [mesaj, setMesaj] = useState<string | null>(null)

  const yukle = useCallback(() => {
    setHata(null)
    moderasyonReviewlari({ ara, puan: puan || undefined, sayfa })
      .then(setVeri)
      .catch((e: Error) => setHata(e.message))
  }, [ara, puan, sayfa])
  useEffect(() => {
    yukle()
  }, [yukle])

  const aramaYap = (e: FormEvent) => {
    e.preventDefault()
    setSayfa(1)
    setAra(aramaKutusu.trim())
  }

  const sil = async (r: ModerasyonReview) => {
    if (!confirm(`${r.kullaniciAdi} kullanıcısının "${r.baslik}" review'u silinsin mi? Bu işlem geri alınamaz.`)) return
    setMesaj(null)
    try {
      const s = await moderasyonlaSil(r.reviewId)
      setMesaj(
        `Review silindi (${s.silinenBegeni} beğeni ile). "${r.baslik}" yeni ortalama: ${
          s.ortalamaPuan?.toFixed(2) ?? 'puan yok'
        }.`,
      )
      // Son sayfadaki son satır silindiyse bir önceki sayfaya dön.
      if (veri && veri.reviewlar.length === 1 && sayfa > 1) setSayfa(sayfa - 1)
      else yukle()
    } catch (err) {
      setHata((err as Error).message)
    }
  }

  const sayfaSayisi = veri ? Math.max(1, Math.ceil(veri.toplam / veri.sayfaBoyutu)) : 1

  return (
    <section>
      <h2>Review Moderasyonu</h2>

      <form className="satir" onSubmit={aramaYap} style={{ marginBottom: '1rem' }}>
        <input
          value={aramaKutusu}
          onChange={(e) => setAramaKutusu(e.target.value)}
          placeholder="Kitap, kullanıcı veya metin ara"
          style={{ minWidth: '18rem' }}
        />
        <select
          value={puan}
          onChange={(e) => {
            setSayfa(1)
            setPuan(Number(e.target.value))
          }}
          aria-label="Puan"
        >
          <option value={0}>Tüm puanlar</option>
          {[1, 2, 3, 4, 5].map((p) => (
            <option key={p} value={p}>
              {p} yıldız
            </option>
          ))}
        </select>
        <button type="submit">Ara</button>
        {veri && <span className="not">{veri.toplam} review</span>}
      </form>

      {hata && <p className="hata">{hata}</p>}
      {mesaj && <p className="not">{mesaj}</p>}
      {veri === null && !hata && <p className="not">Yükleniyor…</p>}
      {veri?.reviewlar.length === 0 && <p className="not">Aramaya uyan review yok.</p>}

      <ul className="liste-sade">
        {veri?.reviewlar.map((r) => (
          <li key={r.reviewId} className="kart-satir">
            <div className="satir">
              <strong>{r.baslik}</strong>
              <span className="yildiz">{yildiz(r.puan)}</span>
              <span className="not">
                {r.kullaniciAdi} · {tarih(r.olusturmaTarihi)} · ♥ {r.begeniSayisi}
              </span>
              <span className="sag">
                <button className="ikincil tehlike" onClick={() => sil(r)}>
                  Sil
                </button>
              </span>
            </div>
            {r.metin ? <p className="review-metin">{r.metin}</p> : <p className="not">Yalnızca puan verilmiş.</p>}
          </li>
        ))}
      </ul>

      {veri && sayfaSayisi > 1 && (
        <div className="satir">
          <button className="ikincil" disabled={sayfa <= 1} onClick={() => setSayfa(sayfa - 1)}>
            ‹ Önceki
          </button>
          <span className="not">
            {sayfa} / {sayfaSayisi}
          </span>
          <button className="ikincil" disabled={sayfa >= sayfaSayisi} onClick={() => setSayfa(sayfa + 1)}>
            Sonraki ›
          </button>
        </div>
      )}
    </section>
  )
}
