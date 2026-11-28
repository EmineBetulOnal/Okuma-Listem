using System.Data;
using Dapper;

namespace OkumaListem.Reading;

/// <summary>Servisin Dapper ayarları; Program.cs ve testler aynı ayarla çalışır.</summary>
public static class DapperAyarlari
{
    public static void Uygula()
    {
        // SQL sütunları (kitap_id) C# özelliklerine (KitapId) eşlenir.
        DefaultTypeMap.MatchNamesWithUnderscores = true;
        SqlMapper.AddTypeHandler(new DateOnlyHandler());
    }
}

/// <summary>
/// Dapper DateOnly'yi parametre olarak tanımaz; Npgsql tanır (PostgreSQL "date").
/// Bu handler değeri Npgsql'e olduğu gibi geçirir. Diğer servisler de date sütunu kullanırsa
/// Shared'a taşınabilir.
/// </summary>
public sealed class DateOnlyHandler : SqlMapper.TypeHandler<DateOnly>
{
    public override void SetValue(IDbDataParameter parameter, DateOnly value)
    {
        parameter.DbType = DbType.Date;
        parameter.Value = value;
    }

    public override DateOnly Parse(object value) => value switch
    {
        DateOnly d => d,
        DateTime dt => DateOnly.FromDateTime(dt),
        _ => throw new DataException($"date sütunu DateOnly'ye çevrilemedi: {value.GetType()}"),
    };
}
