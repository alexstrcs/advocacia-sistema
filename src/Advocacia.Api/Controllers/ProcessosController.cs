using Advocacia.Api.Contracts;
using Advocacia.Api.Data;
using Advocacia.Api.Domain;
using Advocacia.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Advocacia.Api.Controllers;

[ApiController]
[Route("api/processos")]
public class ProcessosController(AppDbContext db, ArmazenamentoArquivos arquivos) : ControllerBase
{
    [HttpGet]
    public async Task<Pagina<ProcessoResumo>> Listar(
        string? busca, int? clienteId, StatusProcesso? status, int pagina = 1, int tamanho = 20, CancellationToken ct = default)
    {
        (pagina, tamanho) = (Math.Max(1, pagina), Math.Clamp(tamanho, 1, 100));
        var q = db.Processos.AsNoTracking();
        if (clienteId is not null) q = q.Where(p => p.ClienteId == clienteId);
        if (status is not null) q = q.Where(p => p.Status == status);
        if (!string.IsNullOrWhiteSpace(busca))
        {
            var padrao = $"%{busca.Trim()}%";
            q = q.Where(p => EF.Functions.Like(p.Titulo, padrao) || (p.Numero != null && EF.Functions.Like(p.Numero, padrao))
                             || (p.ParteContraria != null && EF.Functions.Like(p.ParteContraria, padrao))
                             || EF.Functions.Like(p.Cliente!.Nome, padrao));
        }

        var total = await q.CountAsync(ct);
        var itens = await q.OrderByDescending(p => p.CriadoEm).Skip((pagina - 1) * tamanho).Take(tamanho)
            .Select(p => new ProcessoResumo(p.Id, p.Numero, p.Titulo, p.Area, p.Status, p.ClienteId, p.Cliente!.Nome))
            .ToListAsync(ct);
        return new Pagina<ProcessoResumo>(itens, pagina, tamanho, total);
    }

    [HttpGet("{id:int}")]
    public async Task<ProcessoDetalhe> Obter(int id, CancellationToken ct) => Mapear(await Carregar(id, ct));

    [HttpPost]
    public async Task<ActionResult<ProcessoDetalhe>> Criar(ProcessoRequest req, CancellationToken ct)
    {
        var p = new Processo { Titulo = "", CriadoEm = DateTime.UtcNow };
        await Aplicar(p, req, ct);
        db.Processos.Add(p);
        await db.SaveChangesAsync(ct);
        return CreatedAtAction(nameof(Obter), new { id = p.Id }, Mapear(await Carregar(p.Id, ct)));
    }

    [HttpPut("{id:int}")]
    public async Task<ProcessoDetalhe> Atualizar(int id, ProcessoRequest req, CancellationToken ct)
    {
        var p = await db.Processos.FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NaoEncontradoException($"Processo {id} não encontrado.");
        await Aplicar(p, req, ct);
        await db.SaveChangesAsync(ct);
        return Mapear(await Carregar(id, ct));
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Excluir(int id, CancellationToken ct)
    {
        var p = await Carregar(id, ct);
        foreach (var d in p.Documentos.Where(d => d.CaminhoArquivo is not null))
            arquivos.Excluir(d.CaminhoArquivo!);
        db.Processos.Remove(p);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    private async Task<Processo> Carregar(int id, CancellationToken ct) =>
        await db.Processos.Include(p => p.Cliente).Include(p => p.Documentos)
            .FirstOrDefaultAsync(p => p.Id == id, ct)
        ?? throw new NaoEncontradoException($"Processo {id} não encontrado.");

    private async Task Aplicar(Processo p, ProcessoRequest req, CancellationToken ct)
    {
        if (!await db.Clientes.AnyAsync(c => c.Id == req.ClienteId, ct))
            throw new RegraNegocioException($"Cliente {req.ClienteId} não existe.");
        p.ClienteId = req.ClienteId;
        p.Titulo = req.Titulo.Trim();
        p.Numero = string.IsNullOrWhiteSpace(req.Numero) ? null : req.Numero.Trim();
        p.Area = req.Area;
        p.Tribunal = req.Tribunal;
        p.ParteContraria = req.ParteContraria;
        p.Status = req.Status;
        p.Observacoes = req.Observacoes;
    }

    private static ProcessoDetalhe Mapear(Processo p) => new(
        p.Id, p.Numero, p.Titulo, p.Area, p.Tribunal, p.ParteContraria, p.Status, p.Observacoes, p.CriadoEm,
        p.ClienteId, p.Cliente?.Nome,
        p.Documentos.OrderByDescending(d => d.CriadoEm).Select(DocumentosController.Resumo).ToList());
}
