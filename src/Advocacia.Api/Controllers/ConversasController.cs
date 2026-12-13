using Advocacia.Api.Infrastructure;
using Advocacia.Api.Contracts;
using Advocacia.Api.Data;
using Advocacia.Api.Domain;
using Advocacia.Api.Services.Claude;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Advocacia.Api.Controllers;

/// <summary>Conversas com os agentes.</summary>
[ApiController]
[Route("api/conversas")]
public class ConversasController(AppDbContext db, AgenteService agentes, IClaudeGateway claude, ClaudeCodeLocal claudeCode) : ControllerBase
{
    /// <summary>Diz se a IA está pronta: chave da API configurada ou modo de teste pelo Claude Code.</summary>
    [HttpGet("/api/status")]
    public object Status() => new { ClaudeConfigurado = claude.Configurado || claudeCode.Ligado, ModoClaudeCode = claudeCode.Ligado };

    [HttpGet]
    public async Task<List<ConversaResumo>> Listar(int? processoId, CancellationToken ct) =>
        await db.Conversas.AsNoTracking()
            .Where(c => processoId == null || c.ProcessoId == processoId)
            .OrderByDescending(c => c.CriadaEm).Take(100)
            .Select(c => new ConversaResumo(c.Id, c.Titulo, c.AgenteId, c.Agente!.Nome, c.ProcessoId, c.Processo!.Titulo, c.CriadaEm))
            .ToListAsync(ct);

    [HttpGet("{id:int}")]
    public async Task<ConversaDetalhe> Obter(int id, CancellationToken ct)
    {
        var c = await db.Conversas.AsNoTracking()
                    .Include(x => x.Agente).Include(x => x.Processo)
                    .Include(x => x.Mensagens.Where(m => m.TextoExibicao != null).OrderBy(m => m.Id))
                    .FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NaoEncontradoException($"Conversa {id} não encontrada.");
        return new ConversaDetalhe(c.Id, c.Titulo, c.AgenteId, c.Agente?.Nome, c.ProcessoId, c.Processo?.Titulo,
            c.CriadaEm, c.TokensEntrada, c.TokensSaida,
            c.Mensagens.Select(m => new MensagemDto(m.Id, m.Papel, m.TextoExibicao!, m.CriadaEm)).ToList(), c.Resumo != null);
    }

    [HttpPost]
    public async Task<ActionResult<ConversaResumo>> Criar(NovaConversaRequest req, CancellationToken ct)
    {
        var c = await agentes.CriarConversaAsync(req, User.UsuarioId(), ct);
        return CreatedAtAction(nameof(Obter), new { id = c.Id },
            new ConversaResumo(c.Id, c.Titulo, c.AgenteId, null, c.ProcessoId, null, c.CriadaEm));
    }

    /// <summary>Envia uma mensagem ao agente e devolve a resposta (pode levar alguns minutos em documentos grandes).</summary>
    [HttpPost("{id:int}/mensagens")]
    public Task<RespostaAgente> Enviar(int id, EnviarMensagemRequest req, CancellationToken ct) =>
        agentes.EnviarAsync(id, req, User.UsuarioId(), ct);

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Excluir(int id, CancellationToken ct)
    {
        var c = await db.Conversas.FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NaoEncontradoException($"Conversa {id} não encontrada.");
        db.Conversas.Remove(c);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }
}
