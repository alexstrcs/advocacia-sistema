using System.Text.Json;
using Advocacia.Api.Data;
using Advocacia.Api.Domain;
using Advocacia.Api.Services.Claude;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Advocacia.Tests;

/// <summary>Ferramentas de cobrança dos agentes: criar, dar baixa e consultar pelo chat.</summary>
public class CobrancaAgenteTests(ApiFactory f) : IClassFixture<ApiFactory>
{
    private static Dictionary<string, JsonElement> Entrada(object o) =>
        JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(JsonSerializer.Serialize(o))!;

    private static string TextoDe(ResultadoFerramenta r) =>
        string.Concat(r.Conteudo.Select(b => b.TryGetProperty("text", out var t) ? t.GetString() : ""));

    [Fact]
    public async Task Agente_cria_cobranca_da_baixa_e_consulta()
    {
        using var escopo = f.Services.CreateScope();
        var db = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
        var ferramentas = escopo.ServiceProvider.GetRequiredService<FerramentasAgente>();
        var cli = new Cliente { Nome = "TESTE QA Agente Cobrança", NomeBusca = "teste qa agente cobranca", CriadoEm = DateTime.UtcNow };
        db.Clientes.Add(cli);
        await db.SaveChangesAsync();

        var criada = await ferramentas.ExecutarAsync("criar_cobranca", Entrada(new
        {
            cliente_id = cli.Id, descricao = "TESTE QA Honorários", valor_total = 1200.00, parcelas = 4,
            primeiro_vencimento = "2030-01-10",
        }), default);
        Assert.False(criada.Erro, TextoDe(criada));
        var cobranca = await db.Cobrancas.AsNoTracking().SingleAsync(c => c.ClienteId == cli.Id);
        Assert.Equal(1200m, cobranca.ValorTotal);
        Assert.Equal(4, cobranca.Parcelas);

        // Valor como texto com vírgula (o modelo às vezes manda assim) e a mais que a parcela de 300.
        var paga = await ferramentas.ExecutarAsync("registrar_pagamento", Entrada(new { cobranca_id = cobranca.Id, valor = "350,50", forma = "Pix" }), default);
        Assert.False(paga.Erro, TextoDe(paga));
        Assert.Contains("\"Parcial\"", TextoDe(paga));
        var pagamento = await db.Pagamentos.AsNoTracking().SingleAsync(p => p.CobrancaId == cobranca.Id);
        Assert.Equal(350.50m, pagamento.Valor);
        Assert.Equal("Assistente de IA", pagamento.UsuarioNome);

        var lista = await ferramentas.ExecutarAsync("listar_cobrancas", Entrada(new { cliente_id = cli.Id }), default);
        Assert.Contains("TESTE QA Honorários", TextoDe(lista));
        var detalhe = await ferramentas.ExecutarAsync("obter_cobranca", Entrada(new { cobranca_id = cobranca.Id }), default);
        Assert.Contains("849.5", TextoDe(detalhe)); // saldo

        // Erros de regra voltam para o modelo como falha, sem derrubar a conversa.
        var futuro = await ferramentas.ExecutarAsync("registrar_pagamento", Entrada(new { cobranca_id = cobranca.Id, valor = 10, data = "2099-01-01" }), default);
        Assert.True(futuro.Erro);
        var semCliente = await ferramentas.ExecutarAsync("criar_cobranca", Entrada(new { cliente_id = 999999, descricao = "x", valor_total = 10, parcelas = 1 }), default);
        Assert.True(semCliente.Erro);

        db.Cobrancas.Remove(await db.Cobrancas.SingleAsync(c => c.Id == cobranca.Id));
        db.Clientes.Remove(await db.Clientes.SingleAsync(c => c.Id == cli.Id));
        await db.SaveChangesAsync();
    }

    [Fact]
    public void Agente_padrao_de_cobranca_grava_e_os_outros_so_consultam()
    {
        var agentes = AgentesPadrao.Todos.ToDictionary(a => a.Chave!);
        Assert.True(AgenteService.GravaCobranca(agentes["cobranca"].Ferramentas));
        Assert.Contains("listar_cobrancas", agentes["assistente"].Ferramentas);
        Assert.False(AgenteService.GravaCobranca(agentes["assistente"].Ferramentas));
        Assert.False(AgenteService.GravaCobranca(agentes["mensagens"].Ferramentas));
        Assert.True(AgenteService.GravaCobranca(null)); // agente com todas as ferramentas
        foreach (var nome in agentes["cobranca"].Ferramentas!.Split(','))
            Assert.Contains(FerramentasAgente.Definicoes, d => d.TryPickBetaTool(out var t) && t.Name == nome);
    }
}
