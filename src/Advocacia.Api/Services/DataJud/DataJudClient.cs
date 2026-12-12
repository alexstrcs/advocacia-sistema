using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Advocacia.Api.Domain;
using Microsoft.Extensions.Options;

namespace Advocacia.Api.Services.DataJud;

public class DataJudOptions
{
    public const string Secao = "DataJud";

    /// <summary>
    /// Chave pública do CNJ. Ela muda de tempos em tempos: a vigente fica em
    /// https://datajud-wiki.cnj.jus.br/api-publica/acesso
    /// </summary>
    public string ApiKey { get; set; } = "TXpyMllLSUJIOW84aDU4bldtY2M6ZnQxaTN0WkxRcENaanQzWU9aRGw2dw==";
    public string Url { get; set; } = "https://api-publica.datajud.cnj.jus.br/";
    /// <summary>Liga a consulta diária automática dos processos ativos.</summary>
    public bool ConsultaAutomatica { get; set; } = true;
    /// <summary>Hora (Brasília) a partir da qual a consulta do dia roda.</summary>
    public int HoraConsulta { get; set; } = 7;
}

public record MovimentoDataJud(int Codigo, string Nome, DateTime DataHora, string? Complemento);

public record ProcessoDataJud(string? Grau, string? Classe, string? OrgaoJulgador, List<MovimentoDataJud> Movimentos);

public interface IDataJudClient
{
    /// <summary>Busca o processo pelo número CNJ no tribunal indicado pelo próprio número.</summary>
    Task<List<ProcessoDataJud>> BuscarAsync(string numeroCnj, CancellationToken ct);
}

public class DataJudException(string mensagem) : Exception(mensagem);

public class DataJudClient(HttpClient http, IOptions<DataJudOptions> opcoes) : IDataJudClient
{
    public async Task<List<ProcessoDataJud>> BuscarAsync(string numeroCnj, CancellationToken ct)
    {
        var numero = CpfCnpj.SomenteDigitos(numeroCnj);
        var alias = TribunaisDataJud.Alias(numero)
                    ?? throw new DataJudException("Número CNJ inválido ou de tribunal não atendido pelo DataJud (use os 20 dígitos: NNNNNNN-DD.AAAA.J.TR.OOOO).");

        using var pedido = new HttpRequestMessage(HttpMethod.Post, new Uri(new Uri(opcoes.Value.Url), $"api_publica_{alias}/_search"));
        pedido.Headers.Authorization = new AuthenticationHeaderValue("APIKey", opcoes.Value.ApiKey);
        pedido.Content = new StringContent(
            JsonSerializer.Serialize(new { query = new { match = new { numeroProcesso = numero } } }),
            Encoding.UTF8, "application/json");

        HttpResponseMessage resposta;
        try { resposta = await http.SendAsync(pedido, ct); }
        catch (HttpRequestException ex) { throw new DataJudException($"Sem conexão com o DataJud: {ex.Message}"); }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested) { throw new DataJudException("O DataJud demorou demais para responder. Tente de novo mais tarde."); }

        using (resposta)
        {
            if (resposta.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                throw new DataJudException("O DataJud recusou a chave. O CNJ troca a chave pública de tempos em tempos: copie a atual em datajud-wiki.cnj.jus.br/api-publica/acesso e coloque em DataJud:ApiKey.");
            if (!resposta.IsSuccessStatusCode)
                throw new DataJudException($"O DataJud respondeu com erro {(int)resposta.StatusCode}. Tente de novo mais tarde.");

            using var json = await JsonDocument.ParseAsync(await resposta.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            return Ler(json.RootElement);
        }
    }

    public static List<ProcessoDataJud> Ler(JsonElement raiz)
    {
        var lista = new List<ProcessoDataJud>();
        if (!raiz.TryGetProperty("hits", out var hits) || !hits.TryGetProperty("hits", out var itens)) return lista;

        foreach (var item in itens.EnumerateArray())
        {
            if (!item.TryGetProperty("_source", out var s)) continue;
            var movimentos = new List<MovimentoDataJud>();
            if (s.TryGetProperty("movimentos", out var movs) && movs.ValueKind == JsonValueKind.Array)
            {
                foreach (var m in movs.EnumerateArray())
                {
                    if (!m.TryGetProperty("dataHora", out var dh) || !dh.TryGetDateTime(out var quando)) continue;
                    var complementos = m.TryGetProperty("complementosTabelados", out var c) && c.ValueKind == JsonValueKind.Array
                        ? string.Join("; ", c.EnumerateArray().Select(x => Texto(x, "nome")).Where(x => !string.IsNullOrWhiteSpace(x)))
                        : "";
                    movimentos.Add(new MovimentoDataJud(
                        m.TryGetProperty("codigo", out var cod) && cod.TryGetInt32(out var codigo) ? codigo : 0,
                        Texto(m, "nome") ?? "Movimentação",
                        quando.ToUniversalTime(),
                        complementos.Length > 0 ? complementos : null));
                }
            }

            lista.Add(new ProcessoDataJud(
                Texto(s, "grau"),
                s.TryGetProperty("classe", out var classe) ? Texto(classe, "nome") : null,
                s.TryGetProperty("orgaoJulgador", out var orgao) ? Texto(orgao, "nome") : null,
                movimentos));
        }
        return lista;
    }

    private static string? Texto(JsonElement e, string nome) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(nome, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}

/// <summary>Descobre o tribunal (alias do DataJud) pelo número CNJ: NNNNNNN-DD.AAAA.J.TR.OOOO.</summary>
public static class TribunaisDataJud
{
    private static readonly string[] Estados =
    [
        "ac", "al", "ap", "am", "ba", "ce", "df", "es", "go", "ma", "mt", "ms", "mg", "pa",
        "pb", "pr", "pe", "pi", "rj", "rn", "rs", "ro", "rr", "sc", "se", "sp", "to",
    ];

    public static string? Alias(string? numero)
    {
        var d = CpfCnpj.SomenteDigitos(numero ?? "");
        if (d.Length != 20) return null;
        var justica = d[13];
        var tr = int.Parse(d.Substring(14, 2));
        string? Estado() => tr is >= 1 and <= 27 ? Estados[tr - 1] : null;

        return justica switch
        {
            '3' => "stj",
            '4' => tr is >= 1 and <= 6 ? $"trf{tr}" : null,
            '5' => tr == 0 ? "tst" : tr is >= 1 and <= 24 ? $"trt{tr}" : null,
            '6' => tr == 0 ? "tse" : Estado() is { } uf ? $"tre-{(uf == "df" ? "dft" : uf)}" : null,
            '7' => "stm",
            '8' => Estado() is { } uf ? (uf == "df" ? "tjdft" : $"tj{uf}") : null,
            '9' => tr switch { 13 => "tjmmg", 21 => "tjmrs", 26 => "tjmsp", _ => null },
            _ => null,
        };
    }

    /// <summary>Nome curto para mostrar, ex.: TJRS, TRF4, TRT4.</summary>
    public static string? Sigla(string? numero) => Alias(numero)?.ToUpperInvariant();
}
