using Advocacia.Api.Data;
using Advocacia.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Advocacia.Api.Services.DataJud;

public record ResultadoConsulta(int ProcessoId, int Novas, string? Erro);

/// <summary>Consulta o DataJud e grava os andamentos novos de cada processo.</summary>
public class AndamentosService(AppDbContext db, IDataJudClient datajud, TimeProvider relogio, ILogger<AndamentosService> log)
{
    /// <summary>Status em que o processo deixa de ser consultado automaticamente.</summary>
    public static readonly StatusProcesso[] SemConsulta = [StatusProcesso.Arquivado, StatusProcesso.Encerrado];

    public async Task<ResultadoConsulta> AtualizarAsync(int processoId, CancellationToken ct)
    {
        var p = await db.Processos.FirstOrDefaultAsync(x => x.Id == processoId, ct)
                ?? throw new NaoEncontradoException($"Processo {processoId} não encontrado.");
        if (string.IsNullOrWhiteSpace(p.Numero))
            throw new RegraNegocioException("Informe o número CNJ do processo para buscar os andamentos.");

        var agora = relogio.GetUtcNow().UtcDateTime;
        p.DataJudConsultadoEm = agora;
        try
        {
            var encontrados = await datajud.BuscarAsync(p.Numero, ct);
            if (encontrados.Count == 0)
            {
                p.DataJudErro = "Processo não encontrado no DataJud. Confira o número; processos novos ou em segredo de justiça podem não aparecer.";
                await db.SaveChangesAsync(ct);
                return new ResultadoConsulta(p.Id, 0, p.DataJudErro);
            }

            var primeiraVez = !await db.Movimentacoes.AnyAsync(m => m.ProcessoId == p.Id, ct);
            var chaves = (await db.Movimentacoes.Where(m => m.ProcessoId == p.Id).Select(m => m.Chave).ToListAsync(ct))
                .ToHashSet();

            var novas = 0;
            foreach (var instancia in encontrados)
            {
                foreach (var m in instancia.Movimentos)
                {
                    var chave = $"{instancia.Grau}|{m.Codigo}|{m.DataHora:O}|{m.Complemento}";
                    if (chave.Length > 400) chave = chave[..400];
                    if (!chaves.Add(chave)) continue;
                    db.Movimentacoes.Add(new Movimentacao
                    {
                        ProcessoId = p.Id,
                        DataHora = m.DataHora,
                        Nome = m.Nome.Length > 300 ? m.Nome[..300] : m.Nome,
                        Complemento = m.Complemento,
                        Codigo = m.Codigo,
                        Grau = instancia.Grau,
                        Chave = chave,
                        // Na primeira importação o histórico todo entra como já visto: "novo" é só o que chegar depois.
                        Lida = primeiraVez,
                        ImportadaEm = agora,
                    });
                    novas++;
                }
            }

            // Dados da instância mais recente (a que teve o último andamento).
            var atual = encontrados.OrderByDescending(i => i.Movimentos.Select(m => m.DataHora).DefaultIfEmpty().Max()).First();
            p.ClasseJudicial = atual.Classe ?? p.ClasseJudicial;
            p.OrgaoJulgador = atual.OrgaoJulgador ?? p.OrgaoJulgador;
            if (string.IsNullOrWhiteSpace(p.Tribunal)) p.Tribunal = TribunaisDataJud.Sigla(p.Numero);
            p.DataJudErro = null;
            await db.SaveChangesAsync(ct);
            return new ResultadoConsulta(p.Id, primeiraVez ? 0 : novas, null);
        }
        catch (DataJudException ex)
        {
            p.DataJudErro = ex.Message;
            await db.SaveChangesAsync(ct);
            return new ResultadoConsulta(p.Id, 0, ex.Message);
        }
    }

    /// <summary>Consulta os processos em andamento com número CNJ (opcional: só os não consultados desde a data).</summary>
    public async Task<List<ResultadoConsulta>> AtualizarTodosAsync(CancellationToken ct, DateTime? naoConsultadosDesde = null)
    {
        var q = db.Processos.Where(p => p.Numero != null && p.Numero != "" && !SemConsulta.Contains(p.Status));
        if (naoConsultadosDesde is { } desde)
            q = q.Where(p => p.DataJudConsultadoEm == null || p.DataJudConsultadoEm < desde);
        var ids = await q.OrderBy(p => p.DataJudConsultadoEm).Select(p => p.Id).ToListAsync(ct);
        if (ids.Count == 0) return [];
        var resultados = new List<ResultadoConsulta>();
        foreach (var id in ids)
        {
            resultados.Add(await AtualizarAsync(id, ct));
            db.ChangeTracker.Clear();
            await Task.Delay(TimeSpan.FromMilliseconds(300), relogio, ct); // não sobrecarregar a API pública
        }
        log.LogInformation("DataJud: {Total} processos consultados, {Novas} andamentos novos, {Erros} com erro.",
            resultados.Count, resultados.Sum(r => r.Novas), resultados.Count(r => r.Erro != null));
        return resultados;
    }
}
