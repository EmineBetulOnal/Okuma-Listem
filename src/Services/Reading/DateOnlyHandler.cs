using System.Data;
using Dapper;

namespace OkumaListem.Reading;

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
