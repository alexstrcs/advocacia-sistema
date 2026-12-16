using System.Globalization;
using System.Text;
using Advocacia.Api.Data;
using Advocacia.Api.Domain;
using Advocacia.Api.Services.Claude;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;

namespace Advocacia.Mcp;

/// <summary>
/// Cada agente ativo do site vira um prompt do MCP (no Claude Code, o comando /advocacia:redator etc.).
/// Lidos do banco a cada pedido: o que o escritório editar no site vale aqui na hora.
/// </summary>
static class AgentesMcp
{
    private const string Pedido = "pedido";

    public static async Task<ListPromptsResult> ListarAsync(IServiceProvider servicos, CancellationToken ct)
    {
        await using var escopo = servicos.CreateAsyncScope();
        var agentes = await AtivosAsync(escopo.ServiceProvider, ct);
        return new ListPromptsResult
        {
            Prompts = agentes.Select(a => new Prompt
            {
                Name = Identificador(a),
                Title = a.Nome,
                Description = a.Descricao,
                Arguments = [new PromptArgument { Name = Pedido, Description = "O que você precisa (opcional)", Required = false }],
            }).ToList(),
        };
    }

    public static async Task<GetPromptResult> ObterAsync(IServiceProvider servicos, GetPromptRequestParams p, CancellationToken ct)
    {
        await using var escopo = servicos.CreateAsyncScope();
        var a = await EncontrarAsync(escopo.ServiceProvider, p.Name, ct)
                ?? throw new McpException($"Agente '{p.Name}' não encontrado.");
        var pedido = p.Arguments is { } args && args.TryGetValue(Pedido, out var v) ? v.ToString() : null;

        var texto = Instrucoes(a, escopo.ServiceProvider) + "\n\n---\n\n" +
                    (string.IsNullOrWhiteSpace(pedido) ? "Apresente-se em uma frase e pergunte em que pode ajudar." : pedido);
        return new GetPromptResult
        {
            Description = a.Nome,
            Messages = [new PromptMessage { Role = Role.User, Content = new TextContentBlock { Text = texto } }],
        };
    }

    public static string Instrucoes(Agente a, IServiceProvider servicos)
    {
        var config = servicos.GetRequiredService<IConfiguration>();
        var nome = config["Escritorio:Nome"];
        var sobre = config["Escritorio:Sobre"];
        var escritorio = string.IsNullOrWhiteSpace(nome) && string.IsNullOrWhiteSpace(sobre)
            ? "" : $"# Sobre o escritório\n{nome}\n{sobre}\n\n";
        var ferramentas = string.IsNullOrWhiteSpace(a.Ferramentas)
            ? "todas as ferramentas do servidor advocacia"
            : string.Join(", ", a.Ferramentas.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
        return $"""
            {AgenteService.RegrasGerais}

            {escritorio}# Sua função: {a.Nome}

            {a.Instrucoes}

            # Ferramentas
            Os dados do escritório estão no servidor MCP "advocacia". Neste papel, desse servidor use só: {ferramentas}.
            {(AgenteService.GravaCobranca(a.Ferramentas) ? "\n" + FerramentasAgente.RegraGravacao : "")}

            {WhatsAppRegras.Texto}
            """;
    }

    public static async Task<List<Agente>> AtivosAsync(IServiceProvider servicos, CancellationToken ct) =>
        await servicos.GetRequiredService<AppDbContext>().Agentes.AsNoTracking()
            .Where(a => a.Ativo).OrderBy(a => a.Id).ToListAsync(ct);

    public static async Task<Agente?> EncontrarAsync(IServiceProvider servicos, string nome, CancellationToken ct) =>
        (await AtivosAsync(servicos, ct)).FirstOrDefault(a =>
            string.Equals(Identificador(a), nome.Trim(), StringComparison.OrdinalIgnoreCase)
            || string.Equals(a.Nome, nome.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>A chave do agente padrão (redator, contratos...) ou, nos criados pelo escritório, o nome sem acento.</summary>
    public static string Identificador(Agente a)
    {
        if (!string.IsNullOrWhiteSpace(a.Chave)) return a.Chave;
        var sb = new StringBuilder();
        foreach (var c in a.Nome.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            sb.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : '-');
        }
        var id = string.Join('-', sb.ToString().Split('-', StringSplitOptions.RemoveEmptyEntries));
        return $"{id}-{a.Id}";
    }
}
