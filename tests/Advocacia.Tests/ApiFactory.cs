using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Advocacia.Api.Services.Claude;
using Advocacia.Api.Services.DataJud;
using Advocacia.Api.Services.GoogleAgenda;
using Anthropic.Models.Beta.Messages;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Advocacia.Tests;

/// <summary>Sobe a API com banco SQLite temporário e um Claude falso.</summary>
public class ApiFactory : WebApplicationFactory<Program>
{
    public string Pasta => _pasta;
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "advocacia-testes-" + Guid.NewGuid().ToString("N"));
    public ClaudeFalso Claude { get; } = new();
    public DataJudFalso DataJud { get; } = new();
    public GoogleAgendaFalsa Google { get; } = new();

    /// <summary>Administrador criado no primeiro acesso; os clientes HTTP já saem logados com ele.</summary>
    public const string EmailAdmin = "admin.qa@teste.local";
    public const string SenhaAdmin = "TesteQA2026senha";
    /// <summary>Franquia mensal de IA usada nos testes (0 = sem limite).</summary>
    public decimal FranquiaUsd { get; set; } = 0;
    public int LimiteContexto { get; set; } = 60000;

    /// <summary>Cliente HTTP sem login.</summary>
    public HttpClient ClienteAnonimo() { _semLogin = true; try { return CreateClient(); } finally { _semLogin = false; } }
    [ThreadStatic] private static bool _semLogin;

    /// <summary>Cliente logado com o e-mail e a senha dados.</summary>
    public async Task<HttpClient> ClienteComo(string email, string senha)
    {
        var http = ClienteAnonimo();
        var r = await http.PostAsJsonAsync("/api/auth/entrar", new { email, senha });
        r.EnsureSuccessStatusCode();
        return http;
    }

    private string? _cookieAdmin;
    private readonly object _trava = new();

    /// <summary>Todo cliente criado com CreateClient() já vai com a sessão do administrador.</summary>
    protected override void ConfigureClient(HttpClient client)
    {
        base.ConfigureClient(client);
        if (_semLogin) return;
        lock (_trava) _cookieAdmin ??= EntrarComoAdmin();
        client.DefaultRequestHeaders.Add("Cookie", _cookieAdmin);
    }

    private string EntrarComoAdmin()
    {
        var http = ClienteAnonimo();
        var r = http.PostAsJsonAsync("/api/auth/primeiro-acesso", new { nome = "TESTE QA Admin", email = EmailAdmin, senha = SenhaAdmin })
            .GetAwaiter().GetResult();
        if (r.StatusCode == HttpStatusCode.UnprocessableEntity)
            r = http.PostAsJsonAsync("/api/auth/entrar", new { email = EmailAdmin, senha = SenhaAdmin }).GetAwaiter().GetResult();
        r.EnsureSuccessStatusCode();
        var setCookie = r.Headers.GetValues("Set-Cookie").First(c => c.StartsWith("advocacia.sessao="));
        return setCookie.Split(';')[0];
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        Directory.CreateDirectory(_pasta);
        builder.UseSetting("ConnectionStrings:Default", $"Data Source={Path.Combine(_pasta, "teste.db")};Pooling=False");
        builder.UseSetting("Armazenamento:Pasta", Path.Combine(_pasta, "arquivos"));
        builder.UseSetting("Seguranca:PastaChaves", Path.Combine(_pasta, "chaves"));
        builder.UseSetting("Escritorio:Pasta", _pasta);
        builder.UseSetting("Seguranca:TentativasLoginPorMinuto", "100000");
        builder.UseSetting("PlanoIa:FranquiaMensalUsd", FranquiaUsd.ToString(System.Globalization.CultureInfo.InvariantCulture));
        builder.UseSetting("Claude:LimiteContextoTokens", LimiteContexto.ToString());
        builder.ConfigureServices(s =>
        {
            s.RemoveAll<IClaudeGateway>();
            s.AddSingleton<IClaudeGateway>(Claude);
            s.RemoveAll<IDataJudClient>();
            s.AddSingleton<IDataJudClient>(DataJud);
            s.RemoveAll<IGoogleAgenda>();
            s.AddSingleton<IGoogleAgenda>(Google);
            s.RemoveAll<IHostedService>(); // sem rotinas em segundo plano nos testes
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        try { Directory.Delete(_pasta, true); } catch (IOException) { }
    }
}

/// <summary>Devolve respostas roteirizadas e guarda o que foi pedido.</summary>
public class ClaudeFalso : IClaudeGateway
{
    public bool Configurado { get; set; } = true;
    public Queue<string> Respostas { get; } = new();
    public List<MessageCreateParams> Pedidos { get; } = [];
    public int ArquivosEnviados { get; private set; }

    public Task<BetaMessage> CriarMensagemAsync(MessageCreateParams parametros, CancellationToken ct)
    {
        Pedidos.Add(parametros);
        return Task.FromResult(JsonSerializer.Deserialize<BetaMessage>(Respostas.Dequeue())!);
    }

    public Task<string> EnviarArquivoAsync(Stream conteudo, string nome, string contentType, CancellationToken ct)
    {
        ArquivosEnviados++;
        return Task.FromResult($"file_teste_{ArquivosEnviados}");
    }

    public static string Resposta(string stopReason, params object[] blocos) => JsonSerializer.Serialize(new
    {
        id = "msg_" + Guid.NewGuid().ToString("N"),
        type = "message",
        role = "assistant",
        model = "claude-opus-5-5",
        content = blocos,
        stop_reason = stopReason,
        stop_sequence = (string?)null,
        usage = new { input_tokens = 100, output_tokens = 20, cache_creation_input_tokens = 0, cache_read_input_tokens = 0 },
    });

    public static object Texto(string t) => new { type = "text", text = t };
    public static object Ferramenta(string id, string nome, object entrada) => new { type = "tool_use", id, name = nome, input = entrada };
}

/// <summary>DataJud com respostas definidas pelo teste.</summary>
public class DataJudFalso : IDataJudClient
{
    public List<ProcessoDataJud> Resposta { get; set; } = [];
    public string? Erro { get; set; }
    public List<string> Consultas { get; } = [];

    public Task<List<ProcessoDataJud>> BuscarAsync(string numeroCnj, CancellationToken ct)
    {
        Consultas.Add(numeroCnj);
        if (Erro is not null) throw new DataJudException(Erro);
        return Task.FromResult(Resposta);
    }
}

/// <summary>Google Agenda em memória.</summary>
public class GoogleAgendaFalsa : IGoogleAgenda
{
    public bool Configurado { get; set; }
    public bool Fora { get; set; }
    public string? EmailContaServico => "sistema@projeto.iam.gserviceaccount.com";
    public string? CalendarioId => "escritorio@group.calendar.google.com";
    /// <summary>O que o sistema enviou.</summary>
    public Dictionary<string, EventoAgenda> Eventos { get; } = [];
    /// <summary>Como os eventos estão "no Google": os testes mexem aqui para simular alguém usando o Google Agenda.</summary>
    public Dictionary<string, Google.Apis.Calendar.v3.Data.Event> NoGoogle { get; } = [];
    private int _proximo;

    public Task<string> SalvarAsync(EventoAgenda evento, string? eventoId, CancellationToken ct)
    {
        if (Fora) throw new GoogleAgendaException("Google fora do ar");
        var id = eventoId is not null && NoGoogle.ContainsKey(eventoId) ? eventoId : $"evt{++_proximo}";
        Eventos[id] = evento;
        var ev = GoogleAgenda.Montar(evento, 60);
        ev.Id = id;
        ev.Status = "confirmed";
        // O Google devolve o horário com o fuso de Brasília.
        if (ev.Start.DateTimeRaw is not null) ev.Start.DateTimeRaw += "-03:00";
        if (ev.End.DateTimeRaw is not null) ev.End.DateTimeRaw += "-03:00";
        NoGoogle[id] = ev;
        return Task.FromResult(id);
    }

    public Task ExcluirAsync(string eventoId, CancellationToken ct)
    {
        if (Fora) throw new GoogleAgendaException("Google fora do ar");
        Eventos.Remove(eventoId);
        NoGoogle.Remove(eventoId);
        return Task.CompletedTask;
    }

    public Task<string> TestarAsync(CancellationToken ct) =>
        Fora ? throw new GoogleAgendaException("Google fora do ar") : Task.FromResult("Escritório");

    public Task<List<EventoGoogle>> ListarAsync(DateTime de, DateTime ate, CancellationToken ct)
    {
        if (Fora) throw new GoogleAgendaException("Google fora do ar");
        // Passa pelo mesmo formato do Google de verdade (dateTime com fuso, date para dia inteiro).
        var json = Google.Apis.Json.NewtonsoftJsonSerializer.Instance;
        return Task.FromResult(NoGoogle.Values
            .Select(e => GoogleAgenda.Ler(json.Deserialize<Google.Apis.Calendar.v3.Data.Event>(json.Serialize(e))))
            .OfType<EventoGoogle>()
            .Where(e => e.Cancelado || (e.Inicio >= de && e.Inicio < ate))
            .ToList());
    }

    /// <summary>Alguém marcou um evento direto no Google.</summary>
    public string CriarNoGoogle(string titulo, string inicioComFuso, string? descricao = null, bool diaInteiro = false)
    {
        var id = $"gg{++_proximo}";
        NoGoogle[id] = new Google.Apis.Calendar.v3.Data.Event
        {
            Id = id, Summary = titulo, Description = descricao, Status = "confirmed",
            Start = diaInteiro ? new() { Date = inicioComFuso[..10] } : new() { DateTimeRaw = inicioComFuso },
        };
        return id;
    }
}
