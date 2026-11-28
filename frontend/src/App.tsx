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
import KullaniciYonetimi from './pages/yonetim/KullaniciYonetimi'

// Hazır olan menü sayfaları. Burada olmayan menü öğeleri "yapım aşamasında" sayfasını gösterir.
const sayfalar: Record<string, ReactElement> = {
  '/profilim': <Profilim />,
  '/yonetim/kullanicilar': <KullaniciYonetimi />,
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
        <Route path="*" element={<Navigate to={menu[0].yol} replace />} />
      </Route>
    </Routes>
  )
}
