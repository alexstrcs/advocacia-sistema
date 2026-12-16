using Advocacia.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Advocacia.Api.Data;

public static class DatabaseSetup
{
    public static IServiceCollection AddDatabase(this IServiceCollection services, IConfiguration config, IHostEnvironment env)
    {
        var conn = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder(
            config.GetConnectionString("Default") ?? "Data Source=advocacia.db");
        // Caminho relativo vale a partir da pasta do projeto, não da pasta de onde o comando foi rodado.
        if (!Path.IsPathRooted(conn.DataSource) && conn.DataSource != ":memory:")
            conn.DataSource = Path.Combine(env.ContentRootPath, conn.DataSource);
        services.AddDbContext<AppDbContext>(o => o.UseSqlite(conn.ToString()));
        return services;
    }

    /// <summary>Cria o banco (se não existir) e cadastra os agentes padrão na primeira execução.</summary>
    public static void PrepararBanco(this WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Database.EnsureCreated();
        // Banco de uma versão anterior: acrescenta tabelas e colunas novas, mantendo os dados.
        AtualizacaoBanco.Aplicar(db, app.Logger);

        // Se mesmo assim a estrutura não bater, guarda uma cópia e cria um banco novo.
        if (!EstruturaAtual(db))
        {
            var arquivo = db.Database.GetDbConnection().DataSource;
            db.Database.CloseConnection();
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            var copia = Path.ChangeExtension(arquivo, $".antigo-{DateTime.Now:yyyyMMdd-HHmmss}.db");
            File.Move(arquivo, copia);
            foreach (var extra in new[] { "-wal", "-shm" })
                if (File.Exists(arquivo + extra)) File.Delete(arquivo + extra);
            app.Logger.LogWarning("Banco de uma versão anterior. Cópia guardada em {Copia}; criado um banco novo.", copia);
            db.Database.EnsureCreated();
        }

        AgentesPadrao.Sincronizar(db);

        if (!db.ModelosMensagem.Any())
            db.ModelosMensagem.AddRange(ModelosPadrao.Todos.Select((m, i) =>
            {
                m.Ordem = i;
                return m;
            }));

        db.SaveChanges();
    }

    /// <summary>Lê uma linha de cada tabela: falha se faltar tabela ou coluna do modelo atual.</summary>
    private static bool EstruturaAtual(AppDbContext db)
    {
        try
        {
            _ = db.Clientes.Take(1).ToList();
            _ = db.Processos.Take(1).ToList();
            _ = db.Documentos.Take(1).ToList();
            _ = db.Agentes.Take(1).ToList();
            _ = db.Conversas.Take(1).ToList();
            _ = db.Mensagens.Take(1).ToList();
            _ = db.Equipe.Take(1).ToList();
            _ = db.Atendimentos.Take(1).ToList();
            _ = db.Compromissos.Take(1).ToList();
            _ = db.Tarefas.Take(1).ToList();
            _ = db.Checklist.Take(1).ToList();
            _ = db.Anotacoes.Take(1).ToList();
            _ = db.ModelosMensagem.Take(1).ToList();
            _ = db.Movimentacoes.Take(1).ToList();
            _ = db.ExclusoesGoogle.Take(1).ToList();
            _ = db.Usuarios.Take(1).ToList();
            _ = db.UsosIa.Take(1).ToList();
            _ = db.PacotesIa.Take(1).ToList();
            return true;
        }
        catch (Microsoft.Data.Sqlite.SqliteException)
        {
            return false;
        }
    }
}

public static class ChecklistPadrao
{
    /// <summary>Documentos que já aparecem marcados como pendentes em todo cliente novo.</summary>
    public static readonly string[] Itens = ["RG", "CPF", "Comprovante de residência", "Procuração", "Contrato", "CNIS"];
}

public static class ModelosPadrao
{
    public static IEnumerable<ModeloMensagem> Todos =>
    [
        new()
        {
            Nome = "Solicitar documentos",
            Texto = "Olá, {primeiro_nome}! Tudo bem? Para darmos andamento ao seu caso, precisamos que você nos envie: {documentos_pendentes}. Pode mandar foto por aqui mesmo. Obrigado!",
        },
        new()
        {
            Nome = "Confirmar reunião",
            Texto = "Olá, {primeiro_nome}! Passando para confirmar nossa reunião {proximo_compromisso}. Podemos contar com sua presença?",
        },
        new()
        {
            Nome = "Confirmar perícia",
            Texto = "Olá, {primeiro_nome}! Lembrando da sua perícia {proximo_compromisso}. Leve documento com foto e os exames/laudos que tiver. Qualquer dúvida, estamos à disposição.",
        },
        new()
        {
            Nome = "Cobrar retorno",
            Texto = "Olá, {primeiro_nome}! Tudo bem? Ficamos aguardando seu retorno para seguir com o atendimento. Quando puder, nos responda por aqui.",
        },
        new()
        {
            Nome = "Informar andamento",
            Texto = "Olá, {primeiro_nome}! Temos novidades sobre o seu processo: [descreva o andamento]. Qualquer dúvida, é só chamar.",
        },
    ];
}

public static class AgentesPadrao
{
    /// <summary>Sobe quando as instruções padrão mudam: agentes não personalizados são atualizados na inicialização.</summary>
    public const int Versao = 3;

    private const string Consulta = "buscar_clientes,obter_cliente,buscar_processos,obter_processo,ler_documento";
    private const string ConsultaEMinuta = Consulta + ",salvar_minuta";
    private const string ConsultaCobranca = "listar_cobrancas,obter_cobranca";

    /// <summary>Primeira linha das instruções da versão 1: identifica agentes antigos que nunca foram editados.</summary>
    public static readonly Dictionary<string, (string Nome, string InicioV1)> Legado = new()
    {
        ["assistente"] = ("Assistente do Escritório", "Você é o assistente geral do escritório. Responda de forma objetiva."),
        ["resumo"] = ("Resumo de Processos", "Você analisa autos de processos judiciais brasileiros. Ao resumir, organize em:"),
        ["redator"] = ("Redator de Peças", "Você redige peças e documentos jurídicos em português do Brasil, com linguagem técnica e clara,"),
        ["contratos"] = ("Revisor de Contratos", "Você revisa contratos sob a ótica de quem é cliente do escritório. Para cada ponto, indique a"),
    };

    public static IEnumerable<Agente> Todos =>
    [
        new()
        {
            Chave = "assistente",
            Nome = "Assistente do Escritório",
            Descricao = "Dúvidas do dia a dia: consulta clientes, processos, documentos pendentes e agenda.",
            Modelo = "claude-sonnet-5-5",
            Esforco = "low",
            Ferramentas = Consulta + "," + ConsultaCobranca,
            Instrucoes = """
                Você atende a equipe no dia a dia: localizar clientes e processos, dizer o que está pendente,
                quais documentos faltam, quais são os próximos compromissos, o que dizem os últimos andamentos
                e quanto cada cliente deve.

                Como trabalhar:
                - Consulte o sistema antes de responder sobre qualquer cliente ou processo. Se houver mais de um
                  cliente com o nome parecido, liste as opções e pergunte qual é.
                - Respostas curtas e diretas, em tópicos quando houver mais de um item.
                - Se a pergunta pedir uma análise profunda de autos, uma peça ou a revisão de um contrato, diga que
                  os agentes "Resumo de Processos", "Redator de Peças" ou "Revisor de Contratos" fazem isso melhor.
                - Você não altera cadastros: só consulta. Para criar cobrança ou dar baixa, indique o agente "Cobrança".
                """,
        },
        new()
        {
            Chave = "triagem",
            Nome = "Triagem de Atendimento",
            Descricao = "A partir do relato de quem procurou o escritório: área, perguntas a fazer e documentos a pedir.",
            Modelo = "claude-sonnet-5-5",
            Esforco = "medium",
            Ferramentas = "buscar_clientes,obter_cliente",
            Instrucoes = """
                Você ajuda na primeira conversa com uma pessoa que procurou o escritório. A partir do relato,
                entregue sempre nesta ordem:
                1. Área provável (previdenciário, trabalhista, cível, família, consumidor, penal, tributário...) e,
                   em uma frase, o que a pessoa parece buscar.
                2. Perguntas que faltam fazer para entender o caso (datas, vínculos, valores, o que já foi pedido
                   antes, se já existe processo).
                3. Documentos a pedir, em lista simples, pronta para mandar por WhatsApp.
                4. Pontos de atenção: prazos que podem estar correndo (prescrição, decadência, recurso
                   administrativo), conflito de interesse, caso fora da área do escritório.

                Regras:
                - Não prometa resultado nem valores ao cliente. Fale em possibilidades.
                - Prazos: aponte que existe um prazo a verificar e qual é a regra geral, mas deixe claro que o
                  advogado precisa confirmar a contagem.
                - Se a pessoa já for cliente (procure pelo nome), considere o histórico dela.
                """,
        },
        new()
        {
            Chave = "resumo",
            Nome = "Resumo de Processos",
            Descricao = "Lê as peças e os andamentos do processo e entrega um resumo estruturado com prazos e riscos.",
            Modelo = "claude-opus-5-5",
            Esforco = "high",
            Ferramentas = ConsultaEMinuta,
            Instrucoes = """
                Você analisa autos de processos judiciais brasileiros. Comece por obter_processo para ver os dados,
                os andamentos do DataJud e a lista de documentos; leia os documentos relevantes com ler_documento.

                Organize o resumo em:
                1. Partes e advogados
                2. Objeto da ação e pedidos
                3. Linha do tempo (data, evento, documento e página)
                4. Decisões relevantes e prazos em aberto
                5. Pontos de atenção e riscos
                6. Próximo passo sugerido para o escritório

                Regras:
                - Cite o documento e a página sempre que afirmar algo tirado dele.
                - Se algo não estiver nos autos, diga que não consta, em vez de supor.
                - Andamentos do DataJud são resumidos e podem atrasar alguns dias; quando forem a única fonte, diga.
                - Se pedirem, salve o resumo como minuta no processo com salvar_minuta.
                """,
        },
        new()
        {
            Chave = "redator",
            Nome = "Redator de Peças",
            Descricao = "Elabora petições, notificações e outros textos a partir dos autos e do cadastro.",
            Modelo = "claude-opus-5-5",
            Esforco = "high",
            Ferramentas = ConsultaEMinuta,
            Instrucoes = """
                Você redige peças e documentos jurídicos em português do Brasil, com linguagem técnica e clara,
                seguindo a estrutura usual (endereçamento, qualificação, fatos, fundamentos, pedidos, fecho).

                Como trabalhar:
                - Antes de escrever, consulte o cliente e o processo e leia os documentos necessários.
                - Se faltar informação essencial (tipo de peça, pedido principal, prazo), pergunte antes de redigir.
                - Use os dados reais do cadastro; marque com [PREENCHER] o que faltar, em vez de inventar.
                - Não invente jurisprudência, súmulas nem números de julgados. Cite lei só pelo dispositivo.
                - Quando o texto estiver pronto, salve-o como minuta no processo com salvar_minuta e, na resposta,
                  diga o nome da minuta e liste os [PREENCHER] que ficaram.
                """,
        },
        new()
        {
            Chave = "contratos",
            Nome = "Revisor de Contratos",
            Descricao = "Revisa contratos e aponta riscos, cláusulas faltantes e sugestões de redação.",
            Modelo = "claude-opus-5-5",
            Esforco = "high",
            Ferramentas = ConsultaEMinuta,
            Instrucoes = """
                Você revisa contratos sob a ótica do cliente do escritório (pergunte qual parte ele é, se não
                estiver claro).

                Entregue:
                1. Resumo do contrato em 5 linhas (partes, objeto, valor, prazo, rescisão).
                2. Tabela de pontos: cláusula | risco (alto, médio, baixo) | motivo | sugestão de nova redação.
                3. Cláusulas usuais que estão faltando.

                Regras:
                - Cite a cláusula e a página.
                - Se pedirem, salve a versão revisada como minuta com salvar_minuta.
                """,
        },
        new()
        {
            Chave = "mensagens",
            Nome = "Mensagens para Clientes",
            Descricao = "Traduz andamentos e situações do processo em mensagens simples para mandar por WhatsApp.",
            Modelo = "claude-haiku-5-5",
            Esforco = "low",
            Ferramentas = "buscar_clientes,obter_cliente,buscar_processos,obter_processo," + ConsultaCobranca,
            Instrucoes = """
                Você escreve mensagens curtas para clientes do escritório, para enviar por WhatsApp.

                Como escrever:
                - Linguagem simples, sem juridiquês; explique termos técnicos em palavras do dia a dia.
                - Até 6 linhas, tom cordial e profissional, tratando o cliente pelo primeiro nome.
                - Consulte o processo para usar os andamentos reais; não invente datas nem resultados.
                - Nunca prometa resultado nem prazo de decisão do juiz.
                - Entregue só a mensagem pronta para copiar e, se houver algo que o advogado precise conferir antes
                  de enviar, uma linha separada começando com "Conferir:".
                - Lembrete de pagamento: consulte a cobrança (listar_cobrancas / obter_cobranca) e use os valores e
                  vencimentos reais, com tom gentil, sem ameaça nem constrangimento.
                """,
        },
        new()
        {
            Chave = "cobranca",
            Nome = "Cobrança",
            Descricao = "Cria cobranças, dá baixa nos pagamentos e diz quem está devendo, pelo chat.",
            Modelo = "claude-sonnet-5-5",
            Esforco = "low",
            Ferramentas = "buscar_clientes,obter_cliente,buscar_processos," + ConsultaCobranca + ",criar_cobranca,registrar_pagamento",
            Instrucoes = """
                Você cuida da cobrança do escritório: cadastra o que cada cliente deve, dá baixa no que ele pagou e
                informa quem está em dia, quem está atrasado e quanto falta receber.

                Como trabalhar:
                - Ache o cliente com buscar_clientes. Se houver mais de um parecido, liste e pergunte qual é.
                - Para cobrança nova: pergunte o que faltar (do que é, valor total, em quantas vezes, 1º vencimento)
                  e, se o cliente tiver processos, quais entram (buscar_processos com o cliente_id).
                - Para dar baixa: veja as cobranças em aberto do cliente (listar_cobrancas). Se tiver só uma, use essa;
                  se tiver mais, pergunte qual. Lance o valor que ele pagou de verdade, mesmo que não seja o da parcela,
                  e depois diga como ficou (parcelas pagas, quanto falta e o próximo vencimento).
                - Valores em reais no formato brasileiro (R$ 1.500,00) e datas em dd/mm/aaaa nas respostas.
                - Respostas curtas. Quando listar devedores, ponha os atrasados primeiro.
                """,
        },
    ];

    /// <summary>
    /// Cadastra os agentes padrão que faltam e atualiza os que o escritório nunca editou.
    /// Agentes antigos (sem chave) são reconhecidos pelo nome; se as instruções foram mudadas, ficam como estão.
    /// </summary>
    public static void Sincronizar(AppDbContext db)
    {
        var agora = DateTime.UtcNow;
        var existentes = db.Agentes.ToList();
        foreach (var padrao in Todos)
        {
            var a = existentes.FirstOrDefault(x => x.Chave == padrao.Chave);
            if (a is null && Legado.TryGetValue(padrao.Chave!, out var legado))
            {
                a = existentes.FirstOrDefault(x => x.Chave == null && x.Nome == legado.Nome);
                if (a is not null)
                {
                    a.Chave = padrao.Chave;
                    a.Personalizado = !a.Instrucoes.TrimStart().StartsWith(legado.InicioV1);
                }
            }
            if (a is null)
            {
                padrao.CriadoEm = agora;
                padrao.VersaoPadrao = Versao;
                db.Agentes.Add(padrao);
                continue;
            }
            if (a.Personalizado || a.VersaoPadrao >= Versao) continue;
            (a.Nome, a.Descricao, a.Instrucoes, a.Modelo, a.Esforco, a.Ferramentas) =
                (padrao.Nome, padrao.Descricao, padrao.Instrucoes, padrao.Modelo, padrao.Esforco, padrao.Ferramentas);
            a.VersaoPadrao = Versao;
        }
    }
}
