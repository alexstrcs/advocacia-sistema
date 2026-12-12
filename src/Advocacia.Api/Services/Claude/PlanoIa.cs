using Advocacia.Api.Data;
using Advocacia.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Advocacia.Api.Services.Claude;

/// <summary>Preço da API por milhão de tokens, em dólares.</summary>
public record PrecoModelo(decimal Entrada, decimal Saida, decimal CacheLeitura, decimal CacheEscrita);

/// <summary>Plano de IA do escritório: franquia mensal e pacotes adicionais. Valores em dólares de API, nunca mostrados ao escritório.</summary>
public class PlanoIaOptions
{
    public const string Secao = "PlanoIa";
    public string Nome { get; set; } = "Essencial";
    /// <summary>Quanto de API o plano cobre por mês, em dólares. 0 = sem limite.</summary>
    public decimal FranquiaMensalUsd { get; set; } = 25m;
    /// <summary>Quanto um pacote adicional soma à franquia do mês. 0 = o mesmo valor da franquia.</summary>
    public decimal ValorPacoteUsd { get; set; }
    /// <summary>Preço do pacote como aparece para o escritório, ex.: "R$ 99,00".</summary>
    public string PrecoPacote { get; set; } = "R$ 99,00";
    /// <summary>A partir deste percentual o indicador fica em alerta.</summary>
    public int AvisoPercentual { get; set; } = 80;
    /// <summary>Preços por modelo (substituem os padrões abaixo).</summary>
    public Dictionary<string, PrecoModelo> Precos { get; set; } = [];

    public static readonly Dictionary<string, PrecoModelo> PrecosPadrao = new()
    {
        ["claude-opus-5-5"] = new(4m, 20m, 0.20m, 5m),
        ["claude-sonnet-5-5"] = new(2m, 10m, 0.10m, 2.5m),
        ["claude-haiku-5-5"] = new(0.10m, 0.50m, 0.01m, 0.125m),
    };
}

public record UsoIaDto(
    bool Limitado, string Plano, int Percentual, string Nivel, string Mes, DateOnly RenovaEm,
    int PacotesNoMes, string PrecoPacote);

public record PacoteIaDto(int Id, string Mes, string? Preco, string? UsuarioNome, DateTime CriadoEm);

public class PlanoIa(AppDbContext db, IOptions<PlanoIaOptions> opcoes, TimeProvider relogio)
{
    private PlanoIaOptions O => opcoes.Value;

    public string MesAtual() => relogio.Agora().ToString("yyyy-MM");

    public decimal ValorPacote => O.ValorPacoteUsd > 0 ? O.ValorPacoteUsd : O.FranquiaMensalUsd;

    public decimal Custo(string modelo, long entrada, long cacheLeitura, long cacheEscrita, long saida)
    {
        var p = O.Precos.GetValueOrDefault(modelo) ?? PlanoIaOptions.PrecosPadrao.GetValueOrDefault(modelo)
                ?? PlanoIaOptions.PrecosPadrao["claude-opus-5-5"]; // modelo desconhecido: conta pelo mais caro
        return (entrada * p.Entrada + saida * p.Saida + cacheLeitura * p.CacheLeitura + cacheEscrita * p.CacheEscrita) / 1_000_000m;
    }

    /// <summary>Registra uma chamada (grava junto com o próximo SaveChanges).</summary>
    public UsoIa Registrar(string tipo, string modelo, int? conversaId, int? usuarioId,
        long entrada, long cacheLeitura, long cacheEscrita, long saida)
    {
        var uso = new UsoIa
        {
            Mes = MesAtual(), Em = relogio.GetUtcNow().UtcDateTime, Tipo = tipo, Modelo = modelo,
            ConversaId = conversaId, UsuarioId = usuarioId,
            Entrada = entrada, CacheLeitura = cacheLeitura, CacheEscrita = cacheEscrita, Saida = saida,
            CustoUsd = Custo(modelo, entrada, cacheLeitura, cacheEscrita, saida),
        };
        db.UsosIa.Add(uso);
        return uso;
    }

    private async Task<(decimal gasto, decimal limite, int pacotes)> Totais(CancellationToken ct)
    {
        var mes = MesAtual();
        // SQLite não soma decimal: soma em double e volta.
        var gasto = (decimal)await db.UsosIa.Where(u => u.Mes == mes).SumAsync(u => (double)u.CustoUsd, ct);
        var pacotes = await db.PacotesIa.Where(p => p.Mes == mes).ToListAsync(ct);
        return (gasto, O.FranquiaMensalUsd + pacotes.Sum(p => p.ValorUsd), pacotes.Count);
    }

    public async Task<UsoIaDto> SituacaoAsync(CancellationToken ct)
    {
        var hoje = relogio.Hoje();
        var renova = new DateOnly(hoje.Year, hoje.Month, 1).AddMonths(1);
        if (O.FranquiaMensalUsd <= 0)
            return new UsoIaDto(false, O.Nome, 0, "normal", MesAtual(), renova, 0, O.PrecoPacote);

        var (gasto, limite, pacotes) = await Totais(ct);
        var pct = limite <= 0 ? 100 : (int)Math.Min(100, Math.Floor(gasto / limite * 100));
        var nivel = pct >= 100 ? "esgotado" : pct >= O.AvisoPercentual ? "aviso" : "normal";
        return new UsoIaDto(true, O.Nome, pct, nivel, MesAtual(), renova, pacotes, O.PrecoPacote);
    }

    /// <summary>Recusa uma nova mensagem quando a franquia do mês acabou. A resposta em andamento sempre termina.</summary>
    public async Task VerificarAsync(CancellationToken ct)
    {
        if (O.FranquiaMensalUsd <= 0) return;
        var (gasto, limite, _) = await Totais(ct);
        if (gasto >= limite)
            throw new FranquiaIaEsgotadaException(
                "A franquia de IA deste mês acabou. Um administrador pode contratar um pacote adicional (clique no indicador de IA, no menu) ou ela renova no dia 1º.");
    }

    public async Task<PacoteIaDto> ContratarPacoteAsync(int usuarioId, string usuarioNome, CancellationToken ct)
    {
        if (O.FranquiaMensalUsd <= 0) throw new RegraNegocioException("Este plano não tem limite de uso de IA.");
        var p = new PacoteIa
        {
            Mes = MesAtual(), ValorUsd = ValorPacote, Preco = O.PrecoPacote,
            UsuarioId = usuarioId, UsuarioNome = usuarioNome, CriadoEm = relogio.GetUtcNow().UtcDateTime,
        };
        db.PacotesIa.Add(p);
        await db.SaveChangesAsync(ct);
        return new PacoteIaDto(p.Id, p.Mes, p.Preco, p.UsuarioNome, p.CriadoEm);
    }

    public async Task<List<PacoteIaDto>> PacotesAsync(CancellationToken ct) =>
        await db.PacotesIa.AsNoTracking().OrderByDescending(p => p.CriadoEm)
            .Select(p => new PacoteIaDto(p.Id, p.Mes, p.Preco, p.UsuarioNome, p.CriadoEm)).ToListAsync(ct);
}
