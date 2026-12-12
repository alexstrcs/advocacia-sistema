using System.Security.Claims;
using Advocacia.Api.Domain;
using Advocacia.Api.Infrastructure;
using Advocacia.Api.Services.Claude;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Advocacia.Api.Controllers;

public record ContratarPacoteRequest(bool Confirmo);

/// <summary>Uso da IA no mês (em % do plano) e pacotes adicionais.</summary>
[ApiController]
[Route("api/ia")]
public class IaController(PlanoIa plano) : ControllerBase
{
    [HttpGet("uso")]
    public Task<UsoIaDto> Uso(CancellationToken ct) => plano.SituacaoAsync(ct);

    [Authorize(Roles = Perfis.Administrador)]
    [HttpGet("pacotes")]
    public Task<List<PacoteIaDto>> Pacotes(CancellationToken ct) => plano.PacotesAsync(ct);

    /// <summary>Contrata mais um pacote para o mês atual; ele entra na próxima fatura do escritório.</summary>
    [Authorize(Roles = Perfis.Administrador)]
    [HttpPost("pacotes")]
    public Task<PacoteIaDto> Contratar(ContratarPacoteRequest req, CancellationToken ct)
    {
        if (!req.Confirmo) throw new RegraNegocioException("Confirme a contratação do pacote.");
        return plano.ContratarPacoteAsync(User.UsuarioId()!.Value, User.FindFirstValue(ClaimTypes.Name) ?? "", ct);
    }
}
