import type { ReactElement } from 'react'
import { Navigate, Route, Routes } from 'react-router-dom'
import { useAuth } from './auth/AuthContext'
import { menuler } from './menu'
import Layout from './layout/Layout'
import GirisSayfasi from './pages/GirisSayfasi'
import KayitSayfasi from './pages/KayitSayfasi'
import Profilim from './pages/Profilim'
import YapimAsamasinda from './pages/YapimAsamasinda'
import KitapDetay from './pages/KitapDetay'
import Kutuphanem from './pages/okuma/Kutuphanem'
import Reviewlarim from './pages/okuma/Reviewlarim'
import Listelerim from './pages/okuma/Listelerim'
import ListeDetay from './pages/okuma/ListeDetay'
import Moderasyon from './pages/yonetim/Moderasyon'
import Onerilerim from './pages/okuma/Onerilerim'
import KullaniciYonetimi from './pages/yonetim/KullaniciYonetimi'
import KitapAra from './pages/katalog/KitapAra'
import KatalogYonetimi from './pages/yonetim/KatalogYonetimi'
import IstatistikRaporlari from './pages/yonetim/IstatistikRaporlari'
import Sosyal from './pages/sosyal/Sosyal'
import KullaniciProfil from './pages/sosyal/KullaniciProfil'

// Hazır olan menü sayfaları. Burada olmayan menü öğeleri "yapım aşamasında" sayfasını gösterir.
const sayfalar: Record<string, ReactElement> = {
  '/kitap-ara': <KitapAra />,
  '/profilim': <Profilim />,
  '/kutuphanem': <Kutuphanem />,
  '/reviewlarim': <Reviewlarim />,
  '/listelerim': <Listelerim />,
  '/onerilerim': <Onerilerim />,
  '/sosyal': <Sosyal />,
  '/yonetim/moderasyon': <Moderasyon />,
  '/yonetim/kullanicilar': <KullaniciYonetimi />,
  '/yonetim/katalog': <KatalogYonetimi />,
  '/yonetim/istatistik': <IstatistikRaporlari />,
}

export default function App() {
  const { kullanici } = useAuth()

  if (!kullanici) {
    return (
      <Routes>
        <Route path="/giris" element={<GirisSayfasi />} />
        <Route path="/kayit" element={<KayitSayfasi />} />
        <Route path="*" element={<Navigate to="/giris" replace />} />
      </Routes>
    )
  }

  const menu = menuler[kullanici.rol]
  return (
    <Routes>
      <Route element={<Layout menu={menu} />}>
        {menu.map((m) => (
          <Route
            key={m.yol}
            path={m.yol}
            element={sayfalar[m.yol] ?? <YapimAsamasinda baslik={m.baslik} sorumlu={m.sorumlu} />}
          />
        ))}
        {/* Yönetici menüsünde yok; kenar çubuğundaki kullanıcı adından açılır (şifre değiştirmek için). */}
        {!menu.some((m) => m.yol === '/profilim') && <Route path="/profilim" element={<Profilim />} />}
        <Route path="/kitap/:id" element={<KitapDetay />} />
        {kullanici.rol === 'okuyucu' && <Route path="/listelerim/:id" element={<ListeDetay />} />}
        {kullanici.rol === 'okuyucu' && <Route path="/kullanici/:id" element={<KullaniciProfil />} />}
        <Route path="*" element={<Navigate to={menu[0].yol} replace />} />
      </Route>
    </Routes>
  )
}
