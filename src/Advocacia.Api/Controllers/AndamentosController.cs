using Advocacia.Api.Contracts;
using Advocacia.Api.Data;
using Advocacia.Api.Domain;
using Advocacia.Api.Services.DataJud;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Advocacia.Api.Controllers;

/// <summary>Andamentos dos processos vindos do DataJud (CNJ).</summary>
[ApiController]
public class AndamentosController(AppDbContext db, AndamentosService andamentos) : ControllerBase
{
    /// <summary>Andamentos de um processo, do mais recente para o mais antigo.</summary>
    [HttpGet("api/processos/{id:int}/andamentos")]
    public async Task<AndamentosDto> Listar(int id, int limite = 30, CancellationToken ct = default)
    {
        var p = await db.Processos.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NaoEncontradoException($"Processo {id} não encontrado.");
        var q = db.Movimentacoes.AsNoTracking().Where(m => m.ProcessoId == id);
        var total = await q.CountAsync(ct);
        var novas = await q.CountAsync(m => !m.Lida, ct);
        var itens = await q.OrderByDescending(m => m.DataHora).Take(Math.Clamp(limite, 1, 1000))
            .Select(m => new MovimentacaoDto(m.Id, m.DataHora, m.Nome, m.Complemento, m.Grau, !m.Lida))
            .ToListAsync(ct);
        return new AndamentosDto(p.Id, p.Numero, TribunaisDataJud.Sigla(p.Numero), TribunaisDataJud.Alias(p.Numero) is not null,
            p.ClasseJudicial, p.OrgaoJulgador, p.DataJudConsultadoEm, p.DataJudErro, total, novas, itens);
    }

    /// <summary>Consulta o DataJud agora para este processo.</summary>
    [HttpPost("api/processos/{id:int}/andamentos/atualizar")]
    public async Task<ResultadoConsultaDto> Atualizar(int id, CancellationToken ct)
    {
        var r = await andamentos.AtualizarAsync(id, ct);
        db.ChangeTracker.Clear();
        return new ResultadoConsultaDto(r.Novas, r.Erro, await Listar(id, 30, ct));
    }

    /// <summary>Marca os andamentos do processo como vistos.</summary>
    [HttpPost("api/processos/{id:int}/andamentos/lidas")]
    public async Task<IActionResult> MarcarLidas(int id, CancellationToken ct)
    {
        await db.Movimentacoes.Where(m => m.ProcessoId == id && !m.Lida)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.Lida, true), ct);
        return NoContent();
    }

    /// <summary>Processos com andamentos ainda não vistos.</summary>
    [HttpGet("api/andamentos/novos")]
    public async Task<List<ProcessoComNovidade>> Novos(CancellationToken ct)
    {
        var grupos = await db.Movimentacoes.AsNoTracking().Where(m => !m.Lida)
            .GroupBy(m => m.ProcessoId)
            .Select(g => new { ProcessoId = g.Key, Novas = g.Count(), Ultima = g.Max(m => m.DataHora) })
            .ToListAsync(ct);
        if (grupos.Count == 0) return [];

        var ids = grupos.Select(g => g.ProcessoId).ToList();
        var processos = await db.Processos.AsNoTracking().Where(p => ids.Contains(p.Id))
            .Select(p => new { p.Id, p.Titulo, p.Numero, Cliente = p.Cliente!.Nome })
            .ToDictionaryAsync(p => p.Id, ct);
        var ultimas = (await db.Movimentacoes.AsNoTracking().Where(m => ids.Contains(m.ProcessoId) && !m.Lida)
                .Select(m => new { m.ProcessoId, m.DataHora, m.Nome }).ToListAsync(ct))
            .GroupBy(m => m.ProcessoId).ToDictionary(g => g.Key, g => g.MaxBy(m => m.DataHora)!);

        return grupos.Where(g => processos.ContainsKey(g.ProcessoId))
            .Select(g =>
            {
                var p = processos[g.ProcessoId];
                return new ProcessoComNovidade(p.Id, p.Titulo, p.Numero, p.Cliente, g.Novas, ultimas[g.ProcessoId].Nome, g.Ultima);
            })
            .OrderByDescending(x => x.UltimaData).ToList();
    }

    /// <summary>Consulta agora todos os processos em andamento (pode levar alguns minutos).</summary>
    [HttpPost("api/andamentos/atualizar-todos")]
    public async Task<ConsultaGeralDto> AtualizarTodos(CancellationToken ct)
    {
        var r = await andamentos.AtualizarTodosAsync(ct);
        return new ConsultaGeralDto(r.Count, r.Sum(x => x.Novas), r.Count(x => x.Erro != null));
    }
}
