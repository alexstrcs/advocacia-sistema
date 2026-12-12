using Advocacia.Api.Domain;
using Anthropic.Exceptions;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Advocacia.Api.Infrastructure;

/// <summary>Converte exceções em respostas Problem Details (RFC 9457).</summary>
public class ApiExceptionHandler(IProblemDetailsService problemDetails, ILogger<ApiExceptionHandler> log) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext ctx, Exception ex, CancellationToken ct)
    {
        var (status, titulo) = ex switch
        {
            NaoEncontradoException => (StatusCodes.Status404NotFound, "Não encontrado"),
            DuplicadoException => (StatusCodes.Status409Conflict, "Registro duplicado"),
            NaoAutorizadoException => (StatusCodes.Status401Unauthorized, "Acesso negado"),
            FranquiaIaEsgotadaException => (StatusCodes.Status402PaymentRequired, "Franquia de IA esgotada"),
            RegraNegocioException => (StatusCodes.Status422UnprocessableEntity, "Regra de negócio"),
            ClaudeIndisponivelException => (StatusCodes.Status503ServiceUnavailable, "Claude indisponível"),
            AnthropicRateLimitException => (StatusCodes.Status429TooManyRequests, "Limite de uso do Claude atingido"),
            AnthropicApiException => (StatusCodes.Status502BadGateway, "Erro na API do Claude"),
            _ => (StatusCodes.Status500InternalServerError, "Erro interno"),
        };

        if (status >= 500) log.LogError(ex, "Erro tratando {Path}", ctx.Request.Path);

        ctx.Response.StatusCode = status;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = ctx,
            Exception = ex,
            ProblemDetails = new ProblemDetails
            {
                Status = status,
                Title = titulo,
                Detail = status == 500 ? "Ocorreu um erro inesperado." : ex.Message,
            },
        });
    }
}
