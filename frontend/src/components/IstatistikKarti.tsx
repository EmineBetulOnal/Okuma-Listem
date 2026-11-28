import { durumEtiketi, durumlar } from '../api/reading'
import type { Istatistikler } from '../api/social'

// Profil istatistikleri (#4): raflar, review'lar, yıllık hedef ilerlemesi, en çok okunan türler.
export default function IstatistikKarti({ s }: { s: Istatistikler }) {
  const hedef = s.hedef
  return (
    <div className="istatistik">
      <div className="istatistik-kutular">
        {durumlar.map((d) => (
          <div key={d} className="kart-satir kutu">
            <span className="buyuk">{s.raflar[d] ?? 0}</span>
            <span className="not">{durumEtiketi[d]}</span>
          </div>
        ))}
        <div className="kart-satir kutu">
          <span className="buyuk">{s.reviewSayisi}</span>
          <span className="not">
            Review{s.ortalamaPuan !== null && ` · ort. ${s.ortalamaPuan.toFixed(2)}★`}
          </span>
        </div>
      </div>

      <h4>{s.yil} yılı</h4>
      <p>
        {s.yildaBitirilen} kitap bitirildi · {s.yildaOkunanSayfa.toLocaleString('tr-TR')} sayfa
      </p>
      {hedef?.hedefKitap && <Ilerleme etiket="Kitap hedefi" deger={s.yildaBitirilen} hedef={hedef.hedefKitap} />}
      {hedef?.hedefSayfa && <Ilerleme etiket="Sayfa hedefi" deger={s.yildaOkunanSayfa} hedef={hedef.hedefSayfa} />}
      {!hedef && <p className="not">Bu yıl için okuma hedefi yok.</p>}

      {s.enCokOkunanTurler.length > 0 && (
        <>
          <h4>En çok okunan türler</h4>
          <div className="satir">
            {s.enCokOkunanTurler.map((t) => (
              <span key={t.ad} className="etiket">
                {t.ad} <span className="sayi">{t.sayi}</span>
              </span>
            ))}
          </div>
        </>
      )}
    </div>
  )
}

function Ilerleme({ etiket, deger, hedef }: { etiket: string; deger: number; hedef: number }) {
  const yuzde = Math.min(100, Math.round((deger / hedef) * 100))
  return (
    <div className="ilerleme">
      <div className="satir">
        <span>{etiket}</span>
        <span className="sag not">
          {deger.toLocaleString('tr-TR')} / {hedef.toLocaleString('tr-TR')} (%{yuzde})
        </span>
      </div>
      <progress max={hedef} value={Math.min(deger, hedef)} />
    </div>
  )
}
