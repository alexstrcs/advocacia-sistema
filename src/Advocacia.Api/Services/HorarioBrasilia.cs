namespace Advocacia.Api.Services;

/// <summary>Data e hora locais do escritório (Brasília). A agenda guarda horários locais, sem fuso.</summary>
public static class HorarioBrasilia
{
    private static readonly TimeZoneInfo Fuso = Carregar();

    public static DateTime Agora(this TimeProvider relogio) =>
        TimeZoneInfo.ConvertTime(relogio.GetUtcNow(), Fuso).DateTime;

    public static DateOnly Hoje(this TimeProvider relogio) => DateOnly.FromDateTime(relogio.Agora());

    private static TimeZoneInfo Carregar()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo"); }
        catch (TimeZoneNotFoundException) { return TimeZoneInfo.CreateCustomTimeZone("BRT", TimeSpan.FromHours(-3), "BRT", "BRT"); }
    }
}
