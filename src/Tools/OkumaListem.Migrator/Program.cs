using System.Reflection;
using DbUp;
using DbUp.Engine;

// Ortak veritabanına db/migrations/*.sql dosyalarını sırayla uygular.
// Çalıştırılmış betikler "schemaversions" tablosunda tutulur; tekrar çalıştırılmaz.
// Bağlantı: ConnectionStrings__OkumaListem ortam değişkeni veya ilk argüman.
//
// --bekle: migration UYGULAMAZ; bu imajdaki tüm betikler veritabanında uygulanmış olana kadar
// bekler, sonra 0 ile çıkar. Kubernetes'te servislerin initContainer'ı olarak kullanılır (#5):
// servisler, kendi sürümlerinin migration'ları bitmeden açılmaz.
var bekle = args.Contains("--bekle");
var cs = args.FirstOrDefault(a => !a.StartsWith("--"))
         ?? Environment.GetEnvironmentVariable("ConnectionStrings__OkumaListem")
         ?? "Host=localhost;Port=5432;Database=okuma_listem;Username=okuma;Password=okuma;Gss Encryption Mode=Disable";

UpgradeEngine Motor(bool log)
{
    var b = DeployChanges.To
        .PostgresqlDatabase(cs)
        .WithScriptsEmbeddedInAssembly(Assembly.GetExecutingAssembly(), name => name.EndsWith(".sql"))
        .WithTransactionPerScript();
    return (log ? b.LogToConsole() : b.LogToNowhere()).Build();
}

if (bekle)
{
    var bekleme = TimeSpan.FromSeconds(3);
    while (true)
    {
        try
        {
            var eksik = Motor(log: false).GetScriptsToExecute();
            if (eksik.Count == 0)
            {
                Console.WriteLine("Veritabanı güncel; tüm migration'lar uygulanmış.");
                return 0;
            }
            Console.WriteLine($"Bekleniyor: {eksik.Count} migration henüz uygulanmadı (ilki {eksik[0].Name}).");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Bekleniyor: veritabanına erişilemiyor ({ex.GetBaseException().Message}).");
        }
        await Task.Delay(bekleme);
    }
}

EnsureDatabase.For.PostgresqlDatabase(cs);

var result = Motor(log: true).PerformUpgrade();
if (!result.Successful)
{
    Console.Error.WriteLine($"Migration başarısız: {result.Error}");
    return 1;
}

Console.WriteLine("Migration tamamlandı.");
return 0;
