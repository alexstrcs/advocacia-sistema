using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Advocacia.Api.Contracts;
using Advocacia.Api.Controllers;
using Advocacia.Api.Data;
using Advocacia.Api.Domain;
using Advocacia.Api.Services.Claude;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Advocacia.Tests;

/// <summary>Login, perfis e usuários.</summary>
public class AcessoTests(ApiFactory f) : IClassFixture<ApiFactory>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };
    private readonly HttpClient _admin = f.CreateClient();

    [Fact]
    public async Task Api_exige_login_e_telas_estaticas_nao()
    {
        var anonimo = f.ClienteAnonimo();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonimo.GetAsync("/api/clientes")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await anonimo.GetAsync("/index.html")).StatusCode);

        var s = await anonimo.GetFromJsonAsync<SituacaoAcesso>("/api/auth/situacao", Json);
        Assert.False(s!.PrecisaConfigurar);
        Assert.Null(s.Usuario);
    }

    [Fact]
    public async Task Primeiro_acesso_so_funciona_uma_vez_e_senha_errada_e_recusada()
    {
        var anonimo = f.ClienteAnonimo();
        var r = await anonimo.PostAsJsonAsync("/api/auth/primeiro-acesso", new { nome = "Intruso", email = "x@teste.local", senha = "OutraSenha123" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.StatusCode);

        r = await anonimo.PostAsJsonAsync("/api/auth/entrar", new { email = ApiFactory.EmailAdmin, senha = "errada123" });
        Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
    }

    [Fact]
    public async Task Bloqueia_depois_de_cinco_senhas_erradas()
    {
        var u = await CriarUsuario("TESTE QA Bloqueio", "bloqueio@teste.local", PerfilUsuario.Advogado, "Provisoria123");
        var anonimo = f.ClienteAnonimo();
        for (var i = 0; i < 5; i++)
            await anonimo.PostAsJsonAsync("/api/auth/entrar", new { email = u.Email, senha = "errada123" });

        var r = await anonimo.PostAsJsonAsync("/api/auth/entrar", new { email = u.Email, senha = "Provisoria123" });
        Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
        Assert.Contains("bloqueado", await r.Content.ReadAsStringAsync());

        // O administrador destrava definindo uma senha provisória.
        (await _admin.PostAsJsonAsync($"/api/usuarios/{u.Id}/redefinir-senha", new { senhaProvisoria = "NovaProvisoria1" })).EnsureSuccessStatusCode();
        await f.ClienteComo(u.Email, "NovaProvisoria1");
    }

    [Fact]
    public async Task Usuario_novo_troca_a_senha_provisoria_e_vira_membro_da_equipe()
    {
        var u = await CriarUsuario("TESTE QA Ana", "ana@teste.local", PerfilUsuario.Advogado, "Provisoria123");
        Assert.True(u.TrocarSenha);
        Assert.NotNull(u.MembroId);
        var equipe = await _admin.GetFromJsonAsync<List<MembroDto>>("/api/equipe", Json);
        Assert.Contains(equipe!, m => m.Id == u.MembroId && m.Nome == "TESTE QA Ana");

        var ana = await f.ClienteComo(u.Email, "Provisoria123");
        var fraca = await ana.PostAsJsonAsync("/api/auth/trocar-senha", new { senhaAtual = "Provisoria123", novaSenha = "curta" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, fraca.StatusCode);

        var r = await ana.PostAsJsonAsync("/api/auth/trocar-senha", new { senhaAtual = "Provisoria123", novaSenha = "SenhaDaAna2026" });
        r.EnsureSuccessStatusCode();
        Assert.False((await r.Content.ReadFromJsonAsync<UsuarioLogado>(Json))!.TrocarSenha);
        // A sessão continua valendo depois da troca.
        Assert.Equal(HttpStatusCode.OK, (await ana.GetAsync("/api/clientes")).StatusCode);

        // Anotação sai com o nome de quem está logado.
        var c = await (await ana.PostAsJsonAsync("/api/clientes", new { nome = "TESTE QA Cliente da Ana" })).Content.ReadFromJsonAsync<ClienteDetalhe>(Json);
        var nota = await (await ana.PostAsJsonAsync($"/api/clientes/{c!.Id}/anotacoes", new { texto = "Ligou hoje" })).Content.ReadFromJsonAsync<AnotacaoDto>(Json);
        Assert.Equal("TESTE QA Ana", nota!.Autor);
    }

    [Fact]
    public async Task Desativar_usuario_derruba_a_sessao_dele()
    {
        var u = await CriarUsuario("TESTE QA Saiu", "saiu@teste.local", PerfilUsuario.Advogado, "Provisoria123");
        var dele = await f.ClienteComo(u.Email, "Provisoria123");
        Assert.Equal(HttpStatusCode.OK, (await dele.GetAsync("/api/clientes")).StatusCode);

        (await _admin.PutAsJsonAsync($"/api/usuarios/{u.Id}", new { nome = u.Nome, perfil = "Advogado", ativo = false, membroId = u.MembroId }))
            .EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await dele.GetAsync("/api/clientes")).StatusCode);
    }

    [Fact]
    public async Task Nao_deixa_o_escritorio_sem_administrador()
    {
        var eu = await _admin.GetFromJsonAsync<SituacaoAcesso>("/api/auth/situacao", Json);
        var lista = await _admin.GetFromJsonAsync<List<UsuarioDto>>("/api/usuarios", Json);
        var outrosAdmins = lista!.Count(x => x.Ativo && x.Perfil == "Administrador" && x.Id != eu!.Usuario!.Id);
        if (outrosAdmins > 0) return; // outro teste criou admin: a regra não se aplica

        var r = await _admin.PutAsJsonAsync($"/api/usuarios/{eu!.Usuario!.Id}", new { nome = "TESTE QA Admin", perfil = "Advogado", ativo = true });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.StatusCode);
    }

    [Fact]
    public async Task Secretaria_nao_exclui_nem_configura_e_advogado_nao_gerencia_usuarios()
    {
        var s = await CriarUsuario("TESTE QA Secretaria", "secretaria@teste.local", PerfilUsuario.Secretaria, "Provisoria123");
        var sec = await f.ClienteComo(s.Email, "Provisoria123");

        var c = await (await sec.PostAsJsonAsync("/api/clientes", new { nome = "TESTE QA Cliente da Secretaria" })).Content.ReadFromJsonAsync<ClienteDetalhe>(Json);
        Assert.NotNull(c); // cadastra normalmente
        Assert.Equal(HttpStatusCode.Forbidden, (await sec.DeleteAsync($"/api/clientes/{c!.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await sec.PostAsJsonAsync("/api/equipe", new { nome = "X" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await sec.GetAsync("/api/usuarios")).StatusCode);

        var a = await CriarUsuario("TESTE QA Advogado", "advogado@teste.local", PerfilUsuario.Advogado, "Provisoria123");
        var adv = await f.ClienteComo(a.Email, "Provisoria123");
        Assert.Equal(HttpStatusCode.Forbidden, (await adv.GetAsync("/api/usuarios")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await adv.PostAsJsonAsync("/api/agentes", new { nome = "X", instrucoes = "Y" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await adv.DeleteAsync($"/api/clientes/{c.Id}")).StatusCode);
    }

    [Fact]
    public async Task Cobranca_so_para_administrador_e_quem_tem_acesso_financeiro()
    {
        Assert.Equal(HttpStatusCode.OK, (await _admin.GetAsync("/api/cobrancas")).StatusCode);

        var u = await CriarUsuario("TESTE QA Sem Financeiro", "semfinanceiro@teste.local", PerfilUsuario.Advogado, "Provisoria123");
        Assert.False(u.AcessoFinanceiro);
        var adv = await f.ClienteComo(u.Email, "Provisoria123");
        Assert.Equal(HttpStatusCode.Forbidden, (await adv.GetAsync("/api/cobrancas")).StatusCode);
        Assert.False((await adv.GetFromJsonAsync<SituacaoAcesso>("/api/auth/situacao", Json))!.Usuario!.Financeiro);

        // O agente de IA também fica sem as ferramentas de cobrança para essa pessoa.
        var assistente = (await adv.GetFromJsonAsync<List<AgenteDto>>("/api/agentes", Json))!.First(x => x.Nome == "Assistente do Escritório");
        var conv = await (await adv.PostAsJsonAsync("/api/conversas", new { agenteId = assistente.Id })).Content.ReadFromJsonAsync<ConversaResumo>(Json);
        f.Claude.Respostas.Enqueue(ClaudeFalso.Resposta("end_turn", ClaudeFalso.Texto("Ok.")));
        f.Claude.Respostas.Enqueue(ClaudeFalso.Resposta("end_turn", ClaudeFalso.Texto("- resumo")));
        (await adv.PostAsJsonAsync($"/api/conversas/{conv!.Id}/mensagens", new { texto = "Quem está devendo?" })).EnsureSuccessStatusCode();
        var ferramentas = JsonSerializer.Serialize(f.Claude.Pedidos.Last(p => p.Tools is not null).Tools);
        Assert.DoesNotContain("listar_cobrancas", ferramentas);
        Assert.Contains("buscar_clientes", ferramentas);

        // Marcou o acesso: a sessão antiga cai e, entrando de novo, a cobrança abre.
        (await _admin.PutAsJsonAsync($"/api/usuarios/{u.Id}", new { nome = u.Nome, perfil = "Advogado", ativo = true, membroId = u.MembroId, acessoFinanceiro = true }))
            .EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await adv.GetAsync("/api/clientes")).StatusCode);
        var adv2 = await f.ClienteComo(u.Email, "Provisoria123");
        Assert.Equal(HttpStatusCode.OK, (await adv2.GetAsync("/api/cobrancas")).StatusCode);
        Assert.True((await adv2.GetFromJsonAsync<SituacaoAcesso>("/api/auth/situacao", Json))!.Usuario!.Financeiro);
    }

    [Fact]
    public async Task Entra_com_nome_de_usuario_ou_email_e_manter_conectado_dura_30_dias()
    {
        var r = await _admin.PostAsJsonAsync("/api/usuarios", new { nome = "TESTE QA Login", email = "login@teste.local", perfil = "Advogado", senhaProvisoria = "Provisoria123", nomeUsuario = " TESTE.Login " });
        r.EnsureSuccessStatusCode();
        var u = (await r.Content.ReadFromJsonAsync<UsuarioDto>(Json))!;
        Assert.Equal("teste.login", u.NomeUsuario);

        // Nome de usuário repetido ou inválido é recusado.
        r = await _admin.PostAsJsonAsync("/api/usuarios", new { nome = "TESTE QA Outro", email = "outro@teste.local", perfil = "Advogado", senhaProvisoria = "Provisoria123", nomeUsuario = "teste.login" });
        Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);
        r = await _admin.PostAsJsonAsync("/api/usuarios", new { nome = "TESTE QA Outro", email = "outro@teste.local", perfil = "Advogado", senhaProvisoria = "Provisoria123", nomeUsuario = "joão silva" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.StatusCode);

        // Pelo nome de usuário, sem "manter conectado": cookie de sessão (sem data de validade).
        var anonimo = f.ClienteAnonimo();
        r = await anonimo.PostAsJsonAsync("/api/auth/entrar", new { login = "Teste.Login", senha = "Provisoria123" });
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var cookie = r.Headers.GetValues("Set-Cookie").First(c => c.StartsWith("advocacia.sessao="));
        Assert.DoesNotContain("expires=", cookie, StringComparison.OrdinalIgnoreCase);

        // Pelo e-mail, com "manter conectado": cookie que vale 30 dias.
        r = await f.ClienteAnonimo().PostAsJsonAsync("/api/auth/entrar", new { login = "LOGIN@teste.local", senha = "Provisoria123", lembrar = true });
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        cookie = r.Headers.GetValues("Set-Cookie").First(c => c.StartsWith("advocacia.sessao="));
        var expira = DateTimeOffset.Parse(cookie.Split(';').First(x => x.Trim().StartsWith("expires=", StringComparison.OrdinalIgnoreCase)).Split('=')[1]);
        Assert.InRange((expira - DateTimeOffset.UtcNow).TotalDays, 29, 31);

        // Quem ainda manda "email" (versão antiga da tela) continua entrando.
        r = await f.ClienteAnonimo().PostAsJsonAsync("/api/auth/entrar", new { email = "login@teste.local", senha = "Provisoria123" });
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);

        // Senha errada pelo nome de usuário: mesma mensagem genérica.
        r = await f.ClienteAnonimo().PostAsJsonAsync("/api/auth/entrar", new { login = "teste.login", senha = "errada1234" });
        Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);

        // Editar sem mandar o campo mantém; mandar vazio tira.
        var put = await _admin.PutAsJsonAsync($"/api/usuarios/{u.Id}", new { nome = u.Nome, perfil = "Advogado", ativo = true });
        Assert.Equal("teste.login", (await put.Content.ReadFromJsonAsync<UsuarioDto>(Json))!.NomeUsuario);
        put = await _admin.PutAsJsonAsync($"/api/usuarios/{u.Id}", new { nome = u.Nome, perfil = "Advogado", ativo = true, nomeUsuario = "" });
        Assert.Null((await put.Content.ReadFromJsonAsync<UsuarioDto>(Json))!.NomeUsuario);
    }

    [Fact]
    public async Task Admin_salvando_o_proprio_cadastro_continua_logado()
    {
        var lista = await _admin.GetFromJsonAsync<List<UsuarioDto>>("/api/usuarios", Json);
        var admin = lista!.First(u => u.Email == ApiFactory.EmailAdmin);
        // A tela manda acessoFinanceiro = true para o administrador (ele sempre tem).
        var r = await _admin.PutAsJsonAsync($"/api/usuarios/{admin.Id}", new { nome = admin.Nome, perfil = "Administrador", ativo = true, acessoFinanceiro = true, membroId = admin.MembroId });
        r.EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.OK, (await _admin.GetAsync("/api/clientes")).StatusCode);
    }

    private async Task<UsuarioDto> CriarUsuario(string nome, string email, PerfilUsuario perfil, string senha)
    {
        var r = await _admin.PostAsJsonAsync("/api/usuarios", new { nome, email, perfil = perfil.ToString(), senhaProvisoria = senha });
        r.EnsureSuccessStatusCode();
        return (await r.Content.ReadFromJsonAsync<UsuarioDto>(Json))!;
    }
}

/// <summary>Franquia mínima: duas respostas do Opus já estouram.</summary>
public class ApiFactoryFranquia : ApiFactory
{
    public ApiFactoryFranquia() => FranquiaUsd = 0.001m;
}

/// <summary>Limite de contexto baixo: toda resposta já dispara o resumo.</summary>
public class ApiFactoryResumo : ApiFactory
{
    public ApiFactoryResumo() => LimiteContexto = 50;
}

public class FranquiaIaTests(ApiFactoryFranquia f) : IClassFixture<ApiFactoryFranquia>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly HttpClient _http = f.CreateClient();

    [Fact]
    public async Task Uso_aparece_em_percentual_trava_no_limite_e_pacote_libera()
    {
        var redator = (await _http.GetFromJsonAsync<List<AgenteDto>>("/api/agentes", Json))!.First(a => a.Nome == "Redator de Peças");
        var conv = await (await _http.PostAsJsonAsync("/api/conversas", new { agenteId = redator.Id })).Content.ReadFromJsonAsync<ConversaResumo>(Json);

        // Cada resposta falsa: 100 tokens de entrada e 20 de saída no Opus = US$ 0,0008 (80% da franquia de 0,001).
        f.Claude.Respostas.Enqueue(ClaudeFalso.Resposta("end_turn", ClaudeFalso.Texto("ok 1")));
        (await _http.PostAsJsonAsync($"/api/conversas/{conv!.Id}/mensagens", new { texto = "um" })).EnsureSuccessStatusCode();
        var uso = await _http.GetFromJsonAsync<UsoIaDto>("/api/ia/uso", Json);
        Assert.Equal(80, uso!.Percentual);
        Assert.Equal("aviso", uso.Nivel);

        // A segunda ainda começa abaixo do limite e termina acima.
        f.Claude.Respostas.Enqueue(ClaudeFalso.Resposta("end_turn", ClaudeFalso.Texto("ok 2")));
        (await _http.PostAsJsonAsync($"/api/conversas/{conv.Id}/mensagens", new { texto = "dois" })).EnsureSuccessStatusCode();
        uso = await _http.GetFromJsonAsync<UsoIaDto>("/api/ia/uso", Json);
        Assert.Equal(100, uso!.Percentual);
        Assert.Equal("esgotado", uso.Nivel);

        // Esgotada: recusa antes de chamar o Claude.
        var pedidos = f.Claude.Pedidos.Count;
        var r = await _http.PostAsJsonAsync($"/api/conversas/{conv.Id}/mensagens", new { texto = "três" });
        Assert.Equal(HttpStatusCode.PaymentRequired, r.StatusCode);
        Assert.Equal(pedidos, f.Claude.Pedidos.Count);

        // Pacote adicional (só administrador) soma mais uma franquia.
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _http.PostAsJsonAsync("/api/ia/pacotes", new { confirmo = false })).StatusCode);
        (await _http.PostAsJsonAsync("/api/ia/pacotes", new { confirmo = true })).EnsureSuccessStatusCode();
        uso = await _http.GetFromJsonAsync<UsoIaDto>("/api/ia/uso", Json);
        Assert.Equal(80, uso!.Percentual);
        Assert.Equal(1, uso.PacotesNoMes);

        f.Claude.Respostas.Enqueue(ClaudeFalso.Resposta("end_turn", ClaudeFalso.Texto("ok 3")));
        (await _http.PostAsJsonAsync($"/api/conversas/{conv.Id}/mensagens", new { texto = "três" })).EnsureSuccessStatusCode();
    }
}

public class ResumoConversaTests(ApiFactoryResumo f) : IClassFixture<ApiFactoryResumo>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly HttpClient _http = f.CreateClient();
    private static readonly JsonSerializerOptions Bruto = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private static string Js(object o) => JsonSerializer.Serialize(o, Bruto);

    [Fact]
    public async Task Conversa_longa_vira_resumo_e_so_o_resumo_segue_para_o_modelo()
    {
        var assistente = (await _http.GetFromJsonAsync<List<AgenteDto>>("/api/agentes", Json))!.First(a => a.Nome == "Assistente do Escritório");
        var conv = await (await _http.PostAsJsonAsync("/api/conversas", new { agenteId = assistente.Id })).Content.ReadFromJsonAsync<ConversaResumo>(Json);

        // 1ª pergunta: resposta normal e, como passou do limite, um resumo feito pelo Haiku.
        f.Claude.Respostas.Enqueue(ClaudeFalso.Resposta("end_turn", ClaudeFalso.Texto("O cliente João tem 2 processos.")));
        f.Claude.Respostas.Enqueue(ClaudeFalso.Resposta("end_turn", ClaudeFalso.Texto("- Usuário perguntou dos processos do João (2).")));
        var r = await (await _http.PostAsJsonAsync($"/api/conversas/{conv!.Id}/mensagens", new { texto = "Quantos processos o João tem?" }))
            .Content.ReadFromJsonAsync<RespostaAgente>(Json);
        Assert.True(r!.ContextoResumido);
        var pedidoResumo = f.Claude.Pedidos.Last();
        Assert.Contains("claude-haiku-5-5", Js(pedidoResumo));
        Assert.Contains("Quantos processos o João tem?", Js(pedidoResumo.Messages));

        // 2ª pergunta: só uma mensagem vai, com o resumo e a última resposta na frente.
        f.Claude.Respostas.Enqueue(ClaudeFalso.Resposta("end_turn", ClaudeFalso.Texto("São 2.")));
        f.Claude.Respostas.Enqueue(ClaudeFalso.Resposta("end_turn", ClaudeFalso.Texto("- resumo 2")));
        await _http.PostAsJsonAsync($"/api/conversas/{conv.Id}/mensagens", new { texto = "E quais são?" });
        var pedido = f.Claude.Pedidos[^2];
        Assert.Single(pedido.Messages);
        var corpo = Js(pedido.Messages);
        Assert.Contains("Resumo da conversa", corpo);
        Assert.Contains("O cliente João tem 2 processos.", corpo);
        Assert.Contains("E quais são?", corpo);
        Assert.DoesNotContain("Quantos processos o João tem?", corpo);

        // A tela continua mostrando a conversa inteira, com a marca de "resumida".
        var detalhe = await _http.GetFromJsonAsync<ConversaDetalhe>($"/api/conversas/{conv.Id}", Json);
        Assert.True(detalhe!.Resumida);
        Assert.Equal(4, detalhe.Mensagens.Count);

        // Assistente é Sonnet: vai com fallback; o resumo (Haiku) não, e o uso dos dois entra na conta.
        Assert.Contains("\"fallbacks\"", Js(pedido));
        Assert.DoesNotContain("\"fallbacks\"", Js(f.Claude.Pedidos[^1]));
        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(2, await db.UsosIa.CountAsync(u => u.ConversaId == conv.Id && u.Tipo == "resumo"));
    }

    [Fact]
    public async Task Agente_so_recebe_as_ferramentas_liberadas()
    {
        var mensagens = (await _http.GetFromJsonAsync<List<AgenteDto>>("/api/agentes", Json))!.First(a => a.Nome == "Mensagens para Clientes");
        Assert.Equal("claude-haiku-5-5", mensagens.Modelo);
        var conv = await (await _http.PostAsJsonAsync("/api/conversas", new { agenteId = mensagens.Id })).Content.ReadFromJsonAsync<ConversaResumo>(Json);

        // Pede uma ferramenta que não é dele: recebe erro em vez de executar.
        f.Claude.Respostas.Enqueue(ClaudeFalso.Resposta("tool_use", ClaudeFalso.Ferramenta("tu_x", "salvar_minuta", new { processo_id = 1, titulo = "x", conteudo = "y" })));
        f.Claude.Respostas.Enqueue(ClaudeFalso.Resposta("end_turn", ClaudeFalso.Texto("Não consigo salvar.")));
        f.Claude.Respostas.Enqueue(ClaudeFalso.Resposta("end_turn", ClaudeFalso.Texto("- resumo")));
        await _http.PostAsJsonAsync($"/api/conversas/{conv!.Id}/mensagens", new { texto = "Salve uma minuta" });

        var pedido = Js(f.Claude.Pedidos[^2]);
        Assert.Contains("não está liberada", pedido);
        Assert.DoesNotContain("\"name\":\"salvar_minuta\",\"description\"", Js(f.Claude.Pedidos[^3].Tools));
    }
}

public class AgentesPadraoTests
{
    [Fact]
    public void Atualiza_agente_antigo_nao_editado_e_preserva_o_personalizado()
    {
        var arquivo = Path.Combine(Path.GetTempPath(), $"agentes-{Guid.NewGuid():N}.db");
        try
        {
            var opcoes = new DbContextOptionsBuilder<AppDbContext>().UseSqlite($"Data Source={arquivo};Pooling=False").Options;
            using (var db = new AppDbContext(opcoes))
            {
                db.Database.EnsureCreated();
                db.Agentes.AddRange(
                    new Agente { Nome = "Assistente do Escritório", Instrucoes = "Você é o assistente geral do escritório. Responda de forma objetiva.\nUse as ferramentas...", Esforco = "low" },
                    new Agente { Nome = "Redator de Peças", Instrucoes = "Instruções que o escritório escreveu.", Esforco = "high" });
                db.SaveChanges();
            }
            using (var db = new AppDbContext(opcoes))
            {
                AgentesPadrao.Sincronizar(db);
                db.SaveChanges();
            }
            using (var db = new AppDbContext(opcoes))
            {
                var assistente = db.Agentes.Single(a => a.Chave == "assistente");
                Assert.Equal("claude-sonnet-5-5", assistente.Modelo);
                Assert.Contains("Você atende a equipe no dia a dia", assistente.Instrucoes);
                Assert.False(assistente.Personalizado);

                var redator = db.Agentes.Single(a => a.Chave == "redator");
                Assert.Equal("Instruções que o escritório escreveu.", redator.Instrucoes);
                Assert.True(redator.Personalizado);

                // Os novos agentes entram e nada duplica.
                Assert.Equal(AgentesPadrao.Todos.Count(), db.Agentes.Count());
                Assert.Single(db.Agentes, a => a.Chave == "triagem");

                // Rodar de novo não muda nada.
                AgentesPadrao.Sincronizar(db);
                db.SaveChanges();
                Assert.Equal(AgentesPadrao.Todos.Count(), db.Agentes.Count());
            }
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            File.Delete(arquivo);
        }
    }
}
