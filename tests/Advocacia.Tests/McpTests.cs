using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Advocacia.Api.Contracts;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Advocacia.Tests;

/// <summary>Sobe o servidor MCP de verdade (stdio), apontado para o banco dos testes.</summary>
public class McpTests(ApiFactory f) : IClassFixture<ApiFactory>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private async Task<McpClient> Conectar()
    {
        var dll = Path.Combine(AppContext.BaseDirectory, "advocacia-mcp.dll");
        var transporte = new StdioClientTransport(new StdioClientTransportOptions
        {
            Name = "advocacia",
            Command = "dotnet",
            Arguments =
            [
                dll,
                $"--Escritorio:Pasta={f.Pasta}",
                $"--ConnectionStrings:Default=Data Source={Path.Combine(f.Pasta, "teste.db")};Pooling=False",
                $"--Armazenamento:Pasta={Path.Combine(f.Pasta, "arquivos")}",
            ],
        });
        return await McpClient.CreateAsync(transporte);
    }

    private static string Texto(CallToolResult r) => string.Concat(r.Content.OfType<TextContentBlock>().Select(t => t.Text));

    [Fact]
    public async Task Cada_agente_do_site_vira_um_prompt_e_as_ferramentas_consultam_o_banco()
    {
        var http = f.CreateClient();
        var cliente = await (await http.PostAsJsonAsync("/api/clientes", new { nome = "TESTE QA MCP Cliente" }))
            .Content.ReadFromJsonAsync<ClienteDetalhe>(Json);
        var processo = await (await http.PostAsJsonAsync("/api/processos",
                new { clienteId = cliente!.Id, titulo = "TESTE QA MCP Processo", numero = "0009999-11.2026.8.16.0131" }))
            .Content.ReadFromJsonAsync<ProcessoDetalhe>(Json);

        await using var mcp = await Conectar();

        var prompts = await mcp.ListPromptsAsync();
        Assert.Contains(prompts, p => p.Name == "redator");
        Assert.Contains(prompts, p => p.Name == "contratos");
        Assert.Equal(7, prompts.Count);

        var cobranca = await mcp.GetPromptAsync("cobranca", new Dictionary<string, object?> { ["pedido"] = "Quem está devendo?" });
        Assert.Contains("Posso lançar?", Assert.IsType<TextContentBlock>(cobranca.Messages.Single().Content).Text);
        var nomes = (await mcp.ListToolsAsync()).Select(t => t.Name).ToList();
        Assert.Contains("criar_cobranca", nomes);
        Assert.Contains("registrar_pagamento", nomes);

        var redator = await mcp.GetPromptAsync("redator", new Dictionary<string, object?> { ["pedido"] = "Faça uma notificação." });
        var instrucoes = Assert.IsType<TextContentBlock>(redator.Messages.Single().Content).Text;
        Assert.Contains("Sua função: Redator de Peças", instrucoes);
        Assert.Contains("salvar_minuta", instrucoes);
        Assert.Contains("Nunca envie nada sem antes mostrar o contato", instrucoes);
        Assert.EndsWith("Faça uma notificação.", instrucoes);

        var ferramentas = await mcp.ListToolsAsync();
        Assert.Contains(ferramentas, t => t.Name == "buscar_clientes");
        Assert.Contains(ferramentas, t => t.Name == "usar_agente");

        var busca = await mcp.CallToolAsync("buscar_clientes", new Dictionary<string, object?> { ["termo"] = "teste qa mcp" });
        Assert.Contains("TESTE QA MCP Cliente", Texto(busca));

        var salvo = await mcp.CallToolAsync("salvar_minuta", new Dictionary<string, object?>
        {
            ["processo_id"] = processo!.Id, ["titulo"] = "TESTE QA minuta", ["conteudo"] = "Texto da minuta pelo MCP.",
        });
        Assert.NotEqual(true, salvo.IsError);

        var detalhe = await mcp.CallToolAsync("obter_processo", new Dictionary<string, object?> { ["processo_id"] = processo.Id });
        Assert.Contains("TESTE QA minuta", Texto(detalhe));
        var docId = (await http.GetFromJsonAsync<ProcessoDetalhe>($"/api/processos/{processo.Id}", Json))!.Documentos.Single().Id;
        var lido = await mcp.CallToolAsync("ler_documento", new Dictionary<string, object?> { ["documento_id"] = docId });
        Assert.Contains("Texto da minuta pelo MCP.", Texto(lido));

        var inexistente = await mcp.CallToolAsync("obter_cliente", new Dictionary<string, object?> { ["cliente_id"] = 999999 });
        Assert.True(inexistente.IsError);
    }
}
