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

    public static Event Montar(EventoAgenda e, int duracaoMinutos)
    {
        var rotulo = e.Tipo switch
        {
            TipoCompromisso.Audiencia => "Audiência",
            TipoCompromisso.Pericia => "Perícia",
            TipoCompromisso.Reuniao => "Reunião",
            TipoCompromisso.Retorno => "Retorno",
            TipoCompromisso.Prazo => "Prazo",
            _ => null,
        };
        var titulo = rotulo is null || e.Titulo.StartsWith(rotulo, StringComparison.OrdinalIgnoreCase) ? e.Titulo : $"{rotulo}: {e.Titulo}";
        if (e.ClienteNome is not null) titulo += $" · {e.ClienteNome}";

        var descricao = string.Join("\n", new[]
        {
            e.ClienteNome is null ? null : $"Cliente: {e.ClienteNome}",
            e.ResponsavelNome is null ? null : $"Responsável: {e.ResponsavelNome}",
            e.Observacoes,
            "— Enviado pelo sistema do escritório. Altere por lá: mudanças feitas aqui são sobrescritas.",
        }.Where(x => !string.IsNullOrWhiteSpace(x)));

        var evento = new Event { Summary = titulo, Location = e.Local, Description = descricao };
        if (e.Tipo == TipoCompromisso.Prazo)
        {
            // Prazo vira evento de dia inteiro.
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
