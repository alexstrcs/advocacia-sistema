using Advocacia.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Advocacia.Mcp;

static class Banco
{
    /// <summary>O banco é criado e atualizado pelo sistema web. Aqui só confere se ele existe.</summary>
    public static void Conferir(IServiceProvider servicos)
    {
        using var escopo = servicos.CreateScope();
        var db = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
        var arquivo = db.Database.GetDbConnection().DataSource;
        if (!File.Exists(arquivo))
        {
            Console.Error.WriteLine($"Banco não encontrado em {arquivo}. Confira o Escritorio:Pasta e abra o sistema uma vez.");
            Environment.Exit(1);
        }
    }
}
