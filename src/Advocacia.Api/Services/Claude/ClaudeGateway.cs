using Advocacia.Api.Domain;
using Anthropic;
using Anthropic.Core;
using Anthropic.Models.Beta.Messages;
using Anthropic.Models.Files;
using Microsoft.Extensions.Options;

namespace Advocacia.Api.Services.Claude;

public class ClaudeOptions
{
    public const string Secao = "Claude";
    /// <summary>Chave da API (Claude Console). Se vazia, usa a variável de ambiente ANTHROPIC_API_KEY.</summary>
    public string? ApiKey { get; set; }
    /// <summary>Máximo de chamadas ao modelo por mensagem do usuário (cada uso de ferramenta conta uma).</summary>
    public int MaxIteracoes { get; set; } = 12;
    public int MaxTokens { get; set; } = 16000;
    /// <summary>Quando uma chamada passa deste tamanho de entrada, o começo da conversa vira um resumo.</summary>
    public int LimiteContextoTokens { get; set; } = 60000;
    /// <summary>Modelo usado para resumir conversas longas (barato e rápido).</summary>
    public string ModeloResumo { get; set; } = "claude-haiku-5-5";
    /// <summary>"Api" (padrão) ou "ClaudeCode": modo de teste que usa o Claude Code e a assinatura deste computador.</summary>
    public string Modo { get; set; } = "Api";
    /// <summary>Caminho do claude.exe (opcional: procura no PATH e dentro do app do Claude).</summary>
    public string? ClaudeCodeExe { get; set; }
    /// <summary>Caminho do advocacia-mcp.exe (padrão: publicado/mcp na raiz do projeto).</summary>
    public string? McpExe { get; set; }
    public int ClaudeCodeMinutos { get; set; } = 10;
    /// <summary>MCP do app WhatsApp MCP (whatsappmcp.com.br) no modo Claude Code. Vazio desliga o WhatsApp nos agentes.</summary>
    public string? WhatsAppMcp { get; set; } = "http://127.0.0.1:47821/mcp";
}

/// <summary>Ponto único de contato com a API do Claude (fácil de trocar por um fake nos testes).</summary>
public interface IClaudeGateway
{
    bool Configurado { get; }
    Task<BetaMessage> CriarMensagemAsync(MessageCreateParams parametros, CancellationToken ct);
    Task<string> EnviarArquivoAsync(Stream conteudo, string nome, string contentType, CancellationToken ct);
}

public class ClaudeGateway : IClaudeGateway
{
    private readonly AnthropicClient? _client;

    public ClaudeGateway(IOptions<ClaudeOptions> opcoes)
    {
        var chave = opcoes.Value.ApiKey;
        if (string.IsNullOrWhiteSpace(chave)) chave = Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY");
        if (!string.IsNullOrWhiteSpace(chave)) _client = new AnthropicClient { ApiKey = chave };
    }

    public bool Configurado => _client is not null;

    private AnthropicClient Client => _client ?? throw new ClaudeIndisponivelException(
        "Chave da API do Claude não configurada. Defina Claude:ApiKey (user-secrets) ou a variável ANTHROPIC_API_KEY.");

    public Task<BetaMessage> CriarMensagemAsync(MessageCreateParams parametros, CancellationToken ct) =>
        Client.Beta.Messages.Create(parametros, ct);

    public async Task<string> EnviarArquivoAsync(Stream conteudo, string nome, string contentType, CancellationToken ct)
    {
        FileMetadata meta = await Client.Files.Upload(new FileUploadParams
        {
            File = new BinaryContent { Stream = conteudo, FileName = nome, ContentType = new(contentType) },
        }, ct);
        return meta.ID;
    }
}
