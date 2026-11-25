using Dapper;
using OkumaListem.Shared;

var builder = WebApplication.CreateBuilder(args);
builder.AddOkumaDefaults();

var app = builder.Build();
app.MapOkumaDefaults();

var api = app.MapGroup("/api/reading");

// İskelet uç noktası: servisin ayakta ve ortak DB'ye bağlı olduğunu gösterir.
api.MapGet("/ping", async (Db db, CancellationToken ct) =>
{
    await using var conn = await db.OpenAsync(ct);
    var dbTime = await conn.ExecuteScalarAsync<DateTime>("SELECT now()");
    return Results.Ok(new { service = "reading", dbTime });
});

app.Run();
