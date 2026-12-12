using Advocacia.Api.Contracts;
using Advocacia.Api.Data;
using Advocacia.Api.Domain;
using Advocacia.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Advocacia.Api.Controllers;

[ApiController]
public class InicioController(AppDbContext db, TimeProvider relogio) : ControllerBase
{
    /// <summary>Pesquisa rápida: digite "João" e veja cadastro, telefone, processos, observações e atendimentos.</summary>
    [HttpGet("api/busca")]
    public async Task<ResultadoBusca> Buscar(string q, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(q) || q.Trim().Length < 2) return new ResultadoBusca([], [], []);

        // Em consultas separadas: o SQLite não traduz subconsultas "última anotação" junto da lista.
        var clientes = await ClientesController.Filtrar(db.Clientes.AsNoTracking(), q)
            .OrderBy(c => c.Nome).Take(10).ToListAsync(ct);
        var ids = clientes.Select(c => c.Id).ToList();
        var procsDosClientes = await db.Processos.AsNoTracking().Where(p => ids.Contains(p.ClienteId))
            .Select(p => new ProcessoResumo(p.Id, p.Numero, p.Titulo, p.Area, p.Status, p.ClienteId, p.Cliente!.Nome))
            .ToListAsync(ct);
        var notas = (await db.Anotacoes.AsNoTracking().Where(a => ids.Contains(a.ClienteId))
                .Select(a => new { a.ClienteId, a.Texto, a.CriadaEm }).ToListAsync(ct))
            .GroupBy(a => a.ClienteId)
            .ToDictionary(g => g.Key, g => g.MaxBy(a => a.CriadaEm)!.Texto);

        var atendimentos = await AtendimentosController.Filtrar(db.Atendimentos.AsNoTracking(), q)
            .Where(a => a.ClienteId == null)   // os que já viraram cliente aparecem como cliente
            .OrderByDescending(a => a.AtualizadoEm).Take(10)
            .Select(AtendimentosController.Dto).ToListAsync(ct);

        var padrao = $"%{q.Trim()}%";
        var processos = await db.Processos.AsNoTracking()
            .Where(p => !ids.Contains(p.ClienteId)
                        && (EF.Functions.Like(p.Titulo, padrao) || (p.Numero != null && EF.Functions.Like(p.Numero, padrao))
                            || (p.ParteContraria != null && EF.Functions.Like(p.ParteContraria, padrao))))
            .Take(10)
            .Select(p => new ProcessoResumo(p.Id, p.Numero, p.Titulo, p.Area, p.Status, p.ClienteId, p.Cliente!.Nome))
            .ToListAsync(ct);

        return new ResultadoBusca(
            clientes.Select(c => new ClienteBusca(c.Id, c.Nome, c.CpfCnpj, c.Telefone, c.WhatsApp, c.Observacoes,
                procsDosClientes.Where(p => p.ClienteId == c.Id).ToList(), notas.GetValueOrDefault(c.Id))).ToList(),
            atendimentos, processos);
    }

    /// <summary>Resumo do dia para a tela inicial.</summary>
    [HttpGet("api/inicio")]
    public async Task<PainelInicio> Painel(int? responsavelId, CancellationToken ct)
    {
        var hoje = relogio.Hoje().ToDateTime(TimeOnly.MinValue);
        var amanha = hoje.AddDays(1);

        var agenda = db.Compromissos.AsNoTracking();
        var tarefas = db.Tarefas.AsNoTracking();
        if (responsavelId is not null)
        {
            agenda = agenda.Where(c => c.ResponsavelId == responsavelId);
            tarefas = tarefas.Where(t => t.ResponsavelId == responsavelId);
        }

        var compromissosHoje = await agenda.Where(c => c.Inicio >= hoje && c.Inicio < amanha)
            .OrderBy(c => c.Inicio).Select(AgendaController.Dto).ToListAsync(ct);
        var proximos = await agenda.Where(c => c.Inicio >= amanha && c.Inicio < hoje.AddDays(8))
            .OrderBy(c => c.Inicio).Take(10).Select(AgendaController.Dto).ToListAsync(ct);
        var tarefasHoje = await tarefas.Where(t => t.Coluna == ColunaTarefa.Hoje)
            .OrderBy(t => t.Ordem).Select(TarefasController.Dto).ToListAsync(ct);

        var porStatus = await db.Atendimentos.AsNoTracking().GroupBy(a => a.Status)
            .Select(g => new { g.Key, Total = g.Count() }).ToListAsync(ct);
        var contagem = Enum.GetValues<StatusAtendimento>()
            .ToDictionary(s => s, s => porStatus.FirstOrDefault(x => x.Key == s)?.Total ?? 0);

        var pendentes = await db.Clientes.CountAsync(c => c.Checklist.Any(i => !i.Recebido), ct);

        return new PainelInicio(compromissosHoje, proximos, tarefasHoje, contagem, pendentes);
    }
}
