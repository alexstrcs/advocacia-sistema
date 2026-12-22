using System.Security.Claims;
using System.Threading.RateLimiting;
using Advocacia.Api.Data;
using Advocacia.Api.Domain;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;

namespace Advocacia.Api.Infrastructure;

public static class Perfis
{
    public const string Administrador = nameof(PerfilUsuario.Administrador);
    /// <summary>Administrador e Advogado: configurações do dia a dia (equipe, modelos de mensagem).</summary>
    public const string Gestao = $"{nameof(PerfilUsuario.Administrador)},{nameof(PerfilUsuario.Advogado)}";
    /// <summary>Política: cobrança e valores (administrador ou quem tem acesso financeiro).</summary>
    public const string Financeiro = "Financeiro";
}

/// <summary>Login por e-mail e senha, com sessão em cookie (HttpOnly, SameSite=Strict).</summary>
public static class Autenticacao
{
    public const string ClaimCarimbo = "carimbo";
    public const string ClaimFinanceiro = "financeiro";
    public const string LimiteLogin = "login";

    public static IServiceCollection AddAutenticacao(this IServiceCollection services, IConfiguration config, IHostEnvironment env)
    {
        // Chaves que cifram o cookie: ficam na pasta de dados do escritório, senão todos saem a cada reinício.
        var pastaChaves = config["Seguranca:PastaChaves"] ?? "chaves";
        if (!Path.IsPathRooted(pastaChaves)) pastaChaves = Path.Combine(env.ContentRootPath, pastaChaves);
        services.AddDataProtection()
            .PersistKeysToFileSystem(new DirectoryInfo(pastaChaves))
            .SetApplicationName("advocacia");

        services.AddSingleton<IPasswordHasher<Usuario>, PasswordHasher<Usuario>>();

        services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
            .AddCookie(o =>
            {
                o.Cookie.Name = "advocacia.sessao";
                o.Cookie.HttpOnly = true;
                o.Cookie.SameSite = SameSiteMode.Strict;
                o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest; // em produção o site roda só em HTTPS
                o.ExpireTimeSpan = TimeSpan.FromHours(10);
                o.SlidingExpiration = true;
                // API: responde 401/403 em vez de redirecionar para uma página de login.
                o.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = StatusCodes.Status401Unauthorized; return Task.CompletedTask; };
                o.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = StatusCodes.Status403Forbidden; return Task.CompletedTask; };
                o.Events.OnValidatePrincipal = ValidarSessao;
            });

        // Toda a API exige login, salvo o que estiver marcado com [AllowAnonymous].
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
            .AddPolicy(Perfis.Financeiro, p => p.RequireAuthenticatedUser().RequireAssertion(ctx =>
                ctx.User.IsInRole(Perfis.Administrador) || ctx.User.HasClaim(ClaimFinanceiro, "1")));

        var limiteLogin = config.GetValue("Seguranca:TentativasLoginPorMinuto", 10);
        services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.AddPolicy(LimiteLogin, ctx => RateLimitPartition.GetFixedWindowLimiter(
                ctx.Connection.RemoteIpAddress?.ToString() ?? "?",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = limiteLogin, Window = TimeSpan.FromMinutes(1) }));
        });
        return services;
    }

    /// <summary>A cada requisição: o usuário ainda existe, está ativo e a senha/perfil não mudaram desde o login.</summary>
    private static async Task ValidarSessao(CookieValidatePrincipalContext ctx)
    {
        var id = ctx.Principal?.UsuarioId();
        var carimbo = ctx.Principal?.FindFirstValue(ClaimCarimbo);
        var db = ctx.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
        var valido = id is not null && await db.Usuarios.AsNoTracking()
            .AnyAsync(u => u.Id == id && u.Ativo && u.Carimbo == carimbo, ctx.HttpContext.RequestAborted);
        if (!valido)
        {
            ctx.RejectPrincipal();
            await ctx.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        }
    }

    public static ClaimsPrincipal Principal(Usuario u) => new(new ClaimsIdentity(
    [
        new Claim(ClaimTypes.NameIdentifier, u.Id.ToString()),
        new Claim(ClaimTypes.Name, u.Nome),
        new Claim(ClaimTypes.Role, u.Perfil.ToString()),
        new Claim(ClaimCarimbo, u.Carimbo),
        new Claim(ClaimFinanceiro, u.TemFinanceiro ? "1" : "0"),
    ], CookieAuthenticationDefaults.AuthenticationScheme));

    public static int? UsuarioId(this ClaimsPrincipal p) =>
        int.TryParse(p.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    /// <summary>
    /// Nome de usuário: 3 a 40 caracteres, letras sem acento, números, ponto, hífen ou sublinhado. Vazio = sem nome de usuário.
    /// </summary>
    public static string? NormalizarNomeUsuario(string? nome)
    {
        var n = nome?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(n)) return null;
        if (!System.Text.RegularExpressions.Regex.IsMatch(n, "^[a-z0-9][a-z0-9._-]{2,39}$"))
            throw new RegraNegocioException("O nome de usuário precisa ter de 3 a 40 caracteres: letras sem acento, números, ponto, hífen ou sublinhado (ex.: joao.silva).");
        return n;
    }

    /// <summary>Senha com pelo menos 8 caracteres, letras e números.</summary>
    public static void ValidarSenha(string? senha)
    {
        if (string.IsNullOrEmpty(senha) || senha.Length < 8 || !senha.Any(char.IsLetter) || !senha.Any(char.IsDigit))
            throw new RegraNegocioException("A senha precisa ter pelo menos 8 caracteres, com letras e números.");
    }
}

/// <summary>Secretaria não exclui nada: qualquer DELETE na API é recusado para esse perfil.</summary>
public class SecretariaNaoExcluiFilter : IAuthorizationFilter
{
    public void OnAuthorization(AuthorizationFilterContext ctx)
    {
        if (HttpMethods.IsDelete(ctx.HttpContext.Request.Method) && ctx.HttpContext.User.IsInRole(nameof(PerfilUsuario.Secretaria)))
            ctx.Result = new ObjectResult(new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = "Sem permissão",
                Detail = "O perfil Secretaria não pode excluir registros. Peça a um advogado ou administrador.",
            }) { StatusCode = StatusCodes.Status403Forbidden };
    }
}
