using Advocacia.Api.Contracts;
using Advocacia.Api.Data;
using Advocacia.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Advocacia.Api.Services;

/// <summary>Regras da cobrança, usadas pela tela e pelos agentes de IA.</summary>
public class CobrancaService(AppDbContext db, TimeProvider relogio)
{
    /// <param name="situacao">abertas (padrão), atrasadas, quitadas ou todas.</param>
    public async Task<ListaCobrancas> ListarAsync(string? busca, int? clienteId, string? situacao, CancellationToken ct)
    {
        var q = Consulta();
        if (clienteId is not null) q = q.Where(c => c.ClienteId == clienteId);
        if (!string.IsNullOrWhiteSpace(busca))
        {
            var termo = TextoBusca.Normalizar(busca);
            q = q.Where(c => c.Cliente!.NomeBusca.Contains(termo) || c.Descricao.Contains(busca.Trim()));
        }

        var hoje = relogio.Hoje();
        var todas = (await q.ToListAsync(ct)).Select(c => Resumo(c, hoje)).ToList();

        // Totais sempre de todas as cobranças (do cliente, se filtrado), não só das que aparecem.
        var inicioMes = new DateOnly(hoje.Year, hoje.Month, 1);
        var recebidoMes = await db.Pagamentos.Where(p => p.Data >= inicioMes)
            .Where(p => clienteId == null || db.Cobrancas.Any(c => c.Id == p.CobrancaId && c.ClienteId == clienteId))
            .Select(p => p.Valor).ToListAsync(ct);
        var totais = new CobrancaTotais(
            todas.Sum(c => Math.Max(0, c.Saldo)), todas.Sum(c => c.ValorAtrasado), recebidoMes.Sum(),
            todas.Count(c => c.Situacao == "Atrasada"));

        var itens = (situacao?.ToLowerInvariant() ?? "abertas") switch
        {
            "todas" => todas,
            "quitadas" => todas.Where(c => c.Situacao == "Quitada").ToList(),
            "atrasadas" => todas.Where(c => c.Situacao == "Atrasada").ToList(),
            _ => todas.Where(c => c.Situacao != "Quitada").ToList(),
        };
        // Atrasadas primeiro, depois pelo próximo vencimento.
        itens = itens.OrderBy(c => c.Situacao == "Atrasada" ? 0 : c.Situacao == "EmDia" ? 1 : 2)
            .ThenBy(c => c.ProximoVencimento ?? DateOnly.MaxValue).ThenBy(c => c.ClienteNome).ToList();
        return new ListaCobrancas(itens, totais);
    }

    public async Task<CobrancaDetalhe> ObterAsync(int id, CancellationToken ct)
    {
        var c = await Consulta().FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NaoEncontradoException($"Cobrança {id} não encontrada.");
        var hoje = relogio.Hoje();
        return new CobrancaDetalhe(
            Resumo(c, hoje), c.PrimeiroVencimento, c.Observacoes,
            c.Processos.OrderBy(p => p.Titulo).Select(p => new ProcessoCobranca(p.Id, p.Titulo, p.Numero)).ToList(),
            CalculoCobranca.Parcelas(c.ValorTotal, c.Parcelas, c.PrimeiroVencimento, c.Pagamentos.Sum(p => p.Valor), hoje),
            c.Pagamentos.OrderByDescending(p => p.Data).ThenByDescending(p => p.Id)
                .Select(p => new PagamentoDto(p.Id, p.Data, p.Valor, p.Forma, p.Observacao, p.UsuarioNome)).ToList());
    }

    public async Task<CobrancaDetalhe> CriarAsync(CobrancaRequest req, CancellationToken ct)
    {
        var c = new Cobranca { Descricao = "", CriadaEm = relogio.GetUtcNow().UtcDateTime };
        await Aplicar(c, req, ct);
        db.Cobrancas.Add(c);
        await db.SaveChangesAsync(ct);
        return await ObterAsync(c.Id, ct);
    }

    public async Task<CobrancaDetalhe> AtualizarAsync(int id, CobrancaRequest req, CancellationToken ct)
    {
        var c = await Carregar(id, ct);
        await Aplicar(c, req, ct);
        await db.SaveChangesAsync(ct);
        return await ObterAsync(id, ct);
    }

    public async Task ExcluirAsync(int id, CancellationToken ct)
    {
        db.Cobrancas.Remove(await Carregar(id, ct));
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Dá baixa no valor que o cliente pagou (pode ser diferente da parcela).</summary>
    public async Task<CobrancaDetalhe> PagarAsync(int id, PagamentoRequest req, string? usuarioNome, CancellationToken ct)
    {
        await Carregar(id, ct);
        if (req.Valor <= 0) throw new RegraNegocioException("Informe o valor pago.");
        var hoje = relogio.Hoje();
        var data = req.Data ?? hoje;
        if (data > hoje.AddDays(1)) throw new RegraNegocioException("A data do pagamento não pode ser no futuro.");
        db.Pagamentos.Add(new Pagamento
        {
            CobrancaId = id, Data = data, Valor = Math.Round(req.Valor, 2),
            Forma = Vazio(req.Forma), Observacao = Vazio(req.Observacao),
            UsuarioNome = usuarioNome, CriadoEm = relogio.GetUtcNow().UtcDateTime,
        });
        await db.SaveChangesAsync(ct);
        return await ObterAsync(id, ct);
    }

    public async Task<CobrancaDetalhe> ExcluirPagamentoAsync(int id, int pagamentoId, CancellationToken ct)
    {
        var p = await db.Pagamentos.FirstOrDefaultAsync(x => x.Id == pagamentoId && x.CobrancaId == id, ct)
                ?? throw new NaoEncontradoException("Pagamento não encontrado.");
        db.Pagamentos.Remove(p);
        await db.SaveChangesAsync(ct);
        return await ObterAsync(id, ct);
    }

    private IQueryable<Cobranca> Consulta() => db.Cobrancas.AsNoTracking()
        .Include(c => c.Cliente).Include(c => c.Processos).Include(c => c.Pagamentos).AsSplitQuery();

    private async Task<Cobranca> Carregar(int id, CancellationToken ct) =>
        await db.Cobrancas.Include(c => c.Processos).FirstOrDefaultAsync(c => c.Id == id, ct)
        ?? throw new NaoEncontradoException($"Cobrança {id} não encontrada.");

    private async Task Aplicar(Cobranca c, CobrancaRequest req, CancellationToken ct)
    {
        // Os agentes chamam direto, sem a validação dos atributos do request: confere aqui também.
        if (string.IsNullOrWhiteSpace(req.Descricao)) throw new RegraNegocioException("Diga do que é a cobrança.");
        if (req.ValorTotal <= 0) throw new RegraNegocioException("Informe o valor total.");
        if (req.Parcelas is < 1 or > 360) throw new RegraNegocioException("Número de parcelas entre 1 e 360.");
        if (!await db.Clientes.AnyAsync(x => x.Id == req.ClienteId, ct)) throw new RegraNegocioException("Cliente não encontrado.");
        var ids = (req.ProcessoIds ?? []).Distinct().ToList();
        var processos = await db.Processos.Where(p => ids.Contains(p.Id)).ToListAsync(ct);
        if (processos.Count != ids.Count) throw new RegraNegocioException("Processo não encontrado.");
        if (processos.Any(p => p.ClienteId != req.ClienteId))
            throw new RegraNegocioException("Só dá para ligar processos do próprio cliente.");

        c.ClienteId = req.ClienteId;
        c.Descricao = req.Descricao.Trim();
        c.ValorTotal = Math.Round(req.ValorTotal, 2);
        c.Parcelas = req.Parcelas;
        c.PrimeiroVencimento = req.PrimeiroVencimento;
        c.Observacoes = Vazio(req.Observacoes);
        c.Processos.Clear();
        c.Processos.AddRange(processos);
    }

    private static CobrancaResumo Resumo(Cobranca c, DateOnly hoje)
    {
        var pago = c.Pagamentos.Sum(p => p.Valor);
        var parcelas = CalculoCobranca.Parcelas(c.ValorTotal, c.Parcelas, c.PrimeiroVencimento, pago, hoje);
        var atrasadas = parcelas.Where(p => p.Situacao == SituacaoParcela.Atrasada).ToList();
        var proxima = parcelas.FirstOrDefault(p => p.Situacao != SituacaoParcela.Paga);
        var saldo = c.ValorTotal - pago;
        var situacao = saldo <= 0 ? "Quitada" : atrasadas.Count > 0 ? "Atrasada" : "EmDia";
        return new CobrancaResumo(
            c.Id, c.ClienteId, c.Cliente?.Nome ?? "", c.Descricao, c.ValorTotal, c.Parcelas, parcelas[0].Valor,
            pago, saldo, parcelas.Count(p => p.Situacao == SituacaoParcela.Paga), atrasadas.Count, atrasadas.Sum(p => p.Falta),
            proxima?.Vencimento, proxima?.Falta, situacao,
            c.Processos.OrderBy(p => p.Titulo).Select(p => p.Numero ?? p.Titulo).ToList());
    }

    private static string? Vazio(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
