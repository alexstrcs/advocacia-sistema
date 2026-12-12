using Advocacia.Api.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Advocacia.Api.Contracts;
using Advocacia.Api.Data;
using Advocacia.Api.Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Advocacia.Api.Controllers;

[ApiController]
[Route("api/equipe")]
public class EquipeController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<List<MembroDto>> Listar(bool incluirInativos = false, CancellationToken ct = default) =>
        await db.Equipe.AsNoTracking().Where(m => incluirInativos || m.Ativo).OrderBy(m => m.Nome)
            .Select(m => new MembroDto(m.Id, m.Nome, m.Email, m.Ativo)).ToListAsync(ct);

    [Authorize(Roles = Perfis.Gestao)]
    [HttpPost]
    public async Task<MembroDto> Criar(MembroRequest req, CancellationToken ct)
    {
        var m = new MembroEquipe { Nome = req.Nome.Trim(), Email = req.Email, Ativo = req.Ativo };
        db.Equipe.Add(m);
        await db.SaveChangesAsync(ct);
        return new MembroDto(m.Id, m.Nome, m.Email, m.Ativo);
    }

    [Authorize(Roles = Perfis.Gestao)]
    [HttpPut("{id:int}")]
    public async Task<MembroDto> Atualizar(int id, MembroRequest req, CancellationToken ct)
    {
        var m = await db.Equipe.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NaoEncontradoException($"Membro {id} não encontrado.");
        (m.Nome, m.Email, m.Ativo) = (req.Nome.Trim(), req.Email, req.Ativo);
        await db.SaveChangesAsync(ct);
        return new MembroDto(m.Id, m.Nome, m.Email, m.Ativo);
    }
}

[ApiController]
[Route("api/modelos-mensagem")]
public class ModelosMensagemController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<List<ModeloMensagemDto>> Listar(CancellationToken ct) =>
        await db.ModelosMensagem.AsNoTracking().OrderBy(m => m.Ordem).ThenBy(m => m.Id)
            .Select(m => new ModeloMensagemDto(m.Id, m.Nome, m.Texto)).ToListAsync(ct);

    [Authorize(Roles = Perfis.Gestao)]
    [HttpPost]
    public async Task<ModeloMensagemDto> Criar(ModeloMensagemRequest req, CancellationToken ct)
    {
        var ordem = await db.ModelosMensagem.Select(m => (int?)m.Ordem).MaxAsync(ct) ?? -1;
        var m = new ModeloMensagem { Nome = req.Nome.Trim(), Texto = req.Texto.Trim(), Ordem = ordem + 1 };
        db.ModelosMensagem.Add(m);
        await db.SaveChangesAsync(ct);
        return new ModeloMensagemDto(m.Id, m.Nome, m.Texto);
    }

    [Authorize(Roles = Perfis.Gestao)]
    [HttpPut("{id:int}")]
    public async Task<ModeloMensagemDto> Atualizar(int id, ModeloMensagemRequest req, CancellationToken ct)
    {
        var m = await db.ModelosMensagem.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NaoEncontradoException($"Modelo {id} não encontrado.");
        (m.Nome, m.Texto) = (req.Nome.Trim(), req.Texto.Trim());
        await db.SaveChangesAsync(ct);
        return new ModeloMensagemDto(m.Id, m.Nome, m.Texto);
    }

    [Authorize(Roles = Perfis.Gestao)]
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Excluir(int id, CancellationToken ct)
    {
        var m = await db.ModelosMensagem.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NaoEncontradoException($"Modelo {id} não encontrado.");
        db.ModelosMensagem.Remove(m);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }
}
