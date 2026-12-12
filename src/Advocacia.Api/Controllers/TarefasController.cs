using Advocacia.Api.Contracts;
using Advocacia.Api.Data;
using Advocacia.Api.Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Advocacia.Api.Controllers;

/// <summary>Quadro de tarefas: Hoje, Esta semana, Mais tarde e Feito.</summary>
[ApiController]
[Route("api/tarefas")]
public class TarefasController(AppDbContext db, TimeProvider relogio) : ControllerBase
{
    /// <summary>Tarefas do quadro. As concluídas aparecem só dos últimos 14 dias.</summary>
    [HttpGet]
    public async Task<List<TarefaDto>> Listar(int? responsavelId, int? clienteId, CancellationToken ct)
    {
        var limite = relogio.GetUtcNow().UtcDateTime.AddDays(-14);
        var q = db.Tarefas.AsNoTracking().Where(t => t.Coluna != ColunaTarefa.Feito || t.ConcluidaEm >= limite);
        if (responsavelId is not null) q = q.Where(t => t.ResponsavelId == responsavelId);
        if (clienteId is not null) q = q.Where(t => t.ClienteId == clienteId);
        return await q.OrderBy(t => t.Coluna).ThenBy(t => t.Ordem).ThenBy(t => t.Id).Select(Dto).ToListAsync(ct);
    }

    [HttpGet("{id:int}")]
    public async Task<TarefaDto> Obter(int id, CancellationToken ct) =>
        await db.Tarefas.AsNoTracking().Where(t => t.Id == id).Select(Dto).FirstOrDefaultAsync(ct)
        ?? throw new NaoEncontradoException($"Tarefa {id} não encontrada.");

    [HttpPost]
    public async Task<ActionResult<TarefaDto>> Criar(TarefaRequest req, CancellationToken ct)
    {
        var t = new Tarefa { Titulo = "", CriadaEm = relogio.GetUtcNow().UtcDateTime };
        await Aplicar(t, req, ct);
        // Entra no fim da coluna.
        t.Ordem = (await db.Tarefas.Where(x => x.Coluna == t.Coluna).Select(x => (int?)x.Ordem).MaxAsync(ct) ?? -1) + 1;
        db.Tarefas.Add(t);
        await db.SaveChangesAsync(ct);
        return CreatedAtAction(nameof(Obter), new { id = t.Id }, await Obter(t.Id, ct));
    }

    [HttpPut("{id:int}")]
    public async Task<TarefaDto> Atualizar(int id, TarefaRequest req, CancellationToken ct)
    {
        var t = await Carregar(id, ct);
        var colunaAntes = t.Coluna;
        await Aplicar(t, req, ct);
        if (t.Coluna != colunaAntes)
            t.Ordem = (await db.Tarefas.Where(x => x.Coluna == t.Coluna && x.Id != id).Select(x => (int?)x.Ordem).MaxAsync(ct) ?? -1) + 1;
        await db.SaveChangesAsync(ct);
        return await Obter(id, ct);
    }

    /// <summary>Move a tarefa para uma coluna e posição (arrastar e soltar).</summary>
    [HttpPut("{id:int}/mover")]
    public async Task<List<TarefaDto>> Mover(int id, MoverTarefaRequest req, CancellationToken ct)
    {
        var t = await Carregar(id, ct);
        var coluna = await db.Tarefas.Where(x => x.Coluna == req.Coluna && x.Id != id)
            .OrderBy(x => x.Ordem).ThenBy(x => x.Id).ToListAsync(ct);
        coluna.Insert(Math.Clamp(req.Posicao, 0, coluna.Count), t);
        for (var i = 0; i < coluna.Count; i++) coluna[i].Ordem = i;

        DefinirColuna(t, req.Coluna);
        await db.SaveChangesAsync(ct);
        return await Listar(null, null, ct);
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Excluir(int id, CancellationToken ct)
    {
        db.Tarefas.Remove(await Carregar(id, ct));
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    private async Task<Tarefa> Carregar(int id, CancellationToken ct) =>
        await db.Tarefas.FirstOrDefaultAsync(t => t.Id == id, ct) ?? throw new NaoEncontradoException($"Tarefa {id} não encontrada.");

    private async Task Aplicar(Tarefa t, TarefaRequest req, CancellationToken ct)
    {
        if (req.ClienteId is not null && !await db.Clientes.AnyAsync(x => x.Id == req.ClienteId, ct))
            throw new RegraNegocioException("Cliente não encontrado.");
        if (req.ResponsavelId is not null && !await db.Equipe.AnyAsync(x => x.Id == req.ResponsavelId, ct))
            throw new RegraNegocioException("Responsável não encontrado.");
        t.Titulo = req.Titulo.Trim();
        t.Descricao = string.IsNullOrWhiteSpace(req.Descricao) ? null : req.Descricao.Trim();
        t.Prazo = req.Prazo;
        t.ResponsavelId = req.ResponsavelId;
        t.ClienteId = req.ClienteId;
        DefinirColuna(t, req.Coluna);
    }

    private void DefinirColuna(Tarefa t, ColunaTarefa coluna)
    {
        if (coluna == ColunaTarefa.Feito && t.Coluna != ColunaTarefa.Feito) t.ConcluidaEm = relogio.GetUtcNow().UtcDateTime;
        if (coluna != ColunaTarefa.Feito) t.ConcluidaEm = null;
        t.Coluna = coluna;
    }

    public static readonly System.Linq.Expressions.Expression<Func<Tarefa, TarefaDto>> Dto = t =>
        new TarefaDto(t.Id, t.Titulo, t.Descricao, t.Coluna, t.Ordem, t.Prazo,
            t.ResponsavelId, t.Responsavel != null ? t.Responsavel.Nome : null,
            t.ClienteId, t.Cliente != null ? t.Cliente.Nome : null, t.ConcluidaEm);
}
