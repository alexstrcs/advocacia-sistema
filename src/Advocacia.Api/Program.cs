using System.Text.Json.Serialization;
using Advocacia.Api.Data;
using Advocacia.Api.Infrastructure;
using Advocacia.Api.Services;
using Advocacia.Api.Services.Claude;
using Advocacia.Api.Services.DataJud;
using Advocacia.Api.Services.GoogleAgenda;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);
// Banco, arquivos, chaves e backups dentro da pasta do escritório (Escritorio:Pasta).
PastaEscritorio.Aplicar(builder.Configuration, builder.Environment);

builder.Services
    .AddControllers(o => o.Filters.Add<SecretariaNaoExcluiFilter>())
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddDatabase(builder.Configuration, builder.Environment);
builder.Services.AddAutenticacao(builder.Configuration, builder.Environment);

builder.Services.Configure<ArmazenamentoOptions>(builder.Configuration.GetSection(ArmazenamentoOptions.Secao));
builder.Services.AddSingleton<ArmazenamentoArquivos>();

builder.Services.Configure<ClaudeOptions>(builder.Configuration.GetSection(ClaudeOptions.Secao));
builder.Services.AddSingleton<IClaudeGateway, ClaudeGateway>();
builder.Services.AddSingleton<ClaudeCodeLocal>();
builder.Services.AddScoped<DocumentosClaude>();
builder.Services.AddScoped<CobrancaService>();
builder.Services.AddScoped<FerramentasAgente>();
builder.Services.AddScoped<AgenteService>();
builder.Services.Configure<PlanoIaOptions>(builder.Configuration.GetSection(PlanoIaOptions.Secao));
builder.Services.AddScoped<PlanoIa>();
builder.Services.AddScoped<ResumoConversa>();

// DataJud (CNJ): andamentos dos processos
builder.Services.Configure<DataJudOptions>(builder.Configuration.GetSection(DataJudOptions.Secao));
builder.Services.AddHttpClient<IDataJudClient, DataJudClient>(h => h.Timeout = TimeSpan.FromSeconds(90));
builder.Services.AddScoped<AndamentosService>();

// Google Agenda: compromissos vão para a agenda compartilhada do escritório
builder.Services.Configure<GoogleAgendaOptions>(builder.Configuration.GetSection(GoogleAgendaOptions.Secao));
builder.Services.AddSingleton<IGoogleAgenda, GoogleAgenda>();
builder.Services.AddScoped<SincronizacaoAgenda>();

builder.Services.Configure<BackupOptions>(builder.Configuration.GetSection(BackupOptions.Secao));
builder.Services.AddScoped<BackupBanco>();

builder.Services.AddHostedService<RotinasEmSegundoPlano>();

var app = builder.Build();

// Acesso pelo celular via Tailscale (tailscale serve): o proxy roda neste PC e avisa o IP de cada aparelho
// e que a conexão é HTTPS. Só se confia em proxy local (127.0.0.1/::1, o padrão do ASP.NET).
app.UseForwardedHeaders(new ForwardedHeadersOptions
{
    ForwardedHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedFor
                       | Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedProto,
});
app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference(); // documentação interativa em /scalar
}

app.PrepararBanco();
app.UseDefaultFiles();
// Tela web em wwwroot. "no-cache": o navegador sempre confere se há versão nova das telas.
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx => ctx.Context.Response.Headers.CacheControl = "no-cache",
});
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();
app.MapControllers();

app.Run();

public partial class Program; // usado pelo WebApplicationFactory nos testes
