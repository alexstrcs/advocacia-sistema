using Advocacia.Api.Services.DataJud;
using Advocacia.Api.Services.GoogleAgenda;
using Microsoft.Extensions.Options;

namespace Advocacia.Api.Services;

/// <summary>
/// A cada 10 minutos: faz o backup do dia (se ainda não fez), reenvia ao Google Agenda o que ficou pendente e, uma vez por dia
/// (a partir da hora configurada), consulta no DataJud os andamentos dos processos ativos.
/// </summary>
public class RotinasEmSegundoPlano(
    IServiceScopeFactory escopos, IOptions<DataJudOptions> datajud, TimeProvider relogio, ILogger<RotinasEmSegundoPlano> log)
    : BackgroundService
{
    private static readonly TimeSpan Intervalo = TimeSpan.FromMinutes(10);

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        await Task.Delay(TimeSpan.FromSeconds(20), relogio, ct); // deixa o sistema terminar de subir
        while (!ct.IsCancellationRequested)
        {
            await Rodar("Backup", async s => await s.GetRequiredService<BackupBanco>().FazerSeAindaNaoFezHojeAsync(ct));
            await Rodar("Google Agenda", async s =>
            {
                var agenda = s.GetRequiredService<SincronizacaoAgenda>();
                await agenda.EnviarPendentesAsync(ct);
                await agenda.ReceberAsync(ct); // o que foi marcado ou mudado direto no Google
            });
            if (datajud.Value.ConsultaAutomatica)
                await Rodar("DataJud", async s =>
                {
                    if (InicioDoDiaSeJaDeuAHora() is { } inicioDoDia)
                        await s.GetRequiredService<AndamentosService>().AtualizarTodosAsync(ct, naoConsultadosDesde: inicioDoDia);
                });
            await Task.Delay(Intervalo, relogio, ct);
        }
    }

    /// <summary>Se já passou da hora da consulta diária, devolve o início do dia (UTC): consulta quem não foi consultado hoje.</summary>
    private DateTime? InicioDoDiaSeJaDeuAHora()
    {
        var agora = relogio.Agora();
        if (agora.Hour < datajud.Value.HoraConsulta) return null;
        return relogio.GetUtcNow().UtcDateTime - agora.TimeOfDay;
    }

    private async Task Rodar(string nome, Func<IServiceProvider, Task> acao)
    {
        try
        {
            await using var escopo = escopos.CreateAsyncScope();
            await acao(escopo.ServiceProvider);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            log.LogError(ex, "Rotina {Rotina} falhou; tenta de novo em {Minutos} minutos.", nome, Intervalo.TotalMinutes);
        }
    }
}
