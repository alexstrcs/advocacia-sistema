using Advocacia.Api.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Advocacia.Api.Contracts;
using Advocacia.Api.Data;
using Advocacia.Api.Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Advocacia.Api.Controllers;

/// <summary>Agentes: assistentes com instruções próprias, configuráveis pelo escritório.</summary>
[ApiController]
[Route("api/agentes")]
public class AgentesController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<List<AgenteDto>> Listar(bool incluirInativos = false, CancellationToken ct = default) =>
        await db.Agentes.AsNoTracking().Where(a => incluirInativos || a.Ativo).OrderBy(a => a.Nome)
            .Select(a => new AgenteDto(a.Id, a.Nome, a.Descricao, a.Instrucoes, a.Modelo, a.Esforco, a.Ativo))
            .ToListAsync(ct);

    [HttpGet("{id:int}")]
    public async Task<AgenteDto> Obter(int id, CancellationToken ct) => Mapear(await Carregar(id, ct));

    [Authorize(Roles = Perfis.Administrador)]
    [HttpPost]
    public async Task<ActionResult<AgenteDto>> Criar(AgenteRequest req, CancellationToken ct)
    {
        var a = new Agente { Nome = "", Instrucoes = "", CriadoEm = DateTime.UtcNow };
        Aplicar(a, req);
        db.Agentes.Add(a);
        await db.SaveChangesAsync(ct);
        return CreatedAtAction(nameof(Obter), new { id = a.Id }, Mapear(a));
    }

    [Authorize(Roles = Perfis.Administrador)]
    [HttpPut("{id:int}")]
    public async Task<AgenteDto> Atualizar(int id, AgenteRequest req, CancellationToken ct)
    {
        var a = await Carregar(id, ct);
        Aplicar(a, req);
        await db.SaveChangesAsync(ct);
        return Mapear(a);
    }

    /// <summary>Desativa o agente (as conversas antigas continuam acessíveis).</summary>
    [Authorize(Roles = Perfis.Administrador)]
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Desativar(int id, CancellationToken ct)
    {
        var a = await Carregar(id, ct);
        a.Ativo = false;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    private async Task<Agente> Carregar(int id, CancellationToken ct) =>
        await db.Agentes.FirstOrDefaultAsync(a => a.Id == id, ct)
        ?? throw new NaoEncontradoException($"Agente {id} não encontrado.");

    private static void Aplicar(Agente a, AgenteRequest req)
    {
        a.Nome = req.Nome.Trim();
        a.Descricao = req.Descricao;
        a.Instrucoes = req.Instrucoes.Trim();
        a.Modelo = string.IsNullOrWhiteSpace(req.Modelo) ? "claude-opus-5-5" : req.Modelo.Trim();
        a.Esforco = req.Esforco ?? "medium";
        a.Ativo = req.Ativo;
        a.Personalizado = true; // editado pelo escritório: as atualizações do sistema não mexem mais nele
    }

    private static AgenteDto Mapear(Agente a) => new(a.Id, a.Nome, a.Descricao, a.Instrucoes, a.Modelo, a.Esforco, a.Ativo);
}
