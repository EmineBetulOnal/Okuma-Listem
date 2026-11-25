using System.Reflection;
using DbUp;

// Ortak veritabanına db/migrations/*.sql dosyalarını sırayla uygular.
// Çalıştırılmış betikler "schemaversions" tablosunda tutulur; tekrar çalıştırılmaz.
// Bağlantı: ConnectionStrings__OkumaListem ortam değişkeni veya ilk argüman.
var cs = args.FirstOrDefault()
         ?? Environment.GetEnvironmentVariable("ConnectionStrings__OkumaListem")
         ?? "Host=localhost;Port=5432;Database=okuma_listem;Username=okuma;Password=okuma;Gss Encryption Mode=Disable";

EnsureDatabase.For.PostgresqlDatabase(cs);

var upgrader = DeployChanges.To
    .PostgresqlDatabase(cs)
    .WithScriptsEmbeddedInAssembly(Assembly.GetExecutingAssembly(), name => name.EndsWith(".sql"))
    .WithTransactionPerScript()
    .LogToConsole()
    .Build();

var result = upgrader.PerformUpgrade();
if (!result.Successful)
{
    Console.Error.WriteLine($"Migration başarısız: {result.Error}");
    return 1;
}

Console.WriteLine("Migration tamamlandı.");
return 0;
