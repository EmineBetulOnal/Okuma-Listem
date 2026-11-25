import type { Rol } from './auth/AuthContext'

export type MenuOgesi = { yol: string; baslik: string; sorumlu: string }

// Ara rapor Bölüm 6'daki menüler. "sorumlu": sayfayı yapacak kişi / issue.
export const menuler: Record<Rol, MenuOgesi[]> = {
  okuyucu: [
    { yol: '/kitap-ara', baslik: 'Kitap Ara', sorumlu: 'Burak · #9' },
    { yol: '/kutuphanem', baslik: 'Kütüphanem', sorumlu: 'Erhan · #12' },
    { yol: '/reviewlarim', baslik: "Review'larım", sorumlu: 'Erhan · #12' },
    { yol: '/listelerim', baslik: 'Okuma Listelerim', sorumlu: 'Erhan · #12' },
    { yol: '/profilim', baslik: 'Profilim', sorumlu: 'Emine Betül · #3' },
    { yol: '/sosyal', baslik: 'Sosyal', sorumlu: 'Emine Betül · #4' },
    { yol: '/onerilerim', baslik: 'Önerilerim', sorumlu: 'Erhan · #14' },
  ],
  yonetici: [
    { yol: '/yonetim/katalog', baslik: 'Katalog Yönetimi', sorumlu: 'Burak · #9' },
    { yol: '/yonetim/moderasyon', baslik: 'Review Moderasyonu', sorumlu: 'Erhan · #13' },
    { yol: '/yonetim/kullanicilar', baslik: 'Kullanıcı Yönetimi', sorumlu: 'Emine Betül · #3' },
    { yol: '/yonetim/istatistik', baslik: 'İstatistik Raporları', sorumlu: 'Burak · #10' },
  ],
}
