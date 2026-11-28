using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Npgsql;
using OkumaListem.Shared.Olaylar;

namespace OkumaListem.Shared;

public static class ServiceDefaults
{
    public const string ConnectionStringName = "OkumaListem";

    /// <summary>Her servisin Program.cs'inde çağrılır: DB, JWT doğrulama, health check, ProblemDetails, OpenAPI.</summary>
    public static WebApplicationBuilder AddOkumaDefaults(this WebApplicationBuilder builder)
    {
        builder.AddOkumaVeritabani();

        builder.Services.AddProblemDetails();
        builder.AddOkumaKimlik();
        builder.Services.AddOpenApi();
        builder.Services.AddHealthChecks()
            .AddCheck<DbHealthCheck>("postgres", tags: ["ready"]);

        return builder;
    }

    /// <summary>Ortak PostgreSQL bağlantısı: NpgsqlDataSource + <see cref="Db"/> (servisler ve worker).</summary>
    public static IHostApplicationBuilder AddOkumaVeritabani(this IHostApplicationBuilder builder)
    {
        var cs = builder.Configuration.GetConnectionString(ConnectionStringName)
                 ?? throw new InvalidOperationException(
                     $"ConnectionStrings:{ConnectionStringName} tanımlı değil.");

        builder.Services.AddSingleton(NpgsqlDataSource.Create(cs));
        builder.Services.AddSingleton<Db>();
        return builder;
    }

    /// <summary>
    /// Olay altyapısı (#15): RabbitMQ bağlantısı ve olay kutusu aktarıcısı. Olay yazan her servis
    /// (reading, social) çağırır; olaylar transaction içinde <see cref="OlayKutusu.EkleAsync"/> ile yazılır.
    /// <paramref name="aktarici"/> false: yalnızca bağlantı (worker gibi yalnızca tüketen uygulamalar).
    /// </summary>
    public static IHostApplicationBuilder AddOkumaOlaylari(this IHostApplicationBuilder builder, bool aktarici = true)
    {
        builder.Services.AddSingleton<RabbitBaglantisi>();
        if (aktarici)
            builder.Services.AddHostedService<OutboxAktarici>();
        return builder;
    }

    /// <summary>/health/live (süreç ayakta) ve /health/ready (DB erişilebilir) uç noktaları + OpenAPI.</summary>
    public static WebApplication MapOkumaDefaults(this WebApplication app)
    {
        app.UseExceptionHandler();
        app.UseStatusCodePages();
        app.UseAuthentication();
        app.UseAuthorization();

        app.MapHealthChecks("/health/live", new() { Predicate = _ => false });
        app.MapHealthChecks("/health/ready", new() { Predicate = c => c.Tags.Contains("ready") });

        if (app.Environment.IsDevelopment())
            app.MapOpenApi();

        return app;
    }
}

internal sealed class DbHealthCheck(NpgsqlDataSource dataSource) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default)
    {
        try
        {
            await using var cmd = dataSource.CreateCommand("SELECT 1");
            await cmd.ExecuteScalarAsync(ct);
            return HealthCheckResult.Healthy();
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("PostgreSQL erişilemiyor", ex);
        }
    }
}
