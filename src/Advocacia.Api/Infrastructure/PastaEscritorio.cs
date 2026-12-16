namespace Advocacia.Api.Infrastructure;

/// <summary>
/// Tudo o que é de um escritório fica numa pasta só (Escritorio:Pasta), separado em subpastas:
/// banco/ (o banco SQLite), arquivos/ (documentos enviados), chaves/ (chaves da sessão de login),
/// backups/ (cópia diária do banco) e config/ (as configurações e chaves de API daquele escritório).
/// Um caminho configurado explicitamente continua valendo (é o que os testes usam).
/// </summary>
public static class PastaEscritorio
{
    public const string Banco = "banco";
    public const string Arquivos = "arquivos";
    public const string Chaves = "chaves";
    public const string Backups = "backups";

    public static void Aplicar(ConfigurationManager config, IHostEnvironment env)
    {
        var pasta = config["Escritorio:Pasta"];
        // Sem pasta definida: tudo ao lado do sistema, como nas versões anteriores.
        var raiz = string.IsNullOrWhiteSpace(pasta) ? env.ContentRootPath : Absoluto(pasta, env);
        if (!string.IsNullOrWhiteSpace(pasta))
        {
            var pastaConfig = Path.Combine(raiz, "config");
            LerConfig(config, pastaConfig);
            // Chave do Google: caminho relativo vale a partir de config/; sem caminho, usa config/google-agenda.json se existir.
            var chaveGoogle = config["GoogleAgenda:ArquivoCredenciais"];
            if (string.IsNullOrWhiteSpace(chaveGoogle))
            {
                var padrao = Path.Combine(pastaConfig, "google-agenda.json");
                if (File.Exists(padrao)) config["GoogleAgenda:ArquivoCredenciais"] = padrao;
            }
            else if (!Path.IsPathRooted(chaveGoogle))
                config["GoogleAgenda:ArquivoCredenciais"] = Path.GetFullPath(Path.Combine(pastaConfig, chaveGoogle));
        }

        Padrao(config, "ConnectionStrings:Default", $"Data Source={Path.Combine(raiz, Banco, "advocacia.db")}");
        Padrao(config, "Armazenamento:Pasta", Path.Combine(raiz, Arquivos));
        Padrao(config, "Seguranca:PastaChaves", Path.Combine(raiz, Chaves));
        Padrao(config, "Backup:Pasta", Path.Combine(raiz, Backups));

        // O SQLite não cria a pasta do arquivo sozinho.
        var conn = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder(config["ConnectionStrings:Default"]);
        if (conn.DataSource is { Length: > 0 } ds && ds != ":memory:")
            Directory.CreateDirectory(Path.GetDirectoryName(Absoluto(ds, env))!);
    }

    public static string Absoluto(string caminho, IHostEnvironment env) =>
        Path.GetFullPath(Path.IsPathRooted(caminho) ? caminho : Path.Combine(env.ContentRootPath, caminho));

    /// <summary>
    /// Lê config/*.env (CHAVE=valor, com "__" separando seções, como no Docker). Valores vazios são ignorados,
    /// para não apagar o que vem dos user-secrets.
    /// </summary>
    private static void LerConfig(ConfigurationManager config, string pastaConfig)
    {
        if (!Directory.Exists(pastaConfig)) return;
        foreach (var arquivo in Directory.GetFiles(pastaConfig, "*.env").Order())
            foreach (var linha in File.ReadAllLines(arquivo))
            {
                var l = linha.Trim();
                if (l.Length == 0 || l.StartsWith('#')) continue;
                var i = l.IndexOf('=');
                if (i <= 0) continue;
                var valor = l[(i + 1)..].Trim();
                if (valor.Length > 0) config[l[..i].Trim().Replace("__", ":")] = valor;
            }
    }

    private static void Padrao(ConfigurationManager config, string chave, string valor)
    {
        if (string.IsNullOrWhiteSpace(config[chave])) config[chave] = valor;
    }
}
