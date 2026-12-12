using System.Data.Common;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;

namespace Advocacia.Api.Data;

/// <summary>
/// Atualização leve do SQLite sem migrations: cria as tabelas e índices que faltam e acrescenta
/// as colunas novas nas tabelas que já existem. Nunca apaga nem altera dados.
/// </summary>
public static partial class AtualizacaoBanco
{
    public static void Aplicar(AppDbContext db, ILogger log)
    {
        var conexao = db.Database.GetDbConnection();
        db.Database.OpenConnection();
        try
        {
            var tabelas = Consultar(conexao, "SELECT name FROM sqlite_master WHERE type = 'table'")
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            foreach (var comando in Comandos(db.Database.GenerateCreateScript()))
            {
                var tabela = CriarTabela().Match(comando);
                if (tabela.Success)
                {
                    var nome = tabela.Groups[1].Value;
                    if (!tabelas.Contains(nome))
                    {
                        Executar(conexao, comando);
                        log.LogInformation("Banco: tabela {Tabela} criada.", nome);
                    }
                    else
                        AcrescentarColunas(conexao, nome, comando, log);
                    continue;
                }

                if (comando.StartsWith("CREATE INDEX", StringComparison.OrdinalIgnoreCase) ||
                    comando.StartsWith("CREATE UNIQUE INDEX", StringComparison.OrdinalIgnoreCase))
                {
                    try { Executar(conexao, IndiceSeNaoExistir().Replace(comando, "INDEX IF NOT EXISTS ", 1)); }
                    catch (DbException ex) { log.LogWarning("Banco: índice não criado ({Erro}).", ex.Message); }
                }
            }
        }
        finally
        {
            db.Database.CloseConnection();
        }
    }

    private static void AcrescentarColunas(DbConnection conexao, string tabela, string comando, ILogger log)
    {
        var existentes = Consultar(conexao, $"SELECT name FROM pragma_table_info('{tabela}')")
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var linha in comando.Split('\n').Skip(1))
        {
            var definicao = linha.Trim().TrimEnd(',');
            var coluna = Coluna().Match(definicao);
            if (!coluna.Success || existentes.Contains(coluna.Groups[1].Value)) continue;

            // SQLite só aceita coluna NOT NULL nova se ela tiver valor padrão.
            if (definicao.Contains("NOT NULL", StringComparison.OrdinalIgnoreCase) &&
                !definicao.Contains("DEFAULT", StringComparison.OrdinalIgnoreCase))
                definicao += coluna.Groups[2].Value.Equals("TEXT", StringComparison.OrdinalIgnoreCase) ? " DEFAULT ''" : " DEFAULT 0";

            Executar(conexao, $"ALTER TABLE \"{tabela}\" ADD COLUMN {definicao}");
            log.LogInformation("Banco: coluna {Tabela}.{Coluna} acrescentada.", tabela, coluna.Groups[1].Value);
        }
    }

    private static IEnumerable<string> Comandos(string script) =>
        script.Split(';').Select(c => c.Trim()).Where(c => c.Length > 0);

    private static List<string> Consultar(DbConnection conexao, string sql)
    {
        using var cmd = conexao.CreateCommand();
        cmd.CommandText = sql;
        using var leitor = cmd.ExecuteReader();
        var lista = new List<string>();
        while (leitor.Read()) lista.Add(leitor.GetString(0));
        return lista;
    }

    private static void Executar(DbConnection conexao, string sql)
    {
        using var cmd = conexao.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    [GeneratedRegex("""^CREATE TABLE "([^"]+)" \(""", RegexOptions.IgnoreCase)]
    private static partial Regex CriarTabela();

    [GeneratedRegex("""^"([^"]+)" (\w+)""")]
    private static partial Regex Coluna();

    [GeneratedRegex("INDEX ", RegexOptions.IgnoreCase)]
    private static partial Regex IndiceSeNaoExistir();
}
