using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Advocacia.Api.Contracts;
using Advocacia.Api.Domain;

namespace Advocacia.Tests;

public class CobrancaTests(ApiFactory f) : IClassFixture<ApiFactory>
{
    private readonly HttpClient _http = f.CreateClient();
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    private static readonly DateOnly Hoje = new(2026, 6, 15);

    private async Task<T> Enviar<T>(HttpMethod metodo, string url, object? corpo = null)
    {
        var r = await _http.SendAsync(new HttpRequestMessage(metodo, url) { Content = corpo is null ? null : JsonContent.Create(corpo, options: Json) });
        Assert.True(r.IsSuccessStatusCode, $"{url}: {(int)r.StatusCode} {await r.Content.ReadAsStringAsync()}");
        return (await r.Content.ReadFromJsonAsync<T>(Json))!;
    }

    [Fact]
    public void Parcelas_iguais_com_os_centavos_na_ultima()
    {
        Assert.Equal([333.33m, 333.33m, 333.34m], CalculoCobranca.ValoresParcelas(1000m, 3));
        Assert.Equal([500m], CalculoCobranca.ValoresParcelas(500m, 1));
    }

    [Fact]
    public void Pagamento_a_mais_abate_a_proxima_e_a_menos_deixa_parcial()
    {
        // 4x de 250, vencendo dia 10 de março a junho. Pagou 300 (a mais) e depois 150 (a menos): 450 no total.
        var p = CalculoCobranca.Parcelas(1000m, 4, new DateOnly(2026, 3, 10), 450m, Hoje);
        Assert.Equal(SituacaoParcela.Paga, p[0].Situacao);
        Assert.Equal(200m, p[1].Pago);               // 50 do excedente + 150
        Assert.Equal(SituacaoParcela.Atrasada, p[1].Situacao); // venceu em abril e não fechou
        Assert.Equal(SituacaoParcela.Atrasada, p[2].Situacao);
        Assert.Equal(SituacaoParcela.Atrasada, p[3].Situacao); // venceu em 10/06

        // Antes de vencer, nada fica atrasado: a 2ª está parcial.
        p = CalculoCobranca.Parcelas(1000m, 4, new DateOnly(2026, 7, 10), 450m, Hoje);
        Assert.Equal(SituacaoParcela.Parcial, p[1].Situacao);
        Assert.Equal(50m, p[1].Falta);
    }

    [Fact]
    public void Parcela_paga_em_parte_antes_de_vencer_fica_parcial()
    {
        var p = CalculoCobranca.Parcelas(600m, 2, new DateOnly(2026, 7, 1), 100m, Hoje);
        Assert.Equal(SituacaoParcela.Parcial, p[0].Situacao);
        Assert.Equal(200m, p[0].Falta);
        Assert.Equal(SituacaoParcela.Aberta, p[1].Situacao);
    }

    [Fact]
    public async Task Cobranca_com_processos_e_baixas_de_valores_diferentes()
    {
        var cli = await Enviar<ClienteDetalhe>(HttpMethod.Post, "/api/clientes", new { nome = "TESTE QA Cobrança Silva" });
        var proc = await Enviar<ProcessoDetalhe>(HttpMethod.Post, "/api/processos", new { clienteId = cli.Id, titulo = "TESTE QA Aposentadoria" });
        var c = await Enviar<CobrancaDetalhe>(HttpMethod.Post, "/api/cobrancas", new
        {
            clienteId = cli.Id, descricao = "Honorários", valorTotal = 1200m, parcelas = 4,
            primeiroVencimento = DateOnly.FromDateTime(DateTime.Today.AddDays(10)), processoIds = new[] { proc.Id },
        });
        Assert.Equal(300m, c.Resumo.ValorParcela);
        Assert.Equal("TESTE QA Aposentadoria", Assert.Single(c.Processos).Titulo);

        c = await Enviar<CobrancaDetalhe>(HttpMethod.Post, $"/api/cobrancas/{c.Resumo.Id}/pagamentos", new { valor = 350m, forma = "Pix" });
        c = await Enviar<CobrancaDetalhe>(HttpMethod.Post, $"/api/cobrancas/{c.Resumo.Id}/pagamentos", new { valor = 200m, observacao = "mandou a menos" });
        Assert.Equal(550m, c.Resumo.Pago);
        Assert.Equal(650m, c.Resumo.Saldo);
        Assert.Equal(1, c.Resumo.ParcelasPagas);
        Assert.Equal(250m, c.ListaParcelas[1].Pago);
        Assert.Equal(SituacaoParcela.Parcial, c.ListaParcelas[1].Situacao);
        Assert.Equal("EmDia", c.Resumo.Situacao);

        // Apagar um lançamento devolve o valor para o saldo.
        var pag = c.Pagamentos.First(p => p.Valor == 200m);
        c = await Enviar<CobrancaDetalhe>(HttpMethod.Delete, $"/api/cobrancas/{c.Resumo.Id}/pagamentos/{pag.Id}");
        Assert.Equal(850m, c.Resumo.Saldo);

        // Quitar: some da lista de abertas e aparece nas quitadas.
        await Enviar<CobrancaDetalhe>(HttpMethod.Post, $"/api/cobrancas/{c.Resumo.Id}/pagamentos", new { valor = 850m });
        var abertas = await Enviar<ListaCobrancas>(HttpMethod.Get, $"/api/cobrancas?clienteId={cli.Id}");
        Assert.Empty(abertas.Itens);
        var quitadas = await Enviar<ListaCobrancas>(HttpMethod.Get, $"/api/cobrancas?clienteId={cli.Id}&situacao=quitadas");
        Assert.Equal("Quitada", Assert.Single(quitadas.Itens).Situacao);
        Assert.Equal(1200m, quitadas.Totais.RecebidoNoMes);

        // Cliente com cobrança não pode ser excluído (o histórico ficaria perdido).
        var r = await _http.DeleteAsync($"/api/clientes/{cli.Id}");
        Assert.False(r.IsSuccessStatusCode);
    }

    [Fact]
    public async Task Nao_liga_processo_de_outro_cliente()
    {
        var a = await Enviar<ClienteDetalhe>(HttpMethod.Post, "/api/clientes", new { nome = "TESTE QA Cobrança A" });
        var b = await Enviar<ClienteDetalhe>(HttpMethod.Post, "/api/clientes", new { nome = "TESTE QA Cobrança B" });
        var procB = await Enviar<ProcessoDetalhe>(HttpMethod.Post, "/api/processos", new { clienteId = b.Id, titulo = "Processo do B" });
        var r = await _http.PostAsJsonAsync("/api/cobrancas", new { clienteId = a.Id, descricao = "X", valorTotal = 100m, processoIds = new[] { procB.Id } }, Json);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.StatusCode);
    }
}
