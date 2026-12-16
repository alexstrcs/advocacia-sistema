using Advocacia.Api.Data;
using Advocacia.Api.Infrastructure;
using Advocacia.Api.Services;
using Advocacia.Api.Services.Claude;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;

namespace Advocacia.Mcp;

// Servidor MCP do sistema: o Claude do computador do advogado consulta clientes, processos e documentos
// do escritório e trabalha como cada agente do site. Roda por stdio; nada é cobrado da API (usa a assinatura do Claude).
static class ServidorMcp
{
    static async Task Main(string[] args)
    {
        var builder = Host.CreateApplicationBuilder(args);
        PastaEscritorio.Aplicar(builder.Configuration, builder.Environment);

        // No stdio, a saída padrão é do protocolo: log só no stderr.
        builder.Logging.ClearProviders();
        builder.Logging.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace);
        builder.Logging.SetMinimumLevel(LogLevel.Warning);

        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddDatabase(builder.Configuration, builder.Environment);
        builder.Services.Configure<ArmazenamentoOptions>(builder.Configuration.GetSection(ArmazenamentoOptions.Secao));
        builder.Services.AddSingleton<ArmazenamentoArquivos>();
        builder.Services.Configure<ClaudeOptions>(builder.Configuration.GetSection(ClaudeOptions.Secao));
        builder.Services.AddSingleton<IClaudeGateway, ClaudeGateway>();
        builder.Services.AddScoped<DocumentosClaude>();
        builder.Services.AddScoped<CobrancaService>();
        builder.Services.AddScoped<FerramentasAgente>();
        builder.Services.AddScoped<LeitorDocumentos>();

        builder.Services
            .AddMcpServer(o => o.ServerInfo = new() { Name = "advocacia", Version = "1.0" })
            .WithStdioServerTransport()
            .WithTools<FerramentasMcp>()
            .WithListPromptsHandler((ctx, ct) => new ValueTask<ListPromptsResult>(AgentesMcp.ListarAsync(ctx.Services!, ct)))
            .WithGetPromptHandler((ctx, ct) => new ValueTask<GetPromptResult>(AgentesMcp.ObterAsync(ctx.Services!, ctx.Params!, ct)));

        var host = builder.Build();
        Banco.Conferir(host.Services);
        await host.RunAsync();
    }
}
