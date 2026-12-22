using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Advocacia.Api.Contracts;
using Advocacia.Api.Domain;

namespace Advocacia.Tests;

public class EscritorioTests(ApiFactory f) : IClassFixture<ApiFactory>
{
    private readonly HttpClient _http = f.CreateClient();

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private async Task<T> Post<T>(string url, object corpo)
    {
        var r = await _http.PostAsJsonAsync(url, corpo, Json);
        Assert.True(r.IsSuccessStatusCode, $"{url}: {(int)r.StatusCode} {await r.Content.ReadAsStringAsync()}");
        return (await r.Content.ReadFromJsonAsync<T>(Json))!;
    }

    private async Task<T> Put<T>(string url, object corpo)
    {
        var r = await _http.PutAsJsonAsync(url, corpo, Json);
        Assert.True(r.IsSuccessStatusCode, $"{url}: {(int)r.StatusCode} {await r.Content.ReadAsStringAsync()}");
        return (await r.Content.ReadFromJsonAsync<T>(Json))!;
    }

    private Task<T> Get<T>(string url) => _http.GetFromJsonAsync<T>(url, Json)!;

    [Fact]
    public async Task Cliente_novo_ja_vem_com_checklist_e_aceita_cadastro_sem_cpf()
    {
        var c = await Post<ClienteDetalhe>("/api/clientes", new { nome = "Joana Teste Checklist", whatsApp = "(51) 98888-7777" });
        Assert.Null(c.CpfCnpj);
        Assert.Equal("51988887777", c.WhatsApp);
        Assert.Equal(["RG", "CPF", "Comprovante de residência", "Procuração", "Contrato", "CNIS"], c.Checklist.Select(i => i.Nome));
        Assert.All(c.Checklist, i => Assert.False(i.Recebido));

        var rg = c.Checklist[0];
        var marcado = await Put<ItemChecklistDto>($"/api/clientes/{c.Id}/checklist/{rg.Id}", new { recebido = true });
        Assert.True(marcado.Recebido);
        Assert.NotNull(marcado.RecebidoEm);

        await Post<ItemChecklistDto>($"/api/clientes/{c.Id}/checklist", new { nome = "Laudo médico" });
        var depois = await Get<ClienteDetalhe>($"/api/clientes/{c.Id}");
        Assert.Equal(7, depois.Checklist.Count);
        Assert.Equal(1, depois.Checklist.Count(i => i.Recebido));
    }

    /// <summary>Datas de registro saem com "Z" (a tela converte para a hora daqui); a hora do compromisso sai como foi digitada.</summary>
    [Fact]
    public async Task Datas_de_registro_saem_em_utc_e_o_horario_do_compromisso_nao_muda()
    {
        var c = await Post<ClienteDetalhe>("/api/clientes", new { nome = "Horário Teste Fuso" });
        await Post<AnotacaoDto>($"/api/clientes/{c.Id}/anotacoes", new { texto = "Ligou" });
        var comp = await Post<CompromissoDto>("/api/agenda", new { titulo = "Reunião", tipo = "Reuniao", inicio = "2027-03-10T14:30", clienteId = c.Id });

        var cliente = await _http.GetFromJsonAsync<JsonElement>($"/api/clientes/{c.Id}");
        Assert.EndsWith("Z", cliente.GetProperty("criadoEm").GetString());
        Assert.EndsWith("Z", cliente.GetProperty("anotacoes")[0].GetProperty("criadaEm").GetString());
        var agenda = await _http.GetFromJsonAsync<JsonElement>($"/api/agenda/{comp.Id}");
        Assert.Equal("2027-03-10T14:30:00", agenda.GetProperty("inicio").GetString());
    }

    [Fact]
    public async Task Mensagem_pronta_lista_documentos_pendentes_e_gera_link_do_whatsapp()
    {
        var c = await Post<ClienteDetalhe>("/api/clientes", new { nome = "Carlos Mensagem Souza", whatsApp = "51977776666" });
        foreach (var i in c.Checklist.Where(i => i.Nome is not ("CNIS" or "Comprovante de residência")))
            await Put<ItemChecklistDto>($"/api/clientes/{c.Id}/checklist/{i.Id}", new { recebido = true });

        var msgs = await Get<List<MensagemPronta>>($"/api/clientes/{c.Id}/mensagens");
        var docs = msgs.First(m => m.Nome == "Solicitar documentos");
        Assert.StartsWith("Olá, Carlos!", docs.Texto);
        Assert.Contains("Comprovante de residência e CNIS", docs.Texto);
        Assert.StartsWith("https://wa.me/5551977776666?text=", docs.LinkWhatsApp);
    }

    [Fact]
    public async Task Anotacao_fica_no_cadastro_e_aparece_na_pesquisa_rapida()
    {
        var c = await Post<ClienteDetalhe>("/api/clientes", new { nome = "Raimundo Pesquisa Rápida", telefone = "(51) 3333-4444", observacoes = "Prefere ligação à tarde" });
        await Post<AnotacaoDto>($"/api/clientes/{c.Id}/anotacoes", new { texto = "Cliente ligou dizendo que fará perícia dia 12.", autor = "Ana" });

        var r = await Get<ResultadoBusca>("/api/busca?q=RAPIDA");   // sem acento e em maiúsculas
        var achado = Assert.Single(r.Clientes, x => x.Id == c.Id);
        Assert.Equal("5133334444", achado.Telefone);
        Assert.Equal("Prefere ligação à tarde", achado.Observacoes);
        Assert.Contains("perícia dia 12", achado.UltimaAnotacao);

        // Também acha pelo telefone, digitado com máscara.
        var porFone = await Get<ResultadoBusca>("/api/busca?q=3333-4444");
        Assert.Contains(porFone.Clientes, x => x.Id == c.Id);
    }

    [Fact]
    public async Task Atendimento_muda_de_status_e_vira_cliente()
    {
        var membro = await Post<MembroDto>("/api/equipe", new { nome = "Dra. Teste", ativo = true });
        var a = await Post<AtendimentoDto>("/api/atendimentos", new
        {
            nome = "Pedro Lead", telefone = "(51) 91234-5678", area = "Previdenciário", origem = "Instagram",
            observacoes = "Quer se aposentar por idade", responsavelId = membro.Id,
        });
        Assert.Equal(StatusAtendimento.Novo, a.Status);
        Assert.Equal("Dra. Teste", a.ResponsavelNome);

        var movido = await Put<AtendimentoDto>($"/api/atendimentos/{a.Id}/status", new { status = "PropostaEnviada" });
        Assert.Equal(StatusAtendimento.PropostaEnviada, movido.Status);

        var cliente = await Post<ClienteResumo>($"/api/atendimentos/{a.Id}/converter", new { });
        Assert.Equal("Pedro Lead", cliente.Nome);
        Assert.Equal(6, cliente.DocumentosPendentes);

        var depois = await Get<AtendimentoDto>($"/api/atendimentos/{a.Id}");
        Assert.Equal(StatusAtendimento.ClienteFechado, depois.Status);
        Assert.Equal(cliente.Id, depois.ClienteId);

        var detalhe = await Get<ClienteDetalhe>($"/api/clientes/{cliente.Id}");
        Assert.Contains(detalhe.Anotacoes, n => n.Texto.Contains("aposentar por idade"));

        var denovo = await _http.PostAsync($"/api/atendimentos/{a.Id}/converter", null);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, denovo.StatusCode);
    }

    [Fact]
    public async Task Agenda_lista_por_periodo_e_aparece_no_inicio()
    {
        var hoje = DateTime.UtcNow.AddHours(-3).Date;
        var c = await Post<ClienteDetalhe>("/api/clientes", new { nome = "Lúcia Agenda" });
        var audiencia = await Post<CompromissoDto>("/api/agenda", new
        {
            titulo = "Audiência de instrução", tipo = "Audiencia", inicio = hoje.AddHours(23).AddMinutes(30).ToString("s"), clienteId = c.Id,
        });
        await Post<CompromissoDto>("/api/agenda", new { titulo = "Perícia INSS", tipo = "Pericia", inicio = hoje.AddDays(3).AddHours(9).ToString("s") });

        var semana = await Get<List<CompromissoDto>>($"/api/agenda?de={hoje:yyyy-MM-dd}&ate={hoje.AddDays(6):yyyy-MM-dd}");
        Assert.Contains(semana, x => x.Titulo == "Audiência de instrução" && x.ClienteNome == "Lúcia Agenda");
        Assert.Contains(semana, x => x.Titulo == "Perícia INSS");

        var inicio = await Get<PainelInicio>("/api/inicio");
        Assert.Contains(inicio.CompromissosHoje, x => x.Id == audiencia.Id);
        Assert.Contains(inicio.ProximosCompromissos, x => x.Titulo == "Perícia INSS");

        var msgs = await Get<List<MensagemPronta>>($"/api/clientes/{c.Id}/mensagens");
        Assert.Contains("às 23:30", msgs.First(m => m.Nome == "Confirmar reunião").Texto);
    }

    [Fact]
    public async Task Tarefas_se_movem_entre_colunas_e_mantem_a_ordem()
    {
        var t1 = await Post<TarefaDto>("/api/tarefas", new { titulo = "Ligar para João", coluna = "Hoje" });
        var t2 = await Post<TarefaDto>("/api/tarefas", new { titulo = "Protocolar ação", coluna = "Hoje" });
        var t3 = await Post<TarefaDto>("/api/tarefas", new { titulo = "Revisar inicial", coluna = "EstaSemana" });

        // Revisar inicial vai para o topo de Hoje.
        var quadro = await Put<List<TarefaDto>>($"/api/tarefas/{t3.Id}/mover", new { coluna = "Hoje", posicao = 0 });
        var hoje = quadro.Where(t => t.Coluna == ColunaTarefa.Hoje).OrderBy(t => t.Ordem).Select(t => t.Id).ToList();
        Assert.Equal(t3.Id, hoje[0]);
        Assert.True(hoje.IndexOf(t1.Id) < hoje.IndexOf(t2.Id));

        // Concluir marca a data.
        quadro = await Put<List<TarefaDto>>($"/api/tarefas/{t1.Id}/mover", new { coluna = "Feito", posicao = 0 });
        Assert.NotNull(quadro.Single(t => t.Id == t1.Id).ConcluidaEm);
    }
}
