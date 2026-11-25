# Okuma Listem

Okuma Listem, okuduğunuz kitapları takip edebileceğiniz, değerlendirebileceğiniz ve size benzer okurlardan kitap önerisi alabileceğiniz bir sosyal okuma platformudur.

## Neler yapabilirsiniz?

- **Kütüphanem:** Her kitabı bir rafa koyun: *Okunacak (TBR)*, *Şu an okunuyor*, *Bitirildi* veya *Yarım bırakıldı (DNF)*.
- **Değerlendirme:** Kitaplara 1–5 arası puan verin, review yazın, başkalarının review'larını beğenin.
- **Okuma listeleri:** Kendi listelerinizi oluşturun, sıralayın, herkese açık ya da gizli yapın.
- **Sosyal:** Diğer okurları takip edin, son okumalarını ve review'larını görün.
- **Öneriler:** İlgilendiğiniz türlerde, size benzer okurların yüksek puan verdiği ve henüz okumadığınız kitaplar skorlanarak önerilir.
- **Profil:** Raflarınızı, yıllık okuma istatistiklerinizi ve ilgi türlerinizi görün.

Yöneticiler kataloğu (kitap, yazar, tür, yayınevi) yönetir, review'ları denetler ve okuma istatistiklerini raporlar.

## Çalıştırma

Gereken tek şey [Docker Desktop](https://www.docker.com/products/docker-desktop/). Depo klasöründe:

```powershell
docker compose -f deploy/docker-compose.yml up --build
```

Uygulama hazır olduğunda tarayıcıda **http://localhost:3000** adresini açın.

Durdurmak için `Ctrl+C`; tüm verileri silip sıfırdan başlamak için:

```powershell
docker compose -f deploy/docker-compose.yml down -v
```

## Proje hakkında

TOBB ETÜ BİL 372 (Veritabanı Sistemleri) dönem projesidir.
Ekip: Burak Bingöl · Emine Betül Önal · Erhan Hıdır Mersin

Geliştiriciler için mimari, iş planı ve geliştirme ortamı: [docs/ROADMAP.md](docs/ROADMAP.md)
