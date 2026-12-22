using System.Security.Claims;
using Advocacia.Api.Contracts;
using Advocacia.Api.Services;
using Advocacia.Api.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Advocacia.Api.Controllers;

/// <summary>Cobranças dos clientes: valor, parcelas, processos ligados e as baixas pelo valor pago de fato.
/// Só administrador e quem tem acesso financeiro.</summary>
[ApiController]
[Authorize(Policy = Perfis.Financeiro)]
[Route("api/cobrancas")]
public class CobrancasController(CobrancaService cobrancas) : ControllerBase
{
    /// <param name="situacao">abertas (padrão), atrasadas, quitadas ou todas.</param>
    [HttpGet]
    public Task<ListaCobrancas> Listar(string? busca, int? clienteId, string? situacao, CancellationToken ct) =>
        cobrancas.ListarAsync(busca, clienteId, situacao, ct);

    [HttpGet("{id:int}")]
    public Task<CobrancaDetalhe> Obter(int id, CancellationToken ct) => cobrancas.ObterAsync(id, ct);

    [HttpPost]
    public async Task<ActionResult<CobrancaDetalhe>> Criar(CobrancaRequest req, CancellationToken ct)
    {
        var c = await cobrancas.CriarAsync(req, ct);
        return CreatedAtAction(nameof(Obter), new { id = c.Resumo.Id }, c);
    }

    [HttpPut("{id:int}")]
    public Task<CobrancaDetalhe> Atualizar(int id, CobrancaRequest req, CancellationToken ct) => cobrancas.AtualizarAsync(id, req, ct);

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Excluir(int id, CancellationToken ct)
    {
        await cobrancas.ExcluirAsync(id, ct);
        return NoContent();
    }

    [HttpPost("{id:int}/pagamentos")]
    public Task<CobrancaDetalhe> Pagar(int id, PagamentoRequest req, CancellationToken ct) =>
        cobrancas.PagarAsync(id, req, User.FindFirstValue(ClaimTypes.Name), ct);

    [HttpDelete("{id:int}/pagamentos/{pagamentoId:int}")]
    public Task<CobrancaDetalhe> ExcluirPagamento(int id, int pagamentoId, CancellationToken ct) =>
        cobrancas.ExcluirPagamentoAsync(id, pagamentoId, ct);
}
