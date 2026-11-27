using OkumaListem.Shared;
using OkumaListem.Worker;

// Arka plan işleri (#15): okuma.events olaylarını tüketir, Oneri_MV'yi yeniler.
var builder = Host.CreateApplicationBuilder(args);
builder.AddOkumaVeritabani();
builder.AddOkumaOlaylari(aktarici: false); // yalnızca tüketir; olay kutusunu servisler aktarır

builder.Services.Configure<OneriAyarlari>(builder.Configuration.GetSection("Oneri"));
builder.Services.AddSingleton<IOneriYenileyici, OneriMvYenileyici>();
builder.Services.AddHostedService<OneriTuketici>();

builder.Build().Run();
