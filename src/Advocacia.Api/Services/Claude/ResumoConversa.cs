using System.Text;
using System.Text.Json;
using Advocacia.Api.Domain;
using Anthropic.Models.Beta.Messages;
using Microsoft.Extensions.Options;

namespace Advocacia.Api.Services.Claude;

/// <summary>
/// Mantém o contexto das conversas enxuto. Quando uma conversa passa do limite de tokens, o começo dela vira um
/// resumo (feito por um modelo barato) e só ele segue para as próximas perguntas, em vez de todo o histórico.
/// O corte é sempre no fim de uma resposta: a parte que continua sendo enviada só cresce, sem edição
/// (as regras dos blocos de raciocínio do Claude exigem isso).
/// </summary>
public class ResumoConversa(IClaudeGateway claude, PlanoIa plano, IOptions<ClaudeOptions> opcoes, ILogger<ResumoConversa> log)
{
    private const int MaxCaracteresTranscricao = 400_000;
    private const int MaxCaracteresResultado = 3_000;

    private const string Instrucoes = """
        Você resume conversas entre a equipe de um escritório de advocacia e um assistente de IA, para que a conversa
        possa continuar sem o histórico completo. Escreva em português, em tópicos, sem introdução. Preserve:
        - o que o usuário pediu e o que ainda está pendente;
        - fatos, datas, valores, números de processo, nomes e ids (cliente, processo, documento) que apareceram;
        - conclusões e textos já entregues (resuma; não precisa repetir peças inteiras, diga que foram salvas como minuta);
        - documentos lidos, com o id, para que possam ser abertos de novo com ler_documento.
        Não invente nada que não esteja na transcrição.
        """;

    /// <summary>Deve resumir? Verdadeiro quando a última chamada do turno já passou do limite configurado.</summary>
    public bool Precisa(long tokensUltimaChamada) => tokensUltimaChamada >= opcoes.Value.LimiteContextoTokens;

    /// <summary>Gera o novo resumo cobrindo o resumo anterior e as mensagens dadas. Em caso de falha devolve null (a conversa segue sem resumir).</summary>
    public async Task<string?> GerarAsync(Conversa conversa, IReadOnlyList<Mensagem> mensagens, int? usuarioId, CancellationToken ct)
    {
        var transcricao = Transcrever(conversa.Resumo, mensagens);
        try
        {
            var modelo = opcoes.Value.ModeloResumo;
            var r = await claude.CriarMensagemAsync(new MessageCreateParams
            {
                Model = modelo,
                MaxTokens = 4000,
                System = Instrucoes,
                Messages = [new BetaUserMessageParam { Content = new List<BetaContentBlockParam> { new(Blocos.Texto(transcricao)) } }],
                OutputConfig = new BetaOutputConfig { Effort = Effort.Low },
            }, ct);
            plano.Registrar("resumo", modelo, conversa.Id, usuarioId, r.Usage.InputTokens,
                r.Usage.CacheReadInputTokens ?? 0, r.Usage.CacheCreationInputTokens ?? 0, r.Usage.OutputTokens);
            var texto = string.Concat(r.Content.Select(b => b.TryPickText(out var t) ? t.Text : "")).Trim();
            if (r.StopReason?.Raw() is "refusal" || texto.Length == 0) return null;

            // A última resposta vai na íntegra: é a que o usuário provavelmente vai comentar.
            var ultima = mensagens.LastOrDefault(m => m.Papel == "assistant" && m.TextoExibicao != null)?.TextoExibicao;
            if (ultima is not null) texto += $"\n\nÚltima resposta do assistente, na íntegra:\n{ultima}";
            return texto;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogWarning(ex, "Não foi possível resumir a conversa {Conversa}", conversa.Id);
            return null;
        }
    }

    /// <summary>Bloco que abre a janela de mensagens depois de um resumo.</summary>
    public static string BlocoResumo(string resumo) =>
        $"[Resumo da conversa até aqui — o histórico anterior não está mais disponível]\n{resumo}";

    private static string Transcrever(string? resumoAnterior, IReadOnlyList<Mensagem> mensagens)
    {
        var sb = new StringBuilder();
        if (resumoAnterior is not null) sb.Append("RESUMO ANTERIOR:\n").Append(resumoAnterior).Append("\n\nCONTINUAÇÃO:\n");
        foreach (var m in mensagens)
            foreach (var b in Blocos.Desserializar(m.ConteudoJson))
            {
                var tipo = b.TryGetProperty("type", out var t) ? t.GetString() : null;
                switch (tipo)
                {
                    case "text":
                        var texto = b.GetProperty("text").GetString() ?? "";
                        if (texto.StartsWith("[Resumo da conversa")) continue;
                        sb.Append(m.Papel == "user" ? "Usuário: " : "Assistente: ").Append(texto).Append("\n\n");
                        break;
                    case "document":
                        sb.Append("(documento anexado: ").Append(b.TryGetProperty("title", out var ti) ? ti.GetString() : "?").Append(")\n");
                        break;
                    case "tool_use":
                        sb.Append("(assistente usou ").Append(b.GetProperty("name").GetString()).Append(' ')
                          .Append(Cortar(b.GetProperty("input").GetRawText(), 300)).Append(")\n");
                        break;
                    case "tool_result":
                        sb.Append("(resultado: ").Append(Cortar(TextoResultado(b), MaxCaracteresResultado)).Append(")\n");
                        break;
                }
            }
        var s = sb.ToString();
        // Muito longo: fica com o final, que é o mais recente (o resumo anterior já cobre o começo).
        return s.Length <= MaxCaracteresTranscricao ? s : "(início cortado)\n" + s[^MaxCaracteresTranscricao..];
    }

    private static string TextoResultado(JsonElement b)
    {
        if (!b.TryGetProperty("content", out var c) || c.ValueKind != JsonValueKind.Array) return "";
        return string.Join(" ", c.EnumerateArray().Select(x =>
            x.TryGetProperty("type", out var t) && t.GetString() == "text" ? x.GetProperty("text").GetString()
            : x.TryGetProperty("title", out var ti) ? $"[documento {ti.GetString()}]" : ""));
    }

    private static string Cortar(string s, int max) => s.Length <= max ? s : s[..max] + "…";
}
