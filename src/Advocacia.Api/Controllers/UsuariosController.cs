using System.ComponentModel.DataAnnotations;
using Advocacia.Api.Data;
using Advocacia.Api.Domain;
using Advocacia.Api.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Advocacia.Api.Controllers;

public record NovoUsuarioRequest(
    [Required, MaxLength(100)] string Nome,
    [Required, EmailAddress, MaxLength(200)] string Email,
    PerfilUsuario Perfil,
    [Required] string SenhaProvisoria,
    int? MembroId,
    bool AcessoFinanceiro = false,
    string? NomeUsuario = null);
/// <summary>NomeUsuario: null mantém o atual, vazio tira.</summary>
public record AtualizarUsuarioRequest([Required, MaxLength(100)] string Nome, PerfilUsuario Perfil, bool Ativo, int? MembroId, bool AcessoFinanceiro = false, string? NomeUsuario = null);
public record RedefinirSenhaRequest([Required] string SenhaProvisoria);
public record UsuarioDto(int Id, string Nome, string Email, string? NomeUsuario, string Perfil, bool Ativo, bool TrocarSenha, int? MembroId, string? MembroNome, DateTime? UltimoAcesso, bool AcessoFinanceiro);

/// <summary>Usuários do sistema. Só administradores.</summary>
[ApiController]
[Route("api/usuarios")]
[Authorize(Roles = Perfis.Administrador)]
public class UsuariosController(AppDbContext db, IPasswordHasher<Usuario> hasher, TimeProvider relogio) : ControllerBase
{
    [HttpGet]
    public async Task<List<UsuarioDto>> Listar(CancellationToken ct) =>
        (await db.Usuarios.AsNoTracking().Include(u => u.Membro).OrderBy(u => u.Nome).ToListAsync(ct)).Select(Mapear).ToList();

    /// <summary>Cria o usuário com uma senha provisória; ele troca no primeiro acesso. Sem membro escolhido, cria um na equipe.</summary>
    [HttpPost]
    public async Task<UsuarioDto> Criar(NovoUsuarioRequest req, CancellationToken ct)
    {
        var email = req.Email.Trim().ToLowerInvariant();
        if (await db.Usuarios.AnyAsync(u => u.Email == email, ct))
            throw new DuplicadoException($"Já existe um usuário com o e-mail {email}.");
        Autenticacao.ValidarSenha(req.SenhaProvisoria);
        var nomeUsuario = await NomeUsuarioLivre(req.NomeUsuario, null, ct);

        var membro = await MembroOuNovo(req.MembroId, req.Nome.Trim(), email, ct);
        var u = new Usuario
        {
            Nome = req.Nome.Trim(), Email = email, NomeUsuario = nomeUsuario, SenhaHash = "", Perfil = req.Perfil, TrocarSenha = true, AcessoFinanceiro = req.AcessoFinanceiro,
            Membro = membro, CriadoEm = relogio.GetUtcNow().UtcDateTime,
        };
        u.SenhaHash = hasher.HashPassword(u, req.SenhaProvisoria);
        db.Usuarios.Add(u);
        await db.SaveChangesAsync(ct);
        return Mapear(u);
    }

    [HttpPut("{id:int}")]
    public async Task<UsuarioDto> Atualizar(int id, AtualizarUsuarioRequest req, CancellationToken ct)
    {
        var u = await Carregar(id, ct);
        var perdeAdmin = u.Perfil == PerfilUsuario.Administrador && u.Ativo
                         && (req.Perfil != PerfilUsuario.Administrador || !req.Ativo);
        if (perdeAdmin && !await db.Usuarios.AnyAsync(x => x.Id != id && x.Ativo && x.Perfil == PerfilUsuario.Administrador, ct))
            throw new RegraNegocioException("É preciso ter pelo menos um administrador ativo.");

        // Compara o acesso que vale na prática (administrador sempre tem o financeiro), senão o admin que só
        // salva o próprio cadastro seria deslogado.
        var (perfilAntes, ativoAntes, financeiroAntes) = (u.Perfil, u.Ativo, u.TemFinanceiro);
        (u.Nome, u.Perfil, u.Ativo, u.AcessoFinanceiro) = (req.Nome.Trim(), req.Perfil, req.Ativo, req.AcessoFinanceiro);
        if (u.Perfil != perfilAntes || u.Ativo != ativoAntes || u.TemFinanceiro != financeiroAntes)
            u.Carimbo = Guid.NewGuid().ToString("N"); // vale na hora: a pessoa entra de novo com o acesso novo
        if (req.NomeUsuario is not null) u.NomeUsuario = await NomeUsuarioLivre(req.NomeUsuario, id, ct);
        if (req.MembroId != u.MembroId) u.Membro = await MembroOuNovo(req.MembroId, u.Nome, u.Email, ct);
        await db.SaveChangesAsync(ct);
        await db.Entry(u).Reference(x => x.Membro).LoadAsync(ct);
        return Mapear(u);
    }

    /// <summary>Define uma senha provisória (esqueceu a senha). O usuário troca no próximo acesso.</summary>
    [HttpPost("{id:int}/redefinir-senha")]
    public async Task<UsuarioDto> RedefinirSenha(int id, RedefinirSenhaRequest req, CancellationToken ct)
    {
        var u = await Carregar(id, ct);
        Autenticacao.ValidarSenha(req.SenhaProvisoria);
        u.SenhaHash = hasher.HashPassword(u, req.SenhaProvisoria);
        u.TrocarSenha = true;
        u.TentativasFalhas = 0;
        u.BloqueadoAte = null;
        u.Carimbo = Guid.NewGuid().ToString("N");
        await db.SaveChangesAsync(ct);
        return Mapear(u);
    }

    private async Task<string?> NomeUsuarioLivre(string? nome, int? ignorarId, CancellationToken ct)
    {
        var n = Autenticacao.NormalizarNomeUsuario(nome);
        if (n is not null && await db.Usuarios.AnyAsync(u => u.NomeUsuario == n && u.Id != ignorarId, ct))
            throw new DuplicadoException($"O nome de usuário \"{n}\" já é de outra pessoa.");
        return n;
    }

    private async Task<MembroEquipe> MembroOuNovo(int? membroId, string nome, string email, CancellationToken ct)
    {
        if (membroId is not null)
            return await db.Equipe.FirstOrDefaultAsync(m => m.Id == membroId, ct)
                   ?? throw new NaoEncontradoException($"Membro {membroId} não encontrado.");
        var m = new MembroEquipe { Nome = nome, Email = email };
        db.Equipe.Add(m);
        return m;
    }

    private async Task<Usuario> Carregar(int id, CancellationToken ct) =>
        await db.Usuarios.Include(u => u.Membro).FirstOrDefaultAsync(u => u.Id == id, ct)
        ?? throw new NaoEncontradoException($"Usuário {id} não encontrado.");

    private static UsuarioDto Mapear(Usuario u) =>
        new(u.Id, u.Nome, u.Email, u.NomeUsuario, u.Perfil.ToString(), u.Ativo, u.TrocarSenha, u.MembroId, u.Membro?.Nome, u.UltimoAcesso, u.TemFinanceiro);
}
