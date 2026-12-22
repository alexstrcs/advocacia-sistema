using System.ComponentModel.DataAnnotations;
using Advocacia.Api.Data;
using Advocacia.Api.Domain;
using Advocacia.Api.Infrastructure;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace Advocacia.Api.Controllers;

public record EntrarRequest([Required] string Email, [Required] string Senha);
public record PrimeiroAcessoRequest([Required, MaxLength(100)] string Nome, [Required, EmailAddress, MaxLength(200)] string Email, [Required] string Senha);
public record TrocarSenhaRequest([Required] string SenhaAtual, [Required] string NovaSenha);
public record UsuarioLogado(int Id, string Nome, string Email, string Perfil, bool TrocarSenha, int? MembroId, bool Financeiro);
public record SituacaoAcesso(bool PrecisaConfigurar, string Escritorio, UsuarioLogado? Usuario);

/// <summary>Entrar, sair, primeiro acesso e troca de senha.</summary>
[ApiController]
[Route("api/auth")]
public class AuthController(AppDbContext db, IPasswordHasher<Usuario> hasher, IConfiguration config, TimeProvider relogio) : ControllerBase
{
    private const int TentativasAntesDeBloquear = 5;
    private static readonly TimeSpan TempoBloqueio = TimeSpan.FromMinutes(15);

    /// <summary>Diz se já existe usuário (senão a tela pede o primeiro administrador) e quem está logado.</summary>
    [AllowAnonymous]
    [HttpGet("situacao")]
    public async Task<SituacaoAcesso> Situacao(CancellationToken ct)
    {
        var precisa = !await db.Usuarios.AnyAsync(ct);
        UsuarioLogado? atual = null;
        if (User.UsuarioId() is { } id)
        {
            var u = await db.Usuarios.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
            if (u is not null) atual = Mapear(u);
        }
        return new SituacaoAcesso(precisa, config["Escritorio:Nome"] ?? "Escritório", atual);
    }

    /// <summary>Cria o primeiro administrador. Só funciona enquanto não houver nenhum usuário.</summary>
    [AllowAnonymous]
    [EnableRateLimiting(Autenticacao.LimiteLogin)]
    [HttpPost("primeiro-acesso")]
    public async Task<UsuarioLogado> PrimeiroAcesso(PrimeiroAcessoRequest req, CancellationToken ct)
    {
        if (await db.Usuarios.AnyAsync(ct))
            throw new RegraNegocioException("O sistema já tem usuários. Entre com o seu e-mail e senha.");
        Autenticacao.ValidarSenha(req.Senha);

        var email = req.Email.Trim().ToLowerInvariant();
        var membro = await db.Equipe.FirstOrDefaultAsync(m => m.Email != null && m.Email.ToLower() == email, ct);
        if (membro is null)
        {
            membro = new MembroEquipe { Nome = req.Nome.Trim(), Email = email };
            db.Equipe.Add(membro);
        }
        var u = new Usuario
        {
            Nome = req.Nome.Trim(), Email = email, SenhaHash = "", Perfil = PerfilUsuario.Administrador,
            Membro = membro, CriadoEm = Agora(), UltimoAcesso = Agora(),
        };
        u.SenhaHash = hasher.HashPassword(u, req.Senha);
        db.Usuarios.Add(u);
        await db.SaveChangesAsync(ct);
        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, Autenticacao.Principal(u));
        return Mapear(u);
    }

    [AllowAnonymous]
    [EnableRateLimiting(Autenticacao.LimiteLogin)]
    [HttpPost("entrar")]
    public async Task<UsuarioLogado> Entrar(EntrarRequest req, CancellationToken ct)
    {
        const string invalido = "E-mail ou senha incorretos.";
        var email = req.Email.Trim().ToLowerInvariant();
        var u = await db.Usuarios.FirstOrDefaultAsync(x => x.Email == email, ct);
        if (u is null || !u.Ativo) throw new NaoAutorizadoException(invalido);

        var agora = Agora();
        if (u.BloqueadoAte > agora)
            throw new NaoAutorizadoException($"Acesso bloqueado por excesso de tentativas. Tente de novo depois das {u.BloqueadoAte.Value.AddHours(-3):HH:mm}.");

        var resultado = hasher.VerifyHashedPassword(u, u.SenhaHash, req.Senha);
        if (resultado == PasswordVerificationResult.Failed)
        {
            u.TentativasFalhas++;
            if (u.TentativasFalhas >= TentativasAntesDeBloquear)
            {
                u.BloqueadoAte = agora + TempoBloqueio;
                u.TentativasFalhas = 0;
            }
            await db.SaveChangesAsync(ct);
            throw new NaoAutorizadoException(invalido);
        }
        if (resultado == PasswordVerificationResult.SuccessRehashNeeded) u.SenhaHash = hasher.HashPassword(u, req.Senha);
        u.TentativasFalhas = 0;
        u.BloqueadoAte = null;
        u.UltimoAcesso = agora;
        await db.SaveChangesAsync(ct);
        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, Autenticacao.Principal(u));
        return Mapear(u);
    }

    [AllowAnonymous]
    [HttpPost("sair")]
    public async Task<IActionResult> Sair()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return NoContent();
    }

    [HttpPost("trocar-senha")]
    public async Task<UsuarioLogado> TrocarSenha(TrocarSenhaRequest req, CancellationToken ct)
    {
        var u = await db.Usuarios.FirstAsync(x => x.Id == User.UsuarioId(), ct);
        if (hasher.VerifyHashedPassword(u, u.SenhaHash, req.SenhaAtual) == PasswordVerificationResult.Failed)
            throw new RegraNegocioException("A senha atual não confere.");
        Autenticacao.ValidarSenha(req.NovaSenha);
        if (req.NovaSenha == req.SenhaAtual) throw new RegraNegocioException("A nova senha precisa ser diferente da atual.");
        u.SenhaHash = hasher.HashPassword(u, req.NovaSenha);
        u.TrocarSenha = false;
        u.Carimbo = Guid.NewGuid().ToString("N"); // derruba as outras sessões
        await db.SaveChangesAsync(ct);
        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, Autenticacao.Principal(u));
        return Mapear(u);
    }

    private DateTime Agora() => relogio.GetUtcNow().UtcDateTime;

    internal static UsuarioLogado Mapear(Usuario u) => new(u.Id, u.Nome, u.Email, u.Perfil.ToString(), u.TrocarSenha, u.MembroId, u.TemFinanceiro);
}
