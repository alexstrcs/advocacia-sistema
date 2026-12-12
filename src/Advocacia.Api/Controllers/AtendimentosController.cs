using Advocacia.Api.Contracts;
using Advocacia.Api.Data;
using Advocacia.Api.Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Advocacia.Api.Controllers;

/// <summary>CRM: quem procurou o escritório, do primeiro contato até fechar (ou não).</summary>
[ApiController]
[Route("api/atendimentos")]
public class AtendimentosController(AppDbContext db, TimeProvider relogio) : ControllerBase
{
    [HttpGet]
    public async Task<List<AtendimentoDto>> Listar(string? busca, StatusAtendimento? status, int? responsavelId, CancellationToken ct)
    {
        var q = db.Atendimentos.AsNoTracking();
        if (status is not null) q = q.Where(a => a.Status == status);
        if (responsavelId is not null) q = q.Where(a => a.ResponsavelId == responsavelId);
        q = Filtrar(q, busca);
        return await q.OrderByDescending(a => a.AtualizadoEm).Take(500).Select(Dto).ToListAsync(ct);
    }

    public static IQueryable<Atendimento> Filtrar(IQueryable<Atendimento> q, string? busca)
    {
        if (string.IsNullOrWhiteSpace(busca)) return q;
        var padrao = $"%{busca.Trim()}%";
        var padraoNome = $"%{TextoBusca.Normalizar(busca)}%";
        var digitos = CpfCnpj.SomenteDigitos(busca);
        return q.Where(a => EF.Functions.Like(a.NomeBusca, padraoNome)
                            || (digitos.Length >= 3 && a.Telefone != null && a.Telefone.Contains(digitos))
                            || (a.Observacoes != null && EF.Functions.Like(a.Observacoes, padrao)));
    }

    [HttpGet("{id:int}")]
    public async Task<AtendimentoDto> Obter(int id, CancellationToken ct) =>
        await db.Atendimentos.AsNoTracking().Where(a => a.Id == id).Select(Dto).FirstOrDefaultAsync(ct)
        ?? throw new NaoEncontradoException($"Atendimento {id} não encontrado.");

    [HttpPost]
    public async Task<ActionResult<AtendimentoDto>> Criar(AtendimentoRequest req, CancellationToken ct)
    {
        var agora = relogio.GetUtcNow().UtcDateTime;
        var a = new Atendimento { Nome = "", CriadoEm = agora };
        await Aplicar(a, req, ct);
        db.Atendimentos.Add(a);
        await db.SaveChangesAsync(ct);
        return CreatedAtAction(nameof(Obter), new { id = a.Id }, await Obter(a.Id, ct));
    }

    [HttpPut("{id:int}")]
    public async Task<AtendimentoDto> Atualizar(int id, AtendimentoRequest req, CancellationToken ct)
    {
        var a = await Carregar(id, ct);
        await Aplicar(a, req, ct);
        await db.SaveChangesAsync(ct);
        return await Obter(id, ct);
    }

    /// <summary>Muda só o status (arrastar no quadro).</summary>
    [HttpPut("{id:int}/status")]
    public async Task<AtendimentoDto> MudarStatus(int id, MudarStatusRequest req, CancellationToken ct)
    {
        var a = await Carregar(id, ct);
        a.Status = req.Status;
        a.AtualizadoEm = relogio.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        return await Obter(id, ct);
    }

    /// <summary>Cria o cliente a partir do atendimento (com checklist de documentos) e marca como fechado.</summary>
    [HttpPost("{id:int}/converter")]
    public async Task<ClienteResumo> Converter(int id, CancellationToken ct)
    {
        var a = await Carregar(id, ct);
        if (a.ClienteId is not null) throw new RegraNegocioException("Este atendimento já virou cliente.");

        var nota = string.Join(" · ", new[] { a.Area, a.Origem is null ? null : $"Origem: {a.Origem}" }.Where(s => s is not null));
        var c = await ClientesController.NovoClienteAsync(db,
            new ClienteRequest(a.Nome, Telefone: a.Telefone, WhatsApp: a.Telefone, Observacoes: nota.Length > 0 ? nota : null),
            relogio, ct);
        if (!string.IsNullOrWhiteSpace(a.Observacoes))
            c.Anotacoes.Add(new Anotacao { Texto = $"Do atendimento: {a.Observacoes}", CriadaEm = relogio.GetUtcNow().UtcDateTime });

        a.Cliente = c;
        a.Status = StatusAtendimento.ClienteFechado;
        a.AtualizadoEm = relogio.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        return new ClienteResumo(c.Id, c.Tipo, c.Nome, c.CpfCnpj, c.Telefone, c.WhatsApp, 0, c.Checklist.Count);
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Excluir(int id, CancellationToken ct)
    {
        db.Atendimentos.Remove(await Carregar(id, ct));
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    private async Task<Atendimento> Carregar(int id, CancellationToken ct) =>
        await db.Atendimentos.FirstOrDefaultAsync(a => a.Id == id, ct)
        ?? throw new NaoEncontradoException($"Atendimento {id} não encontrado.");

    private async Task Aplicar(Atendimento a, AtendimentoRequest req, CancellationToken ct)
    {
        if (req.ResponsavelId is not null && !await db.Equipe.AnyAsync(m => m.Id == req.ResponsavelId, ct))
            throw new RegraNegocioException("Responsável não encontrado.");
        a.Nome = req.Nome.Trim();
        a.NomeBusca = TextoBusca.Normalizar(a.Nome);
        a.Telefone = ClientesController.Telefone(req.Telefone);
        a.Area = string.IsNullOrWhiteSpace(req.Area) ? null : req.Area.Trim();
        a.Origem = string.IsNullOrWhiteSpace(req.Origem) ? null : req.Origem.Trim();
        a.Status = req.Status;
        a.Observacoes = string.IsNullOrWhiteSpace(req.Observacoes) ? null : req.Observacoes.Trim();
        a.ResponsavelId = req.ResponsavelId;
        a.AtualizadoEm = relogio.GetUtcNow().UtcDateTime;
    }

    public static readonly System.Linq.Expressions.Expression<Func<Atendimento, AtendimentoDto>> Dto = a =>
        new AtendimentoDto(a.Id, a.Nome, a.Telefone, a.Area, a.Origem, a.Status, a.Observacoes,
            a.ResponsavelId, a.Responsavel != null ? a.Responsavel.Nome : null, a.ClienteId, a.CriadoEm, a.AtualizadoEm);
}
