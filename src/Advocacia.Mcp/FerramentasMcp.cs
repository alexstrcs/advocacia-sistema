using System.ComponentModel;
using System.Text.Json;
using Advocacia.Api.Domain;
using Advocacia.Api.Services.Claude;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace Advocacia.Mcp;

/// <summary>As mesmas ferramentas que os agentes usam no site, mais duas para trocar de agente na conversa.</summary>
[McpServerToolType]
public class FerramentasMcp(IServiceScopeFactory escopos)
{
    [McpServerTool(Name = "buscar_clientes", ReadOnly = true)]
    [Description("Busca clientes do escritório por nome, CPF/CNPJ ou e-mail. Devolve até 20 resultados com id.")]
    public Task<string> BuscarClientes([Description("Parte do nome, CPF/CNPJ ou e-mail")] string termo, CancellationToken ct) =>
        Executar("buscar_clientes", new() { ["termo"] = termo }, ct);

    [McpServerTool(Name = "obter_cliente", ReadOnly = true)]
    [Description("Dados cadastrais completos de um cliente: processos, documentos recebidos e pendentes, anotações e próximos compromissos.")]
    public Task<string> ObterCliente([Description("Id do cliente")] int cliente_id, CancellationToken ct) =>
        Executar("obter_cliente", new() { ["cliente_id"] = cliente_id }, ct);

    [McpServerTool(Name = "buscar_processos", ReadOnly = true)]
    [Description("Busca processos por título, número, parte contrária ou nome do cliente. Pode filtrar por cliente.")]
    public Task<string> BuscarProcessos(
        [Description("Texto a procurar (opcional)")] string? termo = null,
        [Description("Filtra pelos processos deste cliente (opcional)")] int? cliente_id = null,
        CancellationToken ct = default)
    {
        var entrada = new Dictionary<string, object?>();
        if (termo is not null) entrada["termo"] = termo;
        if (cliente_id is not null) entrada["cliente_id"] = cliente_id;
        return Executar("buscar_processos", entrada, ct);
    }

    [McpServerTool(Name = "obter_processo", ReadOnly = true)]
    [Description("Dados de um processo (partes, tribunal, status, observações, últimos andamentos do DataJud) e a lista dos documentos anexados, com id.")]
    public Task<string> ObterProcesso([Description("Id do processo")] int processo_id, CancellationToken ct) =>
        Executar("obter_processo", new() { ["processo_id"] = processo_id }, ct);

    [McpServerTool(Name = "ler_documento", ReadOnly = true)]
    [Description("Abre um documento do processo (PDF, texto ou minuta) como texto, com a marcação das páginas. Use o id que obter_processo devolve.")]
    public async Task<string> LerDocumento([Description("Id do documento")] int documento_id, CancellationToken ct)
    {
        await using var escopo = escopos.CreateAsyncScope();
        try { return await escopo.ServiceProvider.GetRequiredService<LeitorDocumentos>().LerAsync(documento_id, ct); }
        catch (NaoEncontradoException ex) { throw new McpException(ex.Message); }
    }

    [McpServerTool(Name = "salvar_minuta", Destructive = false)]
    [Description("Salva um texto elaborado (petição, notificação, parecer, contrato) como minuta no processo, para revisão do advogado. Só grava rascunho, nunca altera cadastros.")]
    public Task<string> SalvarMinuta(
        [Description("Id do processo")] int processo_id,
        [Description("Nome da minuta, ex.: 'Contestação - rascunho'")] string titulo,
        [Description("Texto completo da minuta")] string conteudo,
        CancellationToken ct) =>
        Executar("salvar_minuta", new() { ["processo_id"] = processo_id, ["titulo"] = titulo, ["conteudo"] = conteudo }, ct);

    [McpServerTool(Name = "listar_cobrancas", ReadOnly = true)]
    [Description("Lista as cobranças (quanto cada cliente deve, parcelas pagas, atrasos, próximo vencimento) e os totais a receber, em atraso e recebido no mês.")]
    public Task<string> ListarCobrancas(
        [Description("Só as deste cliente (opcional)")] int? cliente_id = null,
        [Description("abertas (padrão), atrasadas, quitadas ou todas")] string? situacao = null,
        CancellationToken ct = default)
    {
        var entrada = new Dictionary<string, object?>();
        if (cliente_id is not null) entrada["cliente_id"] = cliente_id;
        if (situacao is not null) entrada["situacao"] = situacao;
        return Executar("listar_cobrancas", entrada, ct);
    }

    [McpServerTool(Name = "obter_cobranca", ReadOnly = true)]
    [Description("Uma cobrança com cada parcela (vencimento, valor, quanto foi pago, situação), os pagamentos recebidos e os processos ligados.")]
    public Task<string> ObterCobranca([Description("Id da cobrança")] int cobranca_id, CancellationToken ct) =>
        Executar("obter_cobranca", new() { ["cobranca_id"] = cobranca_id }, ct);

    [McpServerTool(Name = "criar_cobranca", Destructive = false)]
    [Description("Cria uma cobrança para um cliente, dividida em parcelas iguais. Antes, mostre o resumo ao usuário e só chame depois que ele confirmar.")]
    public Task<string> CriarCobranca(
        [Description("Id do cliente")] int cliente_id,
        [Description("Do que é, ex.: 'Honorários da ação de aposentadoria'")] string descricao,
        [Description("Valor total em reais, ex.: 3000.00")] decimal valor_total,
        [Description("Em quantas vezes (1 = à vista)")] int parcelas = 1,
        [Description("Vencimento da 1ª parcela, AAAA-MM-DD (opcional)")] string? primeiro_vencimento = null,
        [Description("Ids dos processos do cliente ligados à cobrança (opcional)")] int[]? processo_ids = null,
        [Description("Observações (opcional)")] string? observacoes = null,
        CancellationToken ct = default) =>
        Executar("criar_cobranca", new()
        {
            ["cliente_id"] = cliente_id, ["descricao"] = descricao, ["valor_total"] = valor_total, ["parcelas"] = parcelas,
            ["primeiro_vencimento"] = primeiro_vencimento, ["processo_ids"] = processo_ids ?? [], ["observacoes"] = observacoes,
        }, ct);

    [McpServerTool(Name = "registrar_pagamento", Destructive = false)]
    [Description("Dá baixa num pagamento pelo valor que entrou de fato (pode ser mais ou menos que a parcela). Antes, mostre o resumo ao usuário e só chame depois que ele confirmar.")]
    public Task<string> RegistrarPagamento(
        [Description("Id da cobrança")] int cobranca_id,
        [Description("Valor pago em reais, ex.: 350.00")] decimal valor,
        [Description("Data do pagamento, AAAA-MM-DD (opcional; padrão hoje)")] string? data = null,
        [Description("Pix, Dinheiro, Transferência, Boleto, Cartão, Depósito ou Outra (opcional)")] string? forma = null,
        [Description("Observação (opcional)")] string? observacao = null,
        CancellationToken ct = default) =>
        Executar("registrar_pagamento", new()
        {
            ["cobranca_id"] = cobranca_id, ["valor"] = valor, ["data"] = data, ["forma"] = forma, ["observacao"] = observacao,
        }, ct);

    [McpServerTool(Name = "listar_agentes", ReadOnly = true)]
    [Description("Lista os agentes do escritório (os mesmos do site), com o que cada um faz.")]
    public async Task<string> ListarAgentes(CancellationToken ct)
    {
        await using var escopo = escopos.CreateAsyncScope();
        var agentes = await AgentesMcp.AtivosAsync(escopo.ServiceProvider, ct);
        return string.Join("\n", agentes.Select(a => $"- {AgentesMcp.Identificador(a)}: {a.Nome}. {a.Descricao}"));
    }

    [McpServerTool(Name = "usar_agente", ReadOnly = true)]
    [Description("Carrega as instruções de um agente do escritório (ex.: redator, contratos, resumo). Chame quando o usuário pedir para trabalhar como um agente e siga as instruções devolvidas até o fim da tarefa.")]
    public async Task<string> UsarAgente([Description("Identificador do agente, como listar_agentes devolve")] string agente, CancellationToken ct)
    {
        await using var escopo = escopos.CreateAsyncScope();
        var a = await AgentesMcp.EncontrarAsync(escopo.ServiceProvider, agente, ct)
                ?? throw new McpException($"Agente '{agente}' não encontrado. Use listar_agentes.");
        return AgentesMcp.Instrucoes(a, escopo.ServiceProvider);
    }

    private async Task<string> Executar(string nome, Dictionary<string, object?> entrada, CancellationToken ct)
    {
        await using var escopo = escopos.CreateAsyncScope();
        var json = entrada.ToDictionary(kv => kv.Key, kv => JsonSerializer.SerializeToElement(kv.Value));
        var r = await escopo.ServiceProvider.GetRequiredService<FerramentasAgente>().ExecutarAsync(nome, json, ct);
        var texto = string.Join("\n", r.Conteudo.Select(b => b.TryGetProperty("text", out var t) ? t.GetString() : b.ToString()));
        return r.Erro ? throw new McpException(texto) : texto;
    }
}
