using System.Globalization;
using System.Text;
using System.Text.Json;
using Advocacia.Api.Contracts;
using Advocacia.Api.Data;
using Advocacia.Api.Domain;
using Anthropic.Models.Beta.Messages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Advocacia.Api.Services.Claude;

/// <summary>Conduz a conversa com um agente: monta o contexto, chama o Claude e executa as ferramentas pedidas.</summary>
public class AgenteService(
    AppDbContext db,
    IClaudeGateway claude,
    FerramentasAgente ferramentas,
    DocumentosClaude documentos,
    IOptions<ClaudeOptions> opcoes,
    PlanoIa plano,
    ResumoConversa resumo,
    IConfiguration config,
    TimeProvider relogio,
    ILogger<AgenteService> log,
    ClaudeCodeLocal claudeCode)
{
    public const string RegrasGerais = """
        Você trabalha dentro do sistema de gestão de um escritório de advocacia brasileiro e conversa com os
        advogados e a equipe do escritório. Responda em português do Brasil.

        Regras:
        - Use as ferramentas para consultar clientes, processos e documentos. Nunca invente dados de clientes,
          números de processo, datas, valores ou trechos de documentos.
        - Ao afirmar algo tirado de um documento, indique o documento e a página.
        - Não invente jurisprudência, súmulas ou números de julgados. Se não tiver certeza, diga.
        - Tudo o que você produz é rascunho para revisão de um advogado.
        - Formate as respostas em Markdown simples (títulos, listas, negrito).
        """;

    public async Task<Conversa> CriarConversaAsync(NovaConversaRequest req, int? usuarioId, CancellationToken ct)
    {
        var agente = await db.Agentes.FirstOrDefaultAsync(a => a.Id == req.AgenteId && a.Ativo, ct)
                     ?? throw new NaoEncontradoException($"Agente {req.AgenteId} não encontrado ou inativo.");
        Processo? processo = null;
        if (req.ProcessoId is not null)
            processo = await db.Processos.FirstOrDefaultAsync(p => p.Id == req.ProcessoId, ct)
                       ?? throw new NaoEncontradoException($"Processo {req.ProcessoId} não encontrado.");

        var conversa = new Conversa
        {
            AgenteId = agente.Id,
            ProcessoId = processo?.Id,
            Titulo = string.IsNullOrWhiteSpace(req.Titulo) ? $"{agente.Nome}{(processo is null ? "" : $" · {processo.Titulo}")}" : req.Titulo.Trim(),
            InstrucoesSistema = $"{RegrasGerais}\n\n{SobreEscritorio()}\n\n# Sua função: {agente.Nome}\n\n{agente.Instrucoes}" +
                                (GravaCobranca(agente.Ferramentas) ? "\n\n" + FerramentasAgente.RegraGravacao : ""),
            Modelo = agente.Modelo,
            Esforco = agente.Esforco,
            Ferramentas = agente.Ferramentas,
            UsuarioId = usuarioId,
            CriadaEm = relogio.GetUtcNow().UtcDateTime,
        };
        db.Conversas.Add(conversa);
        await db.SaveChangesAsync(ct);
        return conversa;
    }

    public async Task<RespostaAgente> EnviarAsync(int conversaId, EnviarMensagemRequest req, int? usuarioId, CancellationToken ct)
    {
        // Cobrança (valores) só para administrador e quem tem acesso financeiro: os outros ficam sem essas ferramentas.
        financeiro = usuarioId is not null && await db.Usuarios.AsNoTracking()
            .AnyAsync(u => u.Id == usuarioId && (u.Perfil == PerfilUsuario.Administrador || u.AcessoFinanceiro), ct);
        if (claudeCode.Ligado) return await EnviarPeloClaudeCodeAsync(conversaId, req, ct);
        if (!claude.Configurado)
            throw new ClaudeIndisponivelException(
                "Chave da API do Claude não configurada. Defina Claude:ApiKey (user-secrets) ou a variável ANTHROPIC_API_KEY.");

        var conversa = await db.Conversas
                           .Include(c => c.Processo).ThenInclude(p => p!.Cliente)
                           .FirstOrDefaultAsync(c => c.Id == conversaId, ct)
                       ?? throw new NaoEncontradoException($"Conversa {conversaId} não encontrada.");
        await plano.VerificarAsync(ct);

        // Só as mensagens depois do último resumo vão para o modelo.
        var corte = conversa.ResumoAteMensagemId ?? 0;
        var janela = await db.Mensagens.Where(m => m.ConversaId == conversa.Id && m.Id > corte).OrderBy(m => m.Id).ToListAsync(ct);

        // 1. Nova mensagem do usuário: contexto (só na primeira), documentos anexados e o texto.
        var blocosUsuario = new List<JsonElement>();
        if (janela.Count == 0 && conversa.Resumo is null)
            blocosUsuario.Add(Blocos.Texto(Contexto(conversa)));

        foreach (var docId in (req.DocumentoIds ?? []).Distinct())
        {
            var doc = await db.Documentos.FirstOrDefaultAsync(d => d.Id == docId, ct)
                      ?? throw new NaoEncontradoException($"Documento {docId} não encontrado.");
            blocosUsuario.Add(await documentos.BlocoAsync(doc, ct));
        }
        blocosUsuario.Add(Blocos.Texto(req.Texto));

        var novas = new List<Mensagem> { NovaMensagem(conversa, "user", blocosUsuario, req.Texto) };
        // Criar cobrança e dar baixa só na resposta em que o usuário confirmou o resumo proposto.
        var confirmou = Confirmou(req.Texto, janela.Count > 0 || conversa.Resumo is not null);

        // 2. Loop: chama o modelo, executa ferramentas, devolve os resultados, até ele terminar.
        var ferramentasUsadas = new List<string>();
        var textoFinal = new StringBuilder();
        long entrada = 0, saida = 0, entradaUltima = 0;

        try
        {
            for (var i = 0; i < opcoes.Value.MaxIteracoes; i++)
            {
                var resposta = await claude.CriarMensagemAsync(Parametros(conversa, [.. janela, .. novas]), ct);
                var u = resposta.Usage;
                entradaUltima = u.InputTokens + (u.CacheReadInputTokens ?? 0) + (u.CacheCreationInputTokens ?? 0);
                entrada += entradaUltima;
                saida += u.OutputTokens;
                plano.Registrar("conversa", conversa.Modelo, conversa.Id, usuarioId, u.InputTokens,
                    u.CacheReadInputTokens ?? 0, u.CacheCreationInputTokens ?? 0, u.OutputTokens);

                var textoTurno = string.Concat(resposta.Content.Select(b => b.TryPickText(out var t) ? t.Text : ""));
                var usosFerramenta = resposta.Content
                    .Select(b => b.TryPickToolUse(out var tu) ? tu : null).OfType<BetaToolUseBlock>().ToList();

                novas.Add(NovaMensagem(conversa, "assistant", resposta.Content.Select(b => b.Json),
                    string.IsNullOrWhiteSpace(textoTurno) ? null : textoTurno));
                if (!string.IsNullOrWhiteSpace(textoTurno))
                    textoFinal.Append(textoFinal.Length > 0 ? "\n\n" : "").Append(textoTurno);

                var parada = resposta.StopReason?.Raw();
                if (parada == "pause_turn") continue;

                if (parada == "refusal")
                {
                    textoFinal.Append("\n\n_O Claude não atendeu este pedido por uma regra de segurança. Reformule a solicitação._");
                    break;
                }
                if (parada == "max_tokens")
                {
                    textoFinal.Append("\n\n_A resposta atingiu o limite de tamanho. Peça para continuar._");
                    // Uma chamada de ferramenta cortada no limite não é executada; responde com erro para manter o histórico válido.
                    if (usosFerramenta.Count > 0)
                        novas.Add(NovaMensagem(conversa, "user",
                            usosFerramenta.Select(x => Blocos.ResultadoFerramenta(x.ID, [Blocos.Texto("Chamada cortada pelo limite de tamanho; não executada.")], true)),
                            null));
                    break;
                }
                if (parada != "tool_use" || usosFerramenta.Count == 0) break;

                var resultados = new List<JsonElement>();
                foreach (var uso in usosFerramenta)
                {
                    ferramentasUsadas.Add(uso.Name);
                    log.LogInformation("Conversa {Conversa}: ferramenta {Ferramenta}", conversa.Id, uso.Name);
                    var r = !Liberada(conversa, uso.Name)
                        ? new ResultadoFerramenta([Blocos.Texto($"A ferramenta {uso.Name} não está liberada para este agente.")], true)
                        : FerramentasAgente.Gravacao.Contains(uso.Name) && !confirmou
                            ? new ResultadoFerramenta([Blocos.Texto(GravacaoBloqueada)], true)
                            : await ferramentas.ExecutarAsync(uso.Name, uso.Input, ct);
                    resultados.Add(Blocos.ResultadoFerramenta(uso.ID, r.Conteudo, r.Erro));
                }
                novas.Add(NovaMensagem(conversa, "user", resultados, null));

                if (i == opcoes.Value.MaxIteracoes - 1)
                    textoFinal.Append("\n\n_Parei por excesso de etapas. Peça para continuar se precisar._");
            }
        }
        catch
        {
            // A conversa não é gravada pela metade, mas o que já foi consumido da API entra na conta do mês.
            await db.SaveChangesAsync(CancellationToken.None);
            throw;
        }

        // 3. Grava tudo de uma vez (histórico só cresce: nada é editado depois).
        conversa.TokensEntrada += entrada;
        conversa.TokensSaida += saida;
        db.Mensagens.AddRange(novas);
        await db.SaveChangesAsync(ct);

        // 4. Conversa ficou grande: o que já passou vira resumo e as próximas perguntas partem dele.
        var resumida = false;
        if (resumo.Precisa(entradaUltima))
        {
            var texto = await resumo.GerarAsync(conversa, [.. janela, .. novas], usuarioId, ct);
            if (texto is not null)
            {
                conversa.Resumo = $"{Contexto(conversa)}\n\n{ResumoConversa.BlocoResumo(texto)}";
                conversa.ResumoAteMensagemId = novas[^1].Id;
                resumida = true;
            }
            await db.SaveChangesAsync(ct);
        }

        var ultima = novas.Last(m => m.Papel == "assistant");
        var textoResposta = textoFinal.Length > 0 ? textoFinal.ToString() : "_(sem resposta em texto)_";
        return new RespostaAgente(new MensagemDto(ultima.Id, "assistant", textoResposta, ultima.CriadaEm),
            ferramentasUsadas, entrada, saida, resumida);
    }

    /// <summary>
    /// Modo de teste: a mensagem vai para o Claude Code do computador (assinatura de quem está logado nele), com o
    /// modelo e o esforço do agente e só as ferramentas liberadas para ele. Não conta na franquia de IA do sistema.
    /// O histórico vai como texto, já que cada chamada abre uma sessão nova do Claude Code.
    /// </summary>
    private async Task<RespostaAgente> EnviarPeloClaudeCodeAsync(int conversaId, EnviarMensagemRequest req, CancellationToken ct)
    {
        var conversa = await db.Conversas
                           .Include(c => c.Processo).ThenInclude(p => p!.Cliente)
                           .FirstOrDefaultAsync(c => c.Id == conversaId, ct)
                       ?? throw new NaoEncontradoException($"Conversa {conversaId} não encontrada.");
        var corte = conversa.ResumoAteMensagemId ?? 0;
        var janela = await db.Mensagens.Where(m => m.ConversaId == conversa.Id && m.Id > corte && m.TextoExibicao != null)
            .OrderBy(m => m.Id).ToListAsync(ct);

        var liberadas = FerramentasAgente.Definicoes.Select(NomeFerramenta).Where(f => Liberada(conversa, f)).ToList();

        var blocosUsuario = new List<JsonElement>();
        var pedido = new StringBuilder();
        if (conversa.Resumo is not null) pedido.Append(conversa.Resumo).Append("\n\n");
        else if (janela.Count == 0)
        {
            var contexto = Contexto(conversa);
            blocosUsuario.Add(Blocos.Texto(contexto));
            pedido.Append(contexto).Append("\n\n");
        }
        if (janela.Count > 0)
        {
            if (conversa.Resumo is null) pedido.Append(Contexto(conversa)).Append("\n\n");
            pedido.Append("# Conversa até aqui\n\n");
            foreach (var m in janela)
                pedido.Append(m.Papel == "user" ? "**Usuário:** " : "**Você respondeu:** ").Append(m.TextoExibicao).Append("\n\n");
            pedido.Append("# Nova mensagem do usuário\n\n");
        }

        var docIds = (req.DocumentoIds ?? []).Distinct().ToList();
        if (docIds.Count > 0)
        {
            var docs = await db.Documentos.Where(d => docIds.Contains(d.Id)).Select(d => new { d.Id, d.Nome }).ToListAsync(ct);
            foreach (var id in docIds.Where(id => docs.All(d => d.Id != id)))
                throw new NaoEncontradoException($"Documento {id} não encontrado.");
            var nota = "Documentos anexados a esta mensagem (abra com ler_documento): " +
                       string.Join("; ", docs.Select(d => $"id {d.Id} — {d.Nome}"));
            blocosUsuario.Add(Blocos.Texto(nota));
            pedido.Append(nota).Append("\n\n");
            if (!liberadas.Contains("ler_documento")) liberadas.Add("ler_documento");
        }
        blocosUsuario.Add(Blocos.Texto(req.Texto));
        pedido.Append(req.Texto);

        var sistema = conversa.InstrucoesSistema +
                      "\n\n# Ferramentas\nOs dados do escritório estão no servidor MCP \"advocacia\". Use só as ferramentas dele que estiverem disponíveis.";

        // Criar cobrança e dar baixa: fora da lista (negadas de verdade) até o usuário confirmar o resumo.
        if (liberadas.Intersect(FerramentasAgente.Gravacao).Any())
        {
            var confirmou = Confirmou(req.Texto, janela.Count > 0 || conversa.Resumo is not null);
            if (!confirmou) liberadas.RemoveAll(FerramentasAgente.Gravacao.Contains);
            if (!sistema.Contains(FerramentasAgente.RegraGravacao)) sistema += "\n\n" + FerramentasAgente.RegraGravacao;
            sistema += "\n" + (confirmou
                ? "- O usuário acabou de confirmar: grave exatamente o que você propôs na última resposta, uma vez só, e diga o que foi gravado."
                : "- Nesta resposta criar_cobranca e registrar_pagamento estão bloqueadas: mostre o resumo e pergunte \"Posso lançar?\".");
        }

        // WhatsApp (app WhatsApp MCP aberto neste PC): leitura sempre; envio só quando esta mensagem é a confirmação do usuário.
        List<string> whatsApp = [];
        if (await claudeCode.WhatsAppDisponivelAsync(ct))
        {
            whatsApp.AddRange(WhatsAppRegras.Leitura);
            var confirmou = WhatsAppRegras.EhConfirmacao(req.Texto) && janela.Count > 0;
            if (confirmou) whatsApp.Add(WhatsAppRegras.Envio);
            sistema += "\n\n" + WhatsAppRegras.Texto + "\n" + (confirmou
                ? "- O usuário acabou de confirmar. Envie exatamente a mensagem que você propôs na sua última resposta, para aquele contato, uma única vez, e diga que enviou."
                : "- Nesta resposta o envio está bloqueado. Para propor um envio, mostre o contato (nome e número) e o texto exato e termine perguntando \"Posso enviar?\". O envio só é liberado quando o usuário responder confirmando (ex.: \"ok\", \"pode enviar\").");
        }

        log.LogInformation("Conversa {Conversa}: enviando pelo Claude Code ({Modelo}, {Esforco}, WhatsApp: {WhatsApp})",
            conversa.Id, conversa.Modelo, conversa.Esforco, whatsApp.Count > 0);
        var r = await claudeCode.ExecutarAsync(sistema, pedido.ToString(), conversa.Modelo, conversa.Esforco, liberadas, whatsApp, ct);

        var texto = string.IsNullOrWhiteSpace(r.Texto) ? "_(sem resposta em texto)_" : r.Texto;
        var usuario = NovaMensagem(conversa, "user", blocosUsuario, req.Texto);
        var resposta = NovaMensagem(conversa, "assistant", [Blocos.Texto(texto)], texto);
        conversa.TokensEntrada += r.Entrada;
        conversa.TokensSaida += r.Saida;
        db.Mensagens.AddRange(usuario, resposta);
        await db.SaveChangesAsync(ct);

        return new RespostaAgente(new MensagemDto(resposta.Id, "assistant", texto, resposta.CriadaEm),
            r.Ferramentas, r.Entrada, r.Saida, false);
    }

    private const string GravacaoBloqueada =
        "Gravação bloqueada: mostre ao usuário o resumo do que vai lançar e pergunte \"Posso lançar?\". Só dá para gravar na resposta em que ele confirmar.";

    /// <summary>Confirmação curta ("ok", "pode lançar") a uma proposta anterior da conversa.</summary>
    private static bool Confirmou(string texto, bool temHistorico) => temHistorico && WhatsAppRegras.EhConfirmacao(texto);

    /// <summary>O agente tem criar_cobranca ou registrar_pagamento (null = todas as ferramentas).</summary>
    public static bool GravaCobranca(string? ferramentas) =>
        ferramentas is null || ferramentas.Split(',', StringSplitOptions.TrimEntries).Intersect(FerramentasAgente.Gravacao).Any();

    private bool financeiro;

    private bool Liberada(Conversa c, string ferramenta) =>
        (financeiro || !FerramentasAgente.Cobranca.Contains(ferramenta)) &&
        (c.Ferramentas is null || c.Ferramentas.Split(',', StringSplitOptions.TrimEntries).Contains(ferramenta));

    /// <summary>Modelos com fallback de recusa no servidor (o Haiku não tem).</summary>
    private static bool TemFallback(string modelo) =>
        modelo.StartsWith("claude-opus-5") || modelo.StartsWith("claude-sonnet-5-5") || modelo.StartsWith("claude-fable-5");

    private string SobreEscritorio()
    {
        var nome = config["Escritorio:Nome"];
        var info = config["Escritorio:Sobre"];
        if (string.IsNullOrWhiteSpace(nome) && string.IsNullOrWhiteSpace(info)) return "";
        return $"# Sobre o escritório\n{nome}{(string.IsNullOrWhiteSpace(info) ? "" : "\n" + info)}";
    }

    private MessageCreateParams Parametros(Conversa conversa, List<Mensagem> historico)
    {
        var mensagens = historico.Select((m, i) => ParaApi(m, i == 0 ? conversa.Resumo : null)).ToList();
        var p = new MessageCreateParams
        {
            Model = conversa.Modelo,
            MaxTokens = opcoes.Value.MaxTokens,
            System = conversa.InstrucoesSistema,
            Messages = mensagens,
            Tools = FerramentasAgente.Definicoes.Where(f => Liberada(conversa, NomeFerramenta(f))).ToList(),
            OutputConfig = new BetaOutputConfig { Effort = Esforco(conversa.Esforco) },
            // Cache automático do prefixo (instruções, ferramentas, documentos e histórico): perguntas seguintes ficam bem mais baratas.
            CacheControl = new BetaCacheControlEphemeral(),
        };
        if (TemFallback(conversa.Modelo))
        {
            // Se o modelo recusar por um classificador de segurança, a própria API tenta o modelo recomendado.
            p = p with { Betas = ["server-side-fallback-2026-07-01"], Fallbacks = new Default() };
        }
        return p;
    }

    private static string NomeFerramenta(BetaToolUnion f) => f.TryPickBetaTool(out var t) ? t.Name : "";

    /// <summary>A primeira mensagem da janela leva o resumo na frente (fixo até o próximo resumo).</summary>
    private static BetaMessageParam ParaApi(Mensagem m, string? prefixo)
    {
        var blocos = Blocos.Desserializar(m.ConteudoJson).Select(e => new BetaContentBlockParam(e)).ToList();
        if (prefixo is not null) blocos.Insert(0, new BetaContentBlockParam(Blocos.Texto(prefixo)));
        return m.Papel == "user"
            ? new BetaUserMessageParam { Content = blocos }
            : new BetaAssistantMessageParam { Content = blocos };
    }

    private static Effort Esforco(string valor) => valor switch
    {
        "low" => Effort.Low,
        "high" => Effort.High,
        "xhigh" => Effort.Xhigh,
        "max" => Effort.Max,
        _ => Effort.Medium,
    };

    private string Contexto(Conversa c)
    {
        var hoje = TimeZoneInfo.ConvertTime(relogio.GetUtcNow(), FusoBrasilia()).ToString("dddd, dd/MM/yyyy", new CultureInfo("pt-BR"));
        var sb = new StringBuilder($"[Contexto do sistema] Data de hoje: {hoje}.");
        if (c.Processo is { } p)
        {
            sb.Append($"\nEsta conversa é sobre o processo {p.Id}: \"{p.Titulo}\"");
            if (p.Numero is not null) sb.Append($", nº {p.Numero}");
            sb.Append($", cliente {p.Cliente?.Nome} (id {p.ClienteId}).");
            sb.Append(" Use obter_processo para ver os dados e os documentos anexados.");
        }
        return sb.ToString();
    }

    private static TimeZoneInfo FusoBrasilia()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo"); }
        catch (TimeZoneNotFoundException) { return TimeZoneInfo.Utc; }
    }

    private Mensagem NovaMensagem(Conversa c, string papel, IEnumerable<JsonElement> blocos, string? exibicao) => new()
    {
        ConversaId = c.Id,
        Papel = papel,
        ConteudoJson = Blocos.Serializar(blocos),
        TextoExibicao = exibicao,
        CriadaEm = relogio.GetUtcNow().UtcDateTime,
    };
}
