using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Advocacia.Api.Contracts;
using Advocacia.Api.Domain;

namespace Advocacia.Tests;

public class ApiTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _f;
    private readonly HttpClient _http;

    public ApiTests(ApiFactory f)
    {
        _f = f;
        _http = f.CreateClient();
        _f.Claude.Configurado = true;
    }

    // CPFs/CNPJs válidos gerados para teste.
    private static int _seq;
    private static readonly string[] Cpfs = ["52998224725", "11144477735", "39053344705", "12345678909", "98765432100", "45317828791"];

    private async Task<ClienteDetalhe> CriarCliente(string? doc = null)
    {
        doc ??= Cpfs[Interlocked.Increment(ref _seq) % Cpfs.Length];
        var r = await _http.PostAsJsonAsync("/api/clientes", new { nome = "TESTE " + doc, cpfCnpj = doc, email = "teste@exemplo.com" });
        if (r.StatusCode == HttpStatusCode.Conflict)
        {
            var lista = await _http.GetFromJsonAsync<Pagina<ClienteResumo>>($"/api/clientes?busca={doc}");
            return (await _http.GetFromJsonAsync<ClienteDetalhe>($"/api/clientes/{lista!.Itens[0].Id}", Json))!;
        }
        r.EnsureSuccessStatusCode();
        return (await r.Content.ReadFromJsonAsync<ClienteDetalhe>(Json))!;
    }

    private async Task<ProcessoDetalhe> CriarProcesso()
    {
        var c = await CriarCliente();
        var r = await _http.PostAsJsonAsync("/api/processos", new { clienteId = c.Id, titulo = "Ação de cobrança", numero = "0001234-56.2026.8.21.0001" });
        r.EnsureSuccessStatusCode();
        return (await r.Content.ReadFromJsonAsync<ProcessoDetalhe>(Json))!;
    }

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };

    [Theory]
    [InlineData("529.982.247-25", true)]
    [InlineData("111.111.111-11", false)]
    [InlineData("11.222.333/0001-81", true)]
    [InlineData("11.222.333/0001-82", false)]
    [InlineData("123", false)]
    public void Valida_cpf_e_cnpj(string doc, bool valido) => Assert.Equal(valido, CpfCnpj.Valido(doc));

    [Fact]
    public async Task Cria_cliente_e_recusa_documento_invalido_ou_duplicado()
    {
        var c = await CriarCliente("11.222.333/0001-81");
        Assert.Equal(TipoPessoa.Juridica, c.Tipo);
        Assert.Equal("11222333000181", c.CpfCnpj);

        var invalido = await _http.PostAsJsonAsync("/api/clientes", new { nome = "X", cpfCnpj = "123.456.789-00" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalido.StatusCode);

        var duplicado = await _http.PostAsJsonAsync("/api/clientes", new { nome = "Y", cpfCnpj = "11222333000181" });
        Assert.Equal(HttpStatusCode.Conflict, duplicado.StatusCode);
    }

    [Fact]
    public async Task Busca_de_cliente_ignora_maiusculas()
    {
        var c = await CriarCliente();
        var p = await _http.GetFromJsonAsync<Pagina<ClienteResumo>>($"/api/clientes?busca={c.Nome.ToLowerInvariant()}", Json);
        Assert.Contains(p!.Itens, x => x.Id == c.Id);
    }

    [Fact]
    public async Task Envia_documento_para_o_processo()
    {
        var p = await CriarProcesso();
        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent("%PDF-1.4 teste"u8.ToArray()), "arquivosEnviados", "inicial.pdf");
        var r = await _http.PostAsync($"/api/processos/{p.Id}/documentos", form);
        r.EnsureSuccessStatusCode();

        var detalhe = await _http.GetFromJsonAsync<ProcessoDetalhe>($"/api/processos/{p.Id}", Json);
        Assert.Single(detalhe!.Documentos, d => d.Nome == "inicial.pdf");

        using var exe = new MultipartFormDataContent { { new ByteArrayContent([1, 2]), "arquivosEnviados", "virus.exe" } };
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _http.PostAsync($"/api/processos/{p.Id}/documentos", exe)).StatusCode);
    }

    [Fact]
    public async Task Agentes_padrao_sao_cadastrados()
    {
        var agentes = await _http.GetFromJsonAsync<List<AgenteDto>>("/api/agentes", Json);
        Assert.Contains(agentes!, a => a.Nome == "Redator de Peças");
        Assert.True(agentes!.Count >= 4);
    }

    [Fact]
    public async Task Sem_chave_do_claude_responde_503()
    {
        var agente = (await _http.GetFromJsonAsync<List<AgenteDto>>("/api/agentes", Json))![0];
        var conv = await (await _http.PostAsJsonAsync("/api/conversas", new { agenteId = agente.Id }))
            .Content.ReadFromJsonAsync<ConversaResumo>(Json);

        _f.Claude.Configurado = false;
        var r = await _http.PostAsJsonAsync($"/api/conversas/{conv!.Id}/mensagens", new { texto = "oi" });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, r.StatusCode);
    }

    [Fact]
    public async Task Agente_usa_ferramentas_le_documento_e_salva_minuta()
    {
        var p = await CriarProcesso();
        using (var form = new MultipartFormDataContent())
        {
            form.Add(new ByteArrayContent("%PDF-1.4 teste"u8.ToArray()), "arquivosEnviados", "contrato.pdf");
            (await _http.PostAsync($"/api/processos/{p.Id}/documentos", form)).EnsureSuccessStatusCode();
        }
        var doc = (await _http.GetFromJsonAsync<ProcessoDetalhe>($"/api/processos/{p.Id}", Json))!.Documentos[0];

        var redator = (await _http.GetFromJsonAsync<List<AgenteDto>>("/api/agentes", Json))!.First(a => a.Nome == "Redator de Peças");
        var conv = await (await _http.PostAsJsonAsync("/api/conversas", new { agenteId = redator.Id, processoId = p.Id }))
            .Content.ReadFromJsonAsync<ConversaResumo>(Json);

        // Roteiro: consulta o processo, lê o documento, salva a minuta e responde.
        _f.Claude.Respostas.Enqueue(ClaudeFalso.Resposta("tool_use",
            ClaudeFalso.Texto("Vou consultar o processo."),
            ClaudeFalso.Ferramenta("tu_1", "obter_processo", new { processo_id = p.Id })));
        _f.Claude.Respostas.Enqueue(ClaudeFalso.Resposta("tool_use",
            ClaudeFalso.Ferramenta("tu_2", "ler_documento", new { documento_id = doc.Id })));
        _f.Claude.Respostas.Enqueue(ClaudeFalso.Resposta("tool_use",
            ClaudeFalso.Ferramenta("tu_3", "salvar_minuta", new { processo_id = p.Id, titulo = "Notificação - rascunho", conteudo = "Prezado..." })));
        _f.Claude.Respostas.Enqueue(ClaudeFalso.Resposta("end_turn", ClaudeFalso.Texto("Minuta salva no processo.")));

        var r = await _http.PostAsJsonAsync($"/api/conversas/{conv!.Id}/mensagens",
            new { texto = "Faça uma notificação extrajudicial", documentoIds = new[] { doc.Id } });
        r.EnsureSuccessStatusCode();
        var resp = (await r.Content.ReadFromJsonAsync<RespostaAgente>(Json))!;

        Assert.Equal(["obter_processo", "ler_documento", "salvar_minuta"], resp.FerramentasUsadas);
        Assert.Contains("Minuta salva", resp.Resposta.Texto);
        Assert.Equal(400, resp.TokensEntrada);

        // O PDF foi para a Files API uma vez só (anexo + ler_documento reaproveitam o id).
        Assert.Equal(1, _f.Claude.ArquivosEnviados);

        // A minuta virou documento do processo.
        var depois = await _http.GetFromJsonAsync<ProcessoDetalhe>($"/api/processos/{p.Id}", Json);
        Assert.Contains(depois!.Documentos, d => d.Tipo == TipoDocumento.Minuta && d.Nome == "Notificação - rascunho");

        // O último pedido levou o histórico inteiro: user, assistant, tool_result... (7 mensagens).
        Assert.Equal(7, _f.Claude.Pedidos.Last().Messages.Count);

        // Formato que vai para a API: documento por file_id, tool_result, cache, fallback e esforço.
        var corpo = JsonSerializer.Serialize(_f.Claude.Pedidos.Last());
        Assert.Contains("\"file_id\":\"file_teste_1\"", corpo);
        Assert.Contains("\"type\":\"tool_result\"", corpo);
        Assert.Contains("\"tool_use_id\":\"tu_3\"", corpo);
        Assert.Contains("\"effort\":\"high\"", corpo);
        Assert.Contains("\"fallbacks\":\"default\"", corpo);
        Assert.Contains("\"cache_control\"", corpo);

        // A tela mostra só as mensagens com texto.
        var conversa = await _http.GetFromJsonAsync<ConversaDetalhe>($"/api/conversas/{conv.Id}", Json);
        Assert.Equal(["user", "assistant", "assistant"], conversa!.Mensagens.Select(m => m.Papel));
    }
}
