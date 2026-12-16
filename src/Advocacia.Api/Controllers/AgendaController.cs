using Advocacia.Api.Contracts;
using Advocacia.Api.Data;
using Advocacia.Api.Domain;
using Advocacia.Api.Services;
using Advocacia.Api.Services.GoogleAgenda;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Advocacia.Api.Controllers;

/// <summary>Agenda compartilhada do escritório. Horários em Brasília.</summary>
[ApiController]
[Route("api/agenda")]
public class AgendaController(AppDbContext db, TimeProvider relogio, SincronizacaoAgenda google) : ControllerBase
{
    /// <summary>Compromissos entre duas datas (padrão: semana atual).</summary>
    [HttpGet]
    public async Task<List<CompromissoDto>> Listar(DateOnly? de, DateOnly? ate, int? responsavelId, int? clienteId, CancellationToken ct)
    {
        var inicio = (de ?? relogio.Hoje()).ToDateTime(TimeOnly.MinValue);
        var fim = (ate ?? DateOnly.FromDateTime(inicio).AddDays(6)).ToDateTime(TimeOnly.MaxValue);
        var q = db.Compromissos.AsNoTracking().Where(c => c.Inicio >= inicio && c.Inicio <= fim);
        if (responsavelId is not null) q = q.Where(c => c.ResponsavelId == responsavelId);
        if (clienteId is not null) q = q.Where(c => c.ClienteId == clienteId);
        return await q.OrderBy(c => c.Inicio).Select(Dto).ToListAsync(ct);
    }

    private static DateTime _ultimaBusca;
    private static readonly SemaphoreSlim _buscando = new(1, 1);

    /// <summary>
    /// Traz agora o que foi marcado direto no Google (a tela de Agenda chama ao abrir). No máximo uma busca a cada 30 s;
    /// devolve quantos compromissos mudaram (0 se o Google não está ligado ou não respondeu).
    /// </summary>
    [HttpPost("sincronizar")]
    public async Task<int> Sincronizar(CancellationToken ct)
    {
        if (!google.Ligada || !await _buscando.WaitAsync(0, ct)) return 0;
        try
        {
            if (DateTime.UtcNow - _ultimaBusca < TimeSpan.FromSeconds(30)) return 0;
            _ultimaBusca = DateTime.UtcNow;
            return await google.ReceberAsync(ct);
        }
        catch (GoogleAgendaException) { return 0; } // Google fora: a rotina de 10 minutos tenta de novo
        finally { _buscando.Release(); }
    }

    [HttpGet("{id:int}")]
    public async Task<CompromissoDto> Obter(int id, CancellationToken ct) =>
        await db.Compromissos.AsNoTracking().Where(c => c.Id == id).Select(Dto).FirstOrDefaultAsync(ct)
        ?? throw new NaoEncontradoException($"Compromisso {id} não encontrado.");

    [HttpPost]
    public async Task<ActionResult<CompromissoDto>> Criar(CompromissoRequest req, CancellationToken ct)
    {
        var c = new Compromisso { Titulo = "", CriadoEm = relogio.GetUtcNow().UtcDateTime };
        await Aplicar(c, req, ct);
        db.Compromissos.Add(c);
        await db.SaveChangesAsync(ct);
        await google.EnviarAsync(c.Id, ct);
        return CreatedAtAction(nameof(Obter), new { id = c.Id }, await Obter(c.Id, ct));
    }

    [HttpPut("{id:int}")]
    public async Task<CompromissoDto> Atualizar(int id, CompromissoRequest req, CancellationToken ct)
    {
        var c = await db.Compromissos.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NaoEncontradoException($"Compromisso {id} não encontrado.");
        await Aplicar(c, req, ct);
        c.GoogleSincronizado = false;
        await db.SaveChangesAsync(ct);
        await google.EnviarAsync(c.Id, ct);
        return await Obter(id, ct);
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Excluir(int id, CancellationToken ct)
    {
        var c = await db.Compromissos.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NaoEncontradoException($"Compromisso {id} não encontrado.");
        var eventoId = c.GoogleEventoId;
        db.Compromissos.Remove(c);
        await db.SaveChangesAsync(ct);
        await google.ExcluirAsync(eventoId, ct);
        return NoContent();
    }

    private async Task Aplicar(Compromisso c, CompromissoRequest req, CancellationToken ct)
    {
        if (req.ClienteId is not null && !await db.Clientes.AnyAsync(x => x.Id == req.ClienteId, ct))
            throw new RegraNegocioException("Cliente não encontrado.");
        if (req.ResponsavelId is not null && !await db.Equipe.AnyAsync(x => x.Id == req.ResponsavelId, ct))
            throw new RegraNegocioException("Responsável não encontrado.");
        c.Titulo = req.Titulo.Trim();
        c.Tipo = req.Tipo;
        c.Inicio = DateTime.SpecifyKind(req.Inicio, DateTimeKind.Unspecified);
        c.Local = string.IsNullOrWhiteSpace(req.Local) ? null : req.Local.Trim();
        c.Observacoes = string.IsNullOrWhiteSpace(req.Observacoes) ? null : req.Observacoes.Trim();
        c.ClienteId = req.ClienteId;
        c.ResponsavelId = req.ResponsavelId;
    }

    public static readonly System.Linq.Expressions.Expression<Func<Compromisso, CompromissoDto>> Dto = c =>
        new CompromissoDto(c.Id, c.Titulo, c.Tipo, c.Inicio, c.Local, c.Observacoes,
            c.ClienteId, c.Cliente != null ? c.Cliente.Nome : null,
            c.ResponsavelId, c.Responsavel != null ? c.Responsavel.Nome : null,
            c.GoogleSincronizado && c.GoogleEventoId != null, c.GoogleErro);
}
