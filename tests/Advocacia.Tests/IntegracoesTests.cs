using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Advocacia.Api.Contracts;
using Advocacia.Api.Data;
using Advocacia.Api.Domain;
using Advocacia.Api.Services.DataJud;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Advocacia.Tests;

public class IntegracoesTests(ApiFactory f) : IClassFixture<ApiFactory>
{
    private readonly HttpClient _http = f.CreateClient();
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private async Task<T> Enviar<T>(HttpMethod metodo, string url, object? corpo = null)
    {
        var r = await _http.SendAsync(new HttpRequestMessage(metodo, url) { Content = corpo is null ? null : JsonContent.Create(corpo, options: Json) });
        Assert.True(r.IsSuccessStatusCode, $"{url}: {(int)r.StatusCode} {await r.Content.ReadAsStringAsync()}");
        return r.StatusCode == System.Net.HttpStatusCode.NoContent ? default! : (await r.Content.ReadFromJsonAsync<T>(Json))!;
    }

    private Task<T> Get<T>(string url) => _http.GetFromJsonAsync<T>(url, Json)!;

    [Theory]
    [InlineData("5001234-12.2026.4.04.7100", "trf4")]
    [InlineData("0001234-56.2024.8.21.0001", "tjrs")]
    [InlineData("0001234-56.2024.8.26.0100", "tjsp")]
    [InlineData("0001234-56.2024.8.07.0001", "tjdft")]
    [InlineData("0020123-45.2024.5.04.0001", "trt4")]
    [InlineData("0000123-45.2024.5.00.0000", "tst")]
    [InlineData("0600123-45.2024.6.26.0001", "tre-sp")]
    [InlineData("0000832-35.2018.4.01.3202", "trf1")]
    [InlineData("123", null)]
    [InlineData("0001234-56.2024.1.00.0000", null)]
    public void Tribunal_vem_do_numero_cnj(string numero, string? alias) =>
        Assert.Equal(alias, TribunaisDataJud.Alias(numero));

    [Fact]
    public void Le_a_resposta_do_datajud()
    {
        using var json = JsonDocument.Parse("""
            {"hits":{"total":{"value":1},"hits":[{"_source":{
              "numeroProcesso":"00008323520184013202","grau":"JE",
              "classe":{"codigo":436,"nome":"Procedimento do Juizado Especial Cível"},
              "orgaoJulgador":{"codigo":16403,"nome":"JEF Adj - Tefé"},
              "movimentos":[
                {"complementosTabelados":[{"codigo":2,"valor":1,"nome":"competência exclusiva","descricao":"tipo_de_distribuicao_redistribuicao"}],
                 "codigo":26,"nome":"Distribuição","dataHora":"2018-10-30T14:06:24.000Z"},
                {"codigo":14732,"nome":"Conversão de Autos Físicos em Eletrônicos","dataHora":"2020-08-05T01:15:18.000Z"}]}}]}}
            """);
        var p = Assert.Single(DataJudClient.Ler(json.RootElement));
        Assert.Equal("JE", p.Grau);
        Assert.Equal("Procedimento do Juizado Especial Cível", p.Classe);
        Assert.Equal("JEF Adj - Tefé", p.OrgaoJulgador);
        Assert.Equal(2, p.Movimentos.Count);
        Assert.Equal("competência exclusiva", p.Movimentos[0].Complemento);
        Assert.Equal(new DateTime(2018, 10, 30, 14, 6, 24, DateTimeKind.Utc), p.Movimentos[0].DataHora);
    }

    [Fact]
    public async Task Andamentos_novos_aparecem_e_somem_depois_de_vistos()
    {
        var c = await Enviar<ClienteDetalhe>(HttpMethod.Post, "/api/clientes", new { nome = "Cliente Andamentos" });
        var p = await Enviar<ProcessoDetalhe>(HttpMethod.Post, "/api/processos",
            new { clienteId = c.Id, titulo = "Aposentadoria", numero = "5001234-12.2026.4.04.7100" });

        var d1 = new DateTime(2026, 11, 1, 13, 0, 0, DateTimeKind.Utc);
        f.DataJud.Resposta = [new("G1", "Procedimento Comum Cível", "1ª Vara Federal de Porto Alegre",
            [new(26, "Distribuição", d1, null), new(11010, "Mero expediente", d1.AddDays(3), null)])];

        // Primeira consulta: o histórico entra como já visto.
        var r1 = await Enviar<ResultadoConsultaDto>(HttpMethod.Post, $"/api/processos/{p.Id}/andamentos/atualizar");
        Assert.Null(r1.Erro);
        Assert.Equal(0, r1.Novas);
        Assert.Equal(2, r1.Andamentos.Total);
        Assert.Equal("TRF4", r1.Andamentos.TribunalDataJud);
        Assert.Equal("1ª Vara Federal de Porto Alegre", r1.Andamentos.OrgaoJulgador);
        Assert.Equal("Mero expediente", r1.Andamentos.Itens[0].Nome); // mais recente primeiro
        Assert.Empty(await Get<List<ProcessoComNovidade>>("/api/andamentos/novos"));

        // Chega um andamento novo; os antigos não duplicam.
        f.DataJud.Resposta[0].Movimentos.Add(new(193, "Juntada de Petição", d1.AddDays(10), null));
        var r2 = await Enviar<ResultadoConsultaDto>(HttpMethod.Post, $"/api/processos/{p.Id}/andamentos/atualizar");
        Assert.Equal(1, r2.Novas);
        Assert.Equal(3, r2.Andamentos.Total);
        Assert.True(r2.Andamentos.Itens[0].Nova);

        var novos = Assert.Single(await Get<List<ProcessoComNovidade>>("/api/andamentos/novos"));
        Assert.Equal(p.Id, novos.ProcessoId);
        Assert.Equal("Juntada de Petição", novos.UltimaNome);

        await Enviar<object>(HttpMethod.Post, $"/api/processos/{p.Id}/andamentos/lidas");
        Assert.Empty(await Get<List<ProcessoComNovidade>>("/api/andamentos/novos"));

        var processo = await Get<ProcessoDetalhe>($"/api/processos/{p.Id}");
        Assert.Equal("TRF4", processo.Tribunal); // preenchido porque estava vazio

        // Erro do DataJud fica registrado e não apaga nada.
        f.DataJud.Erro = "O DataJud recusou a chave.";
        var r3 = await Enviar<ResultadoConsultaDto>(HttpMethod.Post, $"/api/processos/{p.Id}/andamentos/atualizar");
        f.DataJud.Erro = null;
        Assert.Equal("O DataJud recusou a chave.", r3.Erro);
        Assert.Equal(3, r3.Andamentos.Total);
    }

    [Fact]
    public async Task Compromissos_vao_para_o_google_agenda_e_pendencias_sao_reenviadas()
    {
        f.Google.Configurado = true;
        try
        {
            var c = await Enviar<CompromissoDto>(HttpMethod.Post, "/api/agenda",
                new { titulo = "Perícia INSS", tipo = "Pericia", inicio = "2026-12-20T10:00:00", local = "APS Centro" });
            Assert.True(c.NoGoogle);
            var (id, evento) = Assert.Single(f.Google.Eventos);
            Assert.Equal("Perícia INSS", evento.Titulo);

            // Google fora do ar: salva aqui mesmo assim e fica pendente.
            f.Google.Fora = true;
            var alterado = await Enviar<CompromissoDto>(HttpMethod.Put, $"/api/agenda/{c.Id}",
                new { titulo = "Perícia INSS (remarcada)", tipo = "Pericia", inicio = "2026-12-21T09:00:00" });
            Assert.False(alterado.NoGoogle);
            Assert.Equal("Google fora do ar", alterado.GoogleErro);
            Assert.Equal("Perícia INSS", f.Google.Eventos[id].Titulo);

            var situacao = await Get<IntegracoesDto>("/api/integracoes");
            Assert.True(situacao.GoogleAgenda.Configurado);
            Assert.Equal(1, situacao.GoogleAgenda.Pendentes);

            // Google volta: "enviar todos" atualiza o mesmo evento.
            f.Google.Fora = false;
            var envio = await Enviar<TesteGoogleDto>(HttpMethod.Post, "/api/integracoes/google-agenda/enviar-todos");
            Assert.Equal("Escritório", envio.NomeAgenda);
            Assert.Equal("Perícia INSS (remarcada)", f.Google.Eventos[id].Titulo);
            Assert.Equal(new DateTime(2026, 12, 21, 9, 0, 0), f.Google.Eventos[id].Inicio);

            // Exclusão com o Google fora fica guardada e é feita depois.
            f.Google.Fora = true;
            await Enviar<object>(HttpMethod.Delete, $"/api/agenda/{c.Id}");
            Assert.True(f.Google.Eventos.ContainsKey(id));
            f.Google.Fora = false;
            await Enviar<TesteGoogleDto>(HttpMethod.Post, "/api/integracoes/google-agenda/enviar-todos");
            Assert.False(f.Google.Eventos.ContainsKey(id));
            Assert.Equal(0, (await Get<IntegracoesDto>("/api/integracoes")).GoogleAgenda.Pendentes);
        }
        finally
        {
            f.Google.Configurado = false;
            f.Google.Fora = false;
        }
    }

    [Fact]
    public async Task O_que_foi_feito_direto_no_google_agenda_aparece_no_sistema()
    {
        f.Google.Configurado = true;
        var dia = DateTime.UtcNow.AddHours(-3).Date.AddDays(5);
        var d = dia.ToString("yyyy-MM-dd");
        try
        {
            // Compromisso criado aqui (com cliente e título que já começa com o tipo).
            var cliente = await Enviar<ClienteDetalhe>(HttpMethod.Post, "/api/clientes", new { nome = "TESTE QA Google Volta" });
            var daqui = await Enviar<CompromissoDto>(HttpMethod.Post, "/api/agenda",
                new { titulo = "Audiência: instrução", tipo = "Audiencia", inicio = $"{d}T14:00:00", clienteId = cliente.Id, observacoes = "Levar testemunhas" });
            var prazo = await Enviar<CompromissoDto>(HttpMethod.Post, "/api/agenda",
                new { titulo = "TESTE QA prazo", tipo = "Prazo", inicio = $"{d}T00:00:00" });
            var idDaqui = f.Google.Eventos.Single(e => e.Value.Titulo == "Audiência: instrução").Key;
            var idPrazo = f.Google.Eventos.Single(e => e.Value.Titulo == "TESTE QA prazo").Key;

            // Nada mudou no Google: nada muda aqui (sem ida e volta infinita).
            var nada = await Enviar<TesteGoogleDto>(HttpMethod.Post, "/api/integracoes/google-agenda/enviar-todos");
            Assert.Equal(0, nada.Recebidos);
            Assert.Equal(0, await Enviar<int>(HttpMethod.Post, "/api/agenda/sincronizar"));

            // Alguém marca um evento direto no Google e outro de dia inteiro.
            var novo = f.Google.CriarNoGoogle("TESTE QA reunião marcada no celular", $"{d}T10:30:00-03:00", "Trazer RG");
            f.Google.CriarNoGoogle("TESTE QA dia inteiro", $"{d}T00:00:00-03:00", diaInteiro: true);
            // E muda a hora e o local do compromisso daqui, e muda a data do prazo.
            f.Google.NoGoogle[idDaqui].Start.DateTimeRaw = $"{d}T16:00:00-03:00";
            f.Google.NoGoogle[idDaqui].Location = "Fórum de Pato Branco";
            f.Google.NoGoogle[idPrazo].Start.Date = dia.AddDays(1).ToString("yyyy-MM-dd");

            var r = await Enviar<TesteGoogleDto>(HttpMethod.Post, "/api/integracoes/google-agenda/enviar-todos");
            Assert.Equal(4, r.Recebidos);

            var semana = await Get<List<CompromissoDto>>($"/api/agenda?de={d}&ate={dia.AddDays(1):yyyy-MM-dd}");
            var importado = Assert.Single(semana, c => c.Titulo == "TESTE QA reunião marcada no celular");
            Assert.Equal(dia.AddHours(10.5), importado.Inicio);
            Assert.Equal(TipoCompromisso.Outro, importado.Tipo);
            Assert.Equal("Trazer RG", importado.Observacoes);
            Assert.True(importado.NoGoogle);
            Assert.Equal(dia, Assert.Single(semana, c => c.Titulo == "TESTE QA dia inteiro").Inicio);

            var alterado = Assert.Single(semana, c => c.Id == daqui.Id);
            Assert.Equal("Audiência: instrução", alterado.Titulo); // título não foi mexido
            Assert.Equal(dia.AddHours(16), alterado.Inicio);
            Assert.Equal("Fórum de Pato Branco", alterado.Local);
            Assert.Equal("Levar testemunhas", alterado.Observacoes);
            Assert.Equal(dia.AddDays(1), Assert.Single(semana, c => c.Id == prazo.Id).Inicio);

            // Rodar de novo não duplica.
            Assert.Equal(0, (await Enviar<TesteGoogleDto>(HttpMethod.Post, "/api/integracoes/google-agenda/enviar-todos")).Recebidos);

            // Editar aqui o importado manda para o mesmo evento do Google.
            await Enviar<CompromissoDto>(HttpMethod.Put, $"/api/agenda/{importado.Id}",
                new { titulo = "TESTE QA reunião marcada no celular", tipo = "Reuniao", inicio = $"{d}T11:00:00", clienteId = cliente.Id });
            Assert.Equal("Reunião: TESTE QA reunião marcada no celular · TESTE QA Google Volta", f.Google.NoGoogle[novo].Summary);
            Assert.Equal(0, (await Enviar<TesteGoogleDto>(HttpMethod.Post, "/api/integracoes/google-agenda/enviar-todos")).Recebidos);

            // Apagado no Google: o que nasceu lá sai daqui; o que nasceu aqui é recriado (prazo não some).
            f.Google.NoGoogle[novo].Status = "cancelled";
            f.Google.NoGoogle.Remove(idPrazo);
            await Enviar<TesteGoogleDto>(HttpMethod.Post, "/api/integracoes/google-agenda/enviar-todos");
            var depois = await Get<List<CompromissoDto>>($"/api/agenda?de={d}&ate={dia.AddDays(1):yyyy-MM-dd}");
            Assert.DoesNotContain(depois, c => c.Id == importado.Id);
            var recriado = Assert.Single(depois, c => c.Id == prazo.Id);
            await Enviar<TesteGoogleDto>(HttpMethod.Post, "/api/integracoes/google-agenda/enviar-todos");
            Assert.Contains(f.Google.NoGoogle.Values, e => e.Summary == "Prazo: TESTE QA prazo" && e.Status != "cancelled");

            // Excluído aqui: não volta do Google.
            foreach (var c in await Get<List<CompromissoDto>>($"/api/agenda?de={d}&ate={dia.AddDays(1):yyyy-MM-dd}"))
                await Enviar<object>(HttpMethod.Delete, $"/api/agenda/{c.Id}");
            Assert.Equal(0, (await Enviar<TesteGoogleDto>(HttpMethod.Post, "/api/integracoes/google-agenda/enviar-todos")).Recebidos);
            Assert.Empty(await Get<List<CompromissoDto>>($"/api/agenda?de={d}&ate={dia.AddDays(1):yyyy-MM-dd}"));
            await Enviar<object>(HttpMethod.Delete, $"/api/clientes/{cliente.Id}");
        }
        finally
        {
            f.Google.Configurado = false;
            f.Google.NoGoogle.Clear();
            f.Google.Eventos.Clear();
        }
    }

    [Fact]
    public void Leitura_do_google_desfaz_o_que_o_sistema_acrescenta()
    {
        var e = new Api.Services.GoogleAgenda.EventoAgenda("instrução", TipoCompromisso.Audiencia, new DateTime(2026, 12, 18, 14, 0, 0), "Fórum", "Levar\ntestemunhas", "Maria", "Ana");
        var ev = Api.Services.GoogleAgenda.GoogleAgenda.Montar(e, 60);
        Assert.Equal("instrução", Api.Services.GoogleAgenda.GoogleAgenda.TituloLimpo(ev.Summary, e.Tipo, "Maria"));
        Assert.Equal("Levar\ntestemunhas", Api.Services.GoogleAgenda.GoogleAgenda.ObservacoesLimpas(ev.Description));
        // Descrição escrita no app do Google vem em HTML.
        Assert.Equal("linha 1\nlinha 2 & 3", Api.Services.GoogleAgenda.GoogleAgenda.ObservacoesLimpas("linha 1<br>linha 2 &amp; 3"));
        Assert.Null(Api.Services.GoogleAgenda.GoogleAgenda.ObservacoesLimpas("  "));

        var meiaNoite = Api.Services.GoogleAgenda.GoogleAgenda.Montar(e with { Tipo = TipoCompromisso.Reuniao, Inicio = new DateTime(2026, 12, 18) }, 60);
        Assert.Equal("2026-12-18", meiaNoite.Start.Date);
    }

    [Fact]
    public void Prazo_vira_evento_de_dia_inteiro_e_titulo_leva_tipo_e_cliente()
    {
        var prazo = Api.Services.GoogleAgenda.GoogleAgenda.Montar(
            new("Contestação", TipoCompromisso.Prazo, new DateTime(2026, 12, 18, 0, 0, 0), null, null, "Maria Silva", null), 60);
        Assert.Equal("2026-12-18", prazo.Start.Date);
        Assert.Equal("2026-12-19", prazo.End.Date);
        Assert.Equal("Prazo: Contestação · Maria Silva", prazo.Summary);

        var reuniao = Api.Services.GoogleAgenda.GoogleAgenda.Montar(
            new("Reunião inicial", TipoCompromisso.Reuniao, new DateTime(2026, 12, 18, 14, 30, 0), "Escritório", "Levar CNIS", null, "Ana"), 60);
        Assert.Equal("Reunião inicial", reuniao.Summary);
        Assert.Equal("2026-12-18T14:30:00", reuniao.Start.DateTimeRaw);
        Assert.Equal("2026-12-18T15:30:00", reuniao.End.DateTimeRaw);
        Assert.Equal("America/Sao_Paulo", reuniao.Start.TimeZone);
        Assert.Contains("Responsável: Ana", reuniao.Description);
    }

    [Fact]
    public void Banco_antigo_ganha_tabelas_e_colunas_novas_sem_perder_dados()
    {
        var arquivo = Path.Combine(Path.GetTempPath(), $"advocacia-atualizacao-{Guid.NewGuid():N}.db");
        try
        {
            var opcoes = new DbContextOptionsBuilder<AppDbContext>().UseSqlite($"Data Source={arquivo};Pooling=False").Options;
            using (var db = new AppDbContext(opcoes))
            {
                db.Database.EnsureCreated();
                var cliente = new Cliente { Nome = "Cliente Antigo", NomeBusca = "cliente antigo", CriadoEm = DateTime.UtcNow };
                db.Clientes.Add(cliente);
                db.SaveChanges();
                db.Processos.Add(new Processo { ClienteId = cliente.Id, Titulo = "Processo antigo", CriadoEm = DateTime.UtcNow });
                db.SaveChanges();
                // Simula o banco da versão anterior.
                db.Database.ExecuteSqlRaw("DROP TABLE Movimentacoes");
                db.Database.ExecuteSqlRaw("ALTER TABLE Processos DROP COLUMN DataJudErro");
                db.Database.ExecuteSqlRaw("DROP INDEX IX_Compromissos_GoogleSincronizado");
                db.Database.ExecuteSqlRaw("ALTER TABLE Compromissos DROP COLUMN GoogleSincronizado");
            }

            using (var db = new AppDbContext(opcoes))
            {
                AtualizacaoBanco.Aplicar(db, NullLogger.Instance);
                Assert.Equal("Processo antigo", db.Processos.Single().Titulo);
                Assert.Empty(db.Movimentacoes.ToList());
                Assert.Empty(db.Compromissos.ToList());
                // Rodar de novo não faz nada.
                AtualizacaoBanco.Aplicar(db, NullLogger.Instance);
            }
        }
        finally
        {
            File.Delete(arquivo);
        }
    }
}
