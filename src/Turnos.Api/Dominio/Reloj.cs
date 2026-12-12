namespace Turnos.Api.Dominio;

/// <summary>
/// Hora local del consultorio. Los turnos se guardan en hora local
/// (así los piensa la gente), así que "ahora" también tiene que serlo.
/// </summary>
public sealed class Reloj(TimeProvider tiempo, IConfiguration configuracion)
{
    private readonly TimeZoneInfo _zona = ResolverZona(configuracion["Consultorio:ZonaHoraria"]);

    public DateTime AhoraLocal()
    {
        var local = TimeZoneInfo.ConvertTime(tiempo.GetUtcNow(), _zona);
        // Sin segundos, igual que las columnas DATETIME2(0).
        return new DateTime(local.Year, local.Month, local.Day, local.Hour, local.Minute, local.Second, DateTimeKind.Unspecified);
    }

    private static TimeZoneInfo ResolverZona(string? id)
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(id ?? "America/Argentina/Buenos_Aires");
        }
        catch (TimeZoneNotFoundException)
        {
            // Imágenes mínimas sin tzdata: Argentina no usa horario de verano.
            return TimeZoneInfo.CreateCustomTimeZone("ART", TimeSpan.FromHours(-3), "Argentina", "Argentina");
        }
    }
}
