using Advocacia.Api.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Advocacia.Api.Contracts;
using Advocacia.Api.Data;
using Advocacia.Api.Domain;
using Advocacia.Api.Services.DataJud;
using Advocacia.Api.Services.GoogleAgenda;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Advocacia.Api.Controllers;

/// <summary>Situação das integrações (DataJud e Google Agenda).</summary>
[ApiController]
[Route("api/integracoes")]
public class IntegracoesController(
    AppDbContext db, IOptions<DataJudOptions> datajud, IGoogleAgenda google, SincronizacaoAgenda sincronizacao) : ControllerBase
{
    [HttpGet]
    public async Task<IntegracoesDto> Situacao(CancellationToken ct)
    {
        var ativos = db.Processos.AsNoTracking().Where(p => !AndamentosService.SemConsulta.Contains(p.Status));
        var comNumero = await ativos.Where(p => p.Numero != null && p.Numero != "").ToListAsync(ct);
        var monitorados = comNumero.Where(p => TribunaisDataJud.Alias(p.Numero) is not null).ToList();
        var semNumero = await ativos.CountAsync(ct) - monitorados.Count;

        var pendentes = await db.Compromissos.CountAsync(c => !c.GoogleSincronizado, ct)
                        + await db.ExclusoesGoogle.CountAsync(ct);
        var ultimoErro = await db.Compromissos.Where(c => c.GoogleErro != null).Select(c => c.GoogleErro).FirstOrDefaultAsync(ct);

        return new IntegracoesDto(
            new DataJudSituacao(datajud.Value.ConsultaAutomatica, datajud.Value.HoraConsulta, monitorados.Count, semNumero,
                monitorados.Count(p => p.DataJudErro != null), monitorados.Max(p => p.DataJudConsultadoEm)),
            new GoogleAgendaSituacao(google.Configurado, google.CalendarioId, google.EmailContaServico,
                google.Configurado ? pendentes : 0, ultimoErro));
    }

    /// <summary>Testa o acesso à agenda, envia os compromissos de hoje em diante e traz o que foi feito direto no Google.</summary>
    [Authorize(Roles = Perfis.Gestao)]
    [HttpPost("google-agenda/enviar-todos")]
    public async Task<TesteGoogleDto> EnviarTodos(CancellationToken ct)
    {
        if (!google.Configurado)
            throw new RegraNegocioException("O Google Agenda ainda não foi configurado. Veja o passo a passo nesta tela.");
        string nome;
        try { nome = await google.TestarAsync(ct); }
        catch (GoogleAgendaException ex) { throw new RegraNegocioException(ex.Message); }

        // Primeiro traz o que mudou no Google; senão o reenvio de tudo apagaria essas mudanças.
        int recebidos;
        try { recebidos = await sincronizacao.ReceberAsync(ct); }
        catch (GoogleAgendaException ex) { throw new RegraNegocioException(ex.Message); }
        var marcados = await sincronizacao.MarcarFuturosAsync(ct);
        var enviados = await sincronizacao.EnviarPendentesAsync(ct);
        return new TesteGoogleDto(nome, marcados, enviados, recebidos);
    }
}
