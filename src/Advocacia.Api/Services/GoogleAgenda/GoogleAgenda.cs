using System.Text.Json;
using Advocacia.Api.Domain;
using Google;
using Google.Apis.Auth.OAuth2;
using Google.Apis.Auth.OAuth2.Responses;
using Google.Apis.Calendar.v3;
using Google.Apis.Calendar.v3.Data;
using Google.Apis.Services;
using Microsoft.Extensions.Options;

namespace Advocacia.Api.Services.GoogleAgenda;

public class GoogleAgendaOptions
{
    public const string Secao = "GoogleAgenda";

    /// <summary>Caminho do arquivo JSON da conta de serviço do Google Cloud (fora da pasta do projeto).</summary>
    public string? ArquivoCredenciais { get; set; }
    /// <summary>Id da agenda do escritório (Configurações da agenda › Integrar agenda › ID da agenda).</summary>
    public string? CalendarioId { get; set; }
    /// <summary>Duração usada no Google para compromissos com hora (o sistema guarda só o início).</summary>
    public int DuracaoMinutos { get; set; } = 60;
}

/// <summary>Dados do evento, já com os nomes de cliente e responsável.</summary>
public record EventoAgenda(
    string Titulo, TipoCompromisso Tipo, DateTime Inicio, string? Local, string? Observacoes,
    string? ClienteNome, string? ResponsavelNome);

/// <summary>Evento como está no Google. Inicio no horário de Brasília; dia inteiro = meia-noite.</summary>
public record EventoGoogle(
    string Id, bool Cancelado, string Titulo, DateTime Inicio, bool DiaInteiro, string? Local, string? Descricao);

public interface IGoogleAgenda
{
    bool Configurado { get; }
    /// <summary>E-mail da conta de serviço: a agenda precisa ser compartilhada com ele.</summary>
    string? EmailContaServico { get; }
    string? CalendarioId { get; }
    /// <summary>Cria (eventoId nulo) ou atualiza o evento e devolve o id dele.</summary>
    Task<string> SalvarAsync(EventoAgenda evento, string? eventoId, CancellationToken ct);
    Task ExcluirAsync(string eventoId, CancellationToken ct);
    /// <summary>Confere o acesso e devolve o nome da agenda.</summary>
    Task<string> TestarAsync(CancellationToken ct);
    /// <summary>Eventos da agenda que começam entre as datas, incluindo os apagados recentemente (Cancelado).</summary>
    Task<List<EventoGoogle>> ListarAsync(DateTime de, DateTime ate, CancellationToken ct);
}

public class GoogleAgendaException(string mensagem, Exception? interna = null) : Exception(mensagem, interna);

public sealed class GoogleAgenda : IGoogleAgenda, IDisposable
{
    private const string Fuso = "America/Sao_Paulo";
    private readonly GoogleAgendaOptions _opcoes;
    private readonly Lazy<CalendarService> _servico;

    public GoogleAgenda(IOptions<GoogleAgendaOptions> opcoes)
    {
        _opcoes = opcoes.Value;
        if (!string.IsNullOrWhiteSpace(_opcoes.ArquivoCredenciais) && File.Exists(_opcoes.ArquivoCredenciais))
        {
            try
            {
                using var json = JsonDocument.Parse(File.ReadAllText(_opcoes.ArquivoCredenciais));
                EmailContaServico = json.RootElement.TryGetProperty("client_email", out var e) ? e.GetString() : null;
            }
            catch (JsonException) { /* arquivo inválido: aparece no teste de conexão */ }
        }
        _servico = new Lazy<CalendarService>(CriarServico);
    }

    public bool Configurado =>
        !string.IsNullOrWhiteSpace(_opcoes.CalendarioId) && !string.IsNullOrWhiteSpace(_opcoes.ArquivoCredenciais);

    public string? EmailContaServico { get; }
    public string? CalendarioId => _opcoes.CalendarioId;

    public async Task<string> SalvarAsync(EventoAgenda evento, string? eventoId, CancellationToken ct)
    {
        var dados = Montar(evento, _opcoes.DuracaoMinutos);
        return await Chamar(async () =>
        {
            if (eventoId is not null)
            {
                try
                {
                    return (await Servico.Events.Update(dados, _opcoes.CalendarioId, eventoId).ExecuteAsync(ct)).Id;
                }
                catch (GoogleApiException ex) when (ex.HttpStatusCode is System.Net.HttpStatusCode.NotFound or System.Net.HttpStatusCode.Gone)
                {
                    // Apagaram o evento direto no Google: cria de novo.
                }
            }
            return (await Servico.Events.Insert(dados, _opcoes.CalendarioId).ExecuteAsync(ct)).Id;
        });
    }

    public Task ExcluirAsync(string eventoId, CancellationToken ct) => Chamar(async () =>
    {
        try { await Servico.Events.Delete(_opcoes.CalendarioId, eventoId).ExecuteAsync(ct); }
        catch (GoogleApiException ex) when (ex.HttpStatusCode is System.Net.HttpStatusCode.NotFound or System.Net.HttpStatusCode.Gone) { }
        return true;
    });

    public Task<string> TestarAsync(CancellationToken ct) =>
        Chamar(async () => (await Servico.Calendars.Get(_opcoes.CalendarioId).ExecuteAsync(ct)).Summary);

    public Task<List<EventoGoogle>> ListarAsync(DateTime de, DateTime ate, CancellationToken ct) => Chamar(async () =>
    {
        var lista = new List<EventoGoogle>();
        string? pagina = null;
        do
        {
            var pedido = Servico.Events.List(_opcoes.CalendarioId);
            pedido.TimeMinDateTimeOffset = ParaUtc(de);
            pedido.TimeMaxDateTimeOffset = ParaUtc(ate);
            pedido.SingleEvents = true; // evento que se repete vem como uma ocorrência por data
            pedido.ShowDeleted = true;
            pedido.MaxResults = 250;
            pedido.PageToken = pagina;
            var r = await pedido.ExecuteAsync(ct);
            lista.AddRange((r.Items ?? []).Select(Ler).OfType<EventoGoogle>());
            pagina = r.NextPageToken;
        } while (pagina is not null);
        return lista;
    });

    // ---------- tradução sistema <-> Google ----------

    private const string Rodape = "— Enviado pelo sistema do escritório.";
    private static readonly TimeZoneInfo Brasilia = TimeZoneInfo.FindSystemTimeZoneById(Fuso);

    private static string? Rotulo(TipoCompromisso tipo) => tipo switch
    {
        TipoCompromisso.Audiencia => "Audiência",
        TipoCompromisso.Pericia => "Perícia",
        TipoCompromisso.Reuniao => "Reunião",
        TipoCompromisso.Retorno => "Retorno",
        TipoCompromisso.Prazo => "Prazo",
        _ => null,
    };

    /// <summary>Compromisso sem hora (meia-noite) ou prazo: evento de dia inteiro no Google.</summary>
    public static bool DiaInteiro(TipoCompromisso tipo, DateTime inicio) =>
        tipo == TipoCompromisso.Prazo || inicio.TimeOfDay == TimeSpan.Zero;

    public static Event Montar(EventoAgenda e, int duracaoMinutos)
    {
        var rotulo = Rotulo(e.Tipo);
        var titulo = rotulo is null || e.Titulo.StartsWith(rotulo, StringComparison.OrdinalIgnoreCase) ? e.Titulo : $"{rotulo}: {e.Titulo}";
        if (e.ClienteNome is not null) titulo += $" · {e.ClienteNome}";

        var descricao = string.Join("\n", new[]
        {
            e.ClienteNome is null ? null : $"Cliente: {e.ClienteNome}",
            e.ResponsavelNome is null ? null : $"Responsável: {e.ResponsavelNome}",
            e.Observacoes,
            Rodape,
        }.Where(x => !string.IsNullOrWhiteSpace(x)));

        var evento = new Event { Summary = titulo, Location = e.Local, Description = descricao };
        if (DiaInteiro(e.Tipo, e.Inicio))
        {
            // Prazo (ou compromisso sem hora) vira evento de dia inteiro.
            evento.Start = new EventDateTime { Date = e.Inicio.ToString("yyyy-MM-dd") };
            evento.End = new EventDateTime { Date = e.Inicio.Date.AddDays(1).ToString("yyyy-MM-dd") };
        }
        else
        {
            evento.Start = new EventDateTime { DateTimeRaw = e.Inicio.ToString("yyyy-MM-dd'T'HH:mm:ss"), TimeZone = Fuso };
            evento.End = new EventDateTime { DateTimeRaw = e.Inicio.AddMinutes(duracaoMinutos).ToString("yyyy-MM-dd'T'HH:mm:ss"), TimeZone = Fuso };
        }
        return evento;
    }

    /// <summary>Evento do Google no formato do sistema; null se não der para ler a data.</summary>
    public static EventoGoogle? Ler(Event ev)
    {
        if (ev.Id is null) return null;
        var cancelado = ev.Status == "cancelled";
        DateTime inicio;
        bool diaInteiro;
        if (ev.Start?.Date is { } dia && DateTime.TryParseExact(dia, "yyyy-MM-dd",
                System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d))
        {
            inicio = d.Date;
            diaInteiro = true;
        }
        else if (ev.Start?.DateTimeDateTimeOffset is { } quando)
        {
            inicio = DateTime.SpecifyKind(TimeZoneInfo.ConvertTime(quando, Brasilia).DateTime, DateTimeKind.Unspecified);
            diaInteiro = false;
        }
        else if (cancelado)
        {
            inicio = default; // apagado: o Google às vezes manda só o id
            diaInteiro = false;
        }
        else return null;

        return new EventoGoogle(ev.Id, cancelado, (ev.Summary ?? "").Trim(), inicio, diaInteiro,
            string.IsNullOrWhiteSpace(ev.Location) ? null : ev.Location.Trim(), ev.Description);
    }

    /// <summary>Título sem o que o sistema acrescenta ao enviar ("Audiência: " e " · Cliente").</summary>
    public static string TituloLimpo(string titulo, TipoCompromisso tipo, string? clienteNome)
    {
        var t = titulo.Trim();
        if (clienteNome is not null && t.EndsWith($" · {clienteNome}", StringComparison.Ordinal))
            t = t[..^($" · {clienteNome}".Length)].TrimEnd();
        if (Rotulo(tipo) is { } rotulo && t.StartsWith($"{rotulo}: ", StringComparison.OrdinalIgnoreCase))
            t = t[(rotulo.Length + 2)..].TrimStart();
        return t.Length == 0 ? "(sem título)" : t;
    }

    /// <summary>Observações sem as linhas que o sistema acrescenta (cliente, responsável e o aviso do rodapé).</summary>
    public static string? ObservacoesLimpas(string? descricao)
    {
        if (string.IsNullOrWhiteSpace(descricao)) return null;
        // O Google devolve em HTML o que foi escrito no app dele.
        var texto = System.Text.RegularExpressions.Regex.Replace(descricao.Replace("\r\n", "\n"), "<br ?/?>", "\n");
        texto = System.Net.WebUtility.HtmlDecode(System.Text.RegularExpressions.Regex.Replace(texto, "<[^>]+>", ""));
        var linhas = texto.Split('\n').ToList();
        if (CriadoPeloSistema(texto))
        {
            if (linhas.Count > 0 && linhas[0].StartsWith("Cliente: ", StringComparison.Ordinal)) linhas.RemoveAt(0);
            if (linhas.Count > 0 && linhas[0].StartsWith("Responsável: ", StringComparison.Ordinal)) linhas.RemoveAt(0);
            linhas.RemoveAll(l => l.TrimStart().StartsWith(Rodape, StringComparison.Ordinal));
        }
        var limpo = string.Join("\n", linhas).Trim();
        return limpo.Length == 0 ? null : limpo;
    }

    /// <summary>O evento foi criado pelo sistema (tem o rodapé)?</summary>
    public static bool CriadoPeloSistema(string? descricao) =>
        descricao?.Contains(Rodape, StringComparison.Ordinal) == true;

    private static DateTimeOffset ParaUtc(DateTime brasilia) =>
        new(TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(brasilia, DateTimeKind.Unspecified), Brasilia), TimeSpan.Zero);

    private CalendarService Servico => _servico.Value;

    private CalendarService CriarServico()
    {
        if (!Configurado)
            throw new GoogleAgendaException("Google Agenda não configurado (GoogleAgenda:ArquivoCredenciais e GoogleAgenda:CalendarioId).");
        if (!File.Exists(_opcoes.ArquivoCredenciais))
            throw new GoogleAgendaException($"Arquivo de credenciais não encontrado: {_opcoes.ArquivoCredenciais}");

        var credencial = CredentialFactory.FromFile<ServiceAccountCredential>(_opcoes.ArquivoCredenciais!)
            .ToGoogleCredential()
            .CreateScoped(CalendarService.Scope.CalendarEvents, CalendarService.Scope.CalendarReadonly);
        return new CalendarService(new BaseClientService.Initializer
        {
            HttpClientInitializer = credencial,
            ApplicationName = "Sistema do escritorio",
        });
    }

    /// <summary>Traduz os erros do Google para mensagens que a equipe entende.</summary>
    private static async Task<T> Chamar<T>(Func<Task<T>> acao)
    {
        try { return await acao(); }
        catch (GoogleAgendaException) { throw; }
        catch (GoogleApiException ex) when (ex.HttpStatusCode is System.Net.HttpStatusCode.NotFound or System.Net.HttpStatusCode.Forbidden)
        {
            throw new GoogleAgendaException(
                "O Google não deixou acessar a agenda. Confira o ID da agenda e se ela foi compartilhada com o e-mail da conta de serviço com a permissão \"Fazer alterações nos eventos\".", ex);
        }
        catch (GoogleApiException ex) { throw new GoogleAgendaException($"Erro do Google Agenda: {ex.Message}", ex); }
        catch (Exception ex) when (ex is HttpRequestException or TokenResponseException or InvalidOperationException or JsonException or IOException)
        {
            throw new GoogleAgendaException($"Não foi possível falar com o Google Agenda: {ex.Message}", ex);
        }
    }

    public void Dispose()
    {
        if (_servico.IsValueCreated) _servico.Value.Dispose();
    }
}
