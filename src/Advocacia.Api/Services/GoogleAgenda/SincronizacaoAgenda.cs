using Advocacia.Api.Data;
using Advocacia.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Advocacia.Api.Services.GoogleAgenda;

/// <summary>
/// Leva os compromissos para o Google Agenda. Falha no Google nunca impede salvar aqui:
/// o compromisso fica pendente e a rotina em segundo plano tenta de novo.
/// </summary>
public class SincronizacaoAgenda(AppDbContext db, IGoogleAgenda google, ILogger<SincronizacaoAgenda> log)
{
    public bool Ligada => google.Configurado;

    /// <summary>Envia um compromisso (criado ou alterado). Devolve o erro, se houve.</summary>
    public async Task<string?> EnviarAsync(int compromissoId, CancellationToken ct)
    {
        if (!google.Configurado) return null;
        var c = await db.Compromissos.Include(x => x.Cliente).Include(x => x.Responsavel)
            .FirstOrDefaultAsync(x => x.Id == compromissoId, ct);
        if (c is null) return null;

        try
        {
            c.GoogleEventoId = await google.SalvarAsync(
                new EventoAgenda(c.Titulo, c.Tipo, c.Inicio, c.Local, c.Observacoes, c.Cliente?.Nome, c.Responsavel?.Nome),
                c.GoogleEventoId, ct);
            c.GoogleSincronizado = true;
            c.GoogleErro = null;
        }
        catch (GoogleAgendaException ex)
        {
            log.LogWarning("Google Agenda: compromisso {Id} não enviado: {Erro}", c.Id, ex.Message);
            c.GoogleSincronizado = false;
            c.GoogleErro = ex.Message;
        }
        await db.SaveChangesAsync(ct);
        return c.GoogleErro;
    }

    /// <summary>Apaga o evento no Google; se não der agora, guarda para tentar depois.</summary>
    public async Task ExcluirAsync(string? eventoId, CancellationToken ct)
    {
        if (eventoId is null) return;
        if (google.Configurado)
        {
            try
            {
                await google.ExcluirAsync(eventoId, ct);
                return;
            }
            catch (GoogleAgendaException ex)
            {
                log.LogWarning("Google Agenda: evento {Evento} não apagado agora: {Erro}", eventoId, ex.Message);
            }
        }
        db.ExclusoesGoogle.Add(new ExclusaoGooglePendente { GoogleEventoId = eventoId, CriadaEm = DateTime.UtcNow });
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Tenta de novo o que ficou pendente (envios e exclusões). Devolve quantos foram enviados.</summary>
    public async Task<int> EnviarPendentesAsync(CancellationToken ct)
    {
        if (!google.Configurado) return 0;

        foreach (var exclusao in await db.ExclusoesGoogle.ToListAsync(ct))
        {
            try
            {
                await google.ExcluirAsync(exclusao.GoogleEventoId, ct);
                db.ExclusoesGoogle.Remove(exclusao);
            }
            catch (GoogleAgendaException) { break; } // Google fora: tenta na próxima rodada
        }
        await db.SaveChangesAsync(ct);

        // Compromissos antigos (mais de 30 dias) não são reenviados.
        var desde = DateTime.UtcNow.AddHours(-3).Date.AddDays(-30);
        var ids = await db.Compromissos.Where(c => !c.GoogleSincronizado && c.Inicio >= desde)
            .OrderBy(c => c.Inicio).Select(c => c.Id).Take(200).ToListAsync(ct);
        var enviados = 0;
        foreach (var id in ids)
        {
            if (await EnviarAsync(id, ct) is not null) break; // mesmo erro para todos: para e tenta depois
            enviados++;
        }
        return enviados;
    }

    /// <summary>Marca todos os compromissos de hoje em diante para envio (primeira configuração).</summary>
    public async Task<int> MarcarFuturosAsync(CancellationToken ct)
    {
        var hoje = DateTime.UtcNow.AddHours(-3).Date;
        return await db.Compromissos.Where(c => c.Inicio >= hoje)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.GoogleSincronizado, false), ct);
    }
}
