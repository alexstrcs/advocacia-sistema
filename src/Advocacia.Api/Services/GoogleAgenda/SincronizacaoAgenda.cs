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

    /// <summary>
    /// Traz o que foi feito direto no Google Agenda (de 30 dias atrás até um ano à frente):
    /// evento novo vira compromisso do tipo "Outro"; mudança de título, data, hora, local ou descrição é copiada;
    /// evento apagado lá sai daqui se tiver nascido no Google. Compromisso criado aqui e apagado lá é recriado
    /// (proteção contra apagar prazo sem querer). Mudança feita aqui que ainda não foi enviada vale mais que a de lá.
    /// Devolve quantos compromissos foram criados, alterados ou excluídos.
    /// </summary>
    public async Task<int> ReceberAsync(CancellationToken ct)
    {
        if (!google.Configurado) return 0;
        var hoje = DateTime.UtcNow.AddHours(-3).Date;
        var (de, ate) = (hoje.AddDays(-30), hoje.AddDays(366));
        var noGoogle = (await google.ListarAsync(de, ate, ct))
            .GroupBy(e => e.Id).ToDictionary(g => g.Key, g => g.Last());

        var aExcluir = (await db.ExclusoesGoogle.Select(x => x.GoogleEventoId).ToListAsync(ct)).ToHashSet();
        var ligados = await db.Compromissos.Include(c => c.Cliente).Include(c => c.Responsavel)
            .Where(c => c.GoogleEventoId != null).ToListAsync(ct);
        var conhecidos = ligados.Select(c => c.GoogleEventoId!).ToHashSet();
        var mudancas = 0;

        foreach (var c in ligados)
        {
            if (!c.GoogleSincronizado) continue; // alteração daqui ainda não foi para o Google
            noGoogle.TryGetValue(c.GoogleEventoId!, out var ev);
            var apagado = ev?.Cancelado ?? (c.Inicio > de.AddDays(1) && c.Inicio < ate.AddDays(-1));
            if (apagado)
            {
                if (c.CriadoNoGoogle) db.Compromissos.Remove(c);
                else
                {
                    log.LogInformation("Google Agenda: evento do compromisso {Id} apagado lá; será recriado.", c.Id);
                    c.GoogleEventoId = null;
                    c.GoogleSincronizado = false;
                }
                mudancas++;
                continue;
            }
            if (ev is null) continue; // fora do período consultado

            // Compara com o que o sistema mandou: só o que mudou lá é copiado (evita mexer em título que já
            // começa com o tipo, por exemplo "Audiência: ...").
            var enviado = GoogleAgenda.Montar(
                new EventoAgenda(c.Titulo, c.Tipo, c.Inicio, c.Local, c.Observacoes, c.Cliente?.Nome, c.Responsavel?.Nome), 60);
            var titulo = ev.Titulo == enviado.Summary.Trim() ? c.Titulo : GoogleAgenda.TituloLimpo(ev.Titulo, c.Tipo, c.Cliente?.Nome);
            var observacoes = GoogleAgenda.ObservacoesLimpas(ev.Descricao);
            if (observacoes == GoogleAgenda.ObservacoesLimpas(enviado.Description)) observacoes = c.Observacoes;
            // Prazo é sempre de dia inteiro no Google: lá só a data conta.
            var inicio = c.Tipo == TipoCompromisso.Prazo ? ev.Inicio.Date + c.Inicio.TimeOfDay : ev.Inicio;
            var local = ev.Local is null && string.IsNullOrWhiteSpace(c.Local) ? c.Local : ev.Local;
            if (c.Titulo == titulo && c.Inicio == inicio && c.Local == local && c.Observacoes == observacoes) continue;

            c.Titulo = titulo;
            c.Inicio = inicio;
            c.Local = local;
            c.Observacoes = observacoes;
            mudancas++;
        }

        foreach (var ev in noGoogle.Values)
        {
            if (ev.Cancelado || conhecidos.Contains(ev.Id) || aExcluir.Contains(ev.Id)) continue;
            // Veio do sistema mas o compromisso não existe mais aqui: não traz de volta.
            if (GoogleAgenda.CriadoPeloSistema(ev.Descricao)) continue;
            db.Compromissos.Add(new Compromisso
            {
                Titulo = ev.Titulo.Length == 0 ? "(sem título)" : ev.Titulo,
                Tipo = TipoCompromisso.Outro,
                Inicio = ev.Inicio,
                Local = ev.Local,
                Observacoes = GoogleAgenda.ObservacoesLimpas(ev.Descricao),
                CriadoEm = DateTime.UtcNow,
                GoogleEventoId = ev.Id,
                GoogleSincronizado = true,
                CriadoNoGoogle = true,
            });
            mudancas++;
        }

        await db.SaveChangesAsync(ct);
        // Solta os compromissos lidos: o "enviar todos" marca no banco direto (ExecuteUpdate) e o envio
        // precisa ler de novo, senão usaria a cópia velha da memória e não gravaria.
        db.ChangeTracker.Clear();
        if (mudancas > 0) log.LogInformation("Google Agenda: {Mudancas} compromisso(s) atualizados a partir do Google.", mudancas);
        return mudancas;
    }

    /// <summary>Marca todos os compromissos de hoje em diante para envio (primeira configuração).</summary>
    public async Task<int> MarcarFuturosAsync(CancellationToken ct)
    {
        var hoje = DateTime.UtcNow.AddHours(-3).Date;
        return await db.Compromissos.Where(c => c.Inicio >= hoje)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.GoogleSincronizado, false), ct);
    }
}
