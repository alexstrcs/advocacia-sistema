using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Advocacia.Api.Domain;
using Advocacia.Api.Infrastructure;
using Microsoft.Extensions.Options;

namespace Advocacia.Api.Services.Claude;

public record ResultadoClaudeCode(string Texto, List<string> Ferramentas, long Entrada, long Saida);

/// <summary>
/// Modo de teste (Claude:Modo = "ClaudeCode"): em vez da API, o chat do site roda no Claude Code do computador,
/// com a assinatura de quem está logado nele. As ferramentas vêm do servidor MCP do sistema (advocacia-mcp).
/// Só para testes no próprio computador: a assinatura é pessoal e não pode atender a equipe do escritório.
/// </summary>
public class ClaudeCodeLocal(IOptions<ClaudeOptions> opcoes, IConfiguration config, IHostEnvironment env, ILogger<ClaudeCodeLocal> log)
{
    public bool Ligado => string.Equals(opcoes.Value.Modo, "ClaudeCode", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// O app do WhatsApp MCP (whatsappmcp.com.br) está aberto neste PC e conectado? Claude:WhatsAppMcp vazio desliga.
    /// </summary>
    public async Task<bool> WhatsAppDisponivelAsync(CancellationToken ct)
    {
        if (!Uri.TryCreate(opcoes.Value.WhatsAppMcp, UriKind.Absolute, out var mcp)) return false;
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
            using var doc = JsonDocument.Parse(await http.GetStringAsync(new Uri(mcp, "/api/status"), ct));
            return doc.RootElement.TryGetProperty("whatsapp", out var w)
                   && w.TryGetProperty("connected", out var c) && c.ValueKind == JsonValueKind.True;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return false;
        }
    }

    /// <param name="ferramentas">Do servidor do sistema (advocacia).</param>
    /// <param name="ferramentasWhatsApp">Do servidor do WhatsApp; vazio = WhatsApp fora desta resposta.</param>
    public async Task<ResultadoClaudeCode> ExecutarAsync(string sistema, string pedido, string modelo, string esforco,
        IEnumerable<string> ferramentas, IReadOnlyCollection<string> ferramentasWhatsApp, CancellationToken ct)
    {
        var exe = AcharClaude() ?? throw new ClaudeIndisponivelException(
            "Modo Claude Code ligado, mas o Claude Code não foi encontrado neste computador. Instale o app do Claude ou defina Claude:ClaudeCodeExe.");
        var mcp = Mcp();

        // Pasta vazia e própria: o Claude Code não carrega CLAUDE.md, memórias nem configurações de outro projeto.
        var pasta = Path.Combine(Path.GetTempPath(), "advocacia-claude-code", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(pasta);
        try
        {
            var arqSistema = Path.Combine(pasta, "sistema.md");
            await File.WriteAllTextAsync(arqSistema, sistema, ct);
            var arqMcp = Path.Combine(pasta, "mcp.json");
            var servidores = new Dictionary<string, object> { ["advocacia"] = new { command = mcp, args = ArgsMcp() } };
            if (ferramentasWhatsApp.Count > 0) servidores["whatsapp"] = new { type = "http", url = opcoes.Value.WhatsAppMcp };
            await File.WriteAllTextAsync(arqMcp, JsonSerializer.Serialize(new { mcpServers = servidores }), ct);

            var psi = new ProcessStartInfo(exe)
            {
                WorkingDirectory = pasta,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
                StandardInputEncoding = new UTF8Encoding(false),
            };
            string[] args =
            [
                "-p", "--output-format", "stream-json", "--verbose",
                "--model", modelo, "--effort", esforco,
                "--system-prompt-file", arqSistema,
                "--mcp-config", arqMcp, "--strict-mcp-config",
                "--tools", "", // nenhuma ferramenta própria do Claude Code (Bash, arquivos, web): só as do sistema
                "--setting-sources", "",
                "--no-session-persistence",
            ];
            foreach (var a in args) psi.ArgumentList.Add(a);
            // O que não está nesta lista é negado sem perguntar (modo -p): é a trava de verdade, não só a instrução.
            var liberadas = ferramentas.Select(f => $"mcp__advocacia__{f}")
                .Concat(ferramentasWhatsApp.Select(f => $"mcp__whatsapp__{f}")).ToList();
            if (liberadas.Count > 0)
            {
                psi.ArgumentList.Add("--allowedTools");
                foreach (var f in liberadas) psi.ArgumentList.Add(f);
            }
            // Variáveis de uma sessão do app do Claude (se o site foi aberto por ela) confundiriam o processo filho.
            foreach (var k in psi.Environment.Keys.Where(k => k.StartsWith("CLAUDE", StringComparison.OrdinalIgnoreCase)
                                                              || k.StartsWith("ANTHROPIC", StringComparison.OrdinalIgnoreCase)).ToList())
                psi.Environment.Remove(k);

            using var processo = Process.Start(psi) ?? throw new ClaudeIndisponivelException("Não consegui abrir o Claude Code.");
            using var limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limite.CancelAfter(TimeSpan.FromMinutes(opcoes.Value.ClaudeCodeMinutos));
            using var _ = limite.Token.Register(() => { try { processo.Kill(true); } catch { } });

            await processo.StandardInput.WriteAsync(pedido);
            processo.StandardInput.Close();
            var erroTask = processo.StandardError.ReadToEndAsync();

            var usadas = new List<string>();
            JsonElement? final = null;
            while (await processo.StandardOutput.ReadLineAsync() is { } linha)
            {
                if (string.IsNullOrWhiteSpace(linha)) continue;
                JsonElement e;
                try { e = JsonDocument.Parse(linha).RootElement; } catch (JsonException) { continue; }
                var tipo = e.TryGetProperty("type", out var t) ? t.GetString() : null;
                if (tipo == "assistant" && e.TryGetProperty("message", out var m) && m.TryGetProperty("content", out var c)
                    && c.ValueKind == JsonValueKind.Array)
                {
                    foreach (var b in c.EnumerateArray())
                        if (b.TryGetProperty("type", out var bt) && bt.GetString() == "tool_use" && b.TryGetProperty("name", out var n))
                            usadas.Add(n.GetString()!.Replace("mcp__advocacia__", "").Replace("mcp__whatsapp__", "whatsapp: "));
                }
                else if (tipo == "result") final = e;
            }
            await processo.WaitForExitAsync(CancellationToken.None);
            var erro = await erroTask;

            if (limite.IsCancellationRequested && !ct.IsCancellationRequested)
                throw new ClaudeIndisponivelException($"O Claude Code passou de {opcoes.Value.ClaudeCodeMinutos} minutos sem terminar.");
            ct.ThrowIfCancellationRequested();
            if (final is not { } r)
            {
                log.LogWarning("Claude Code saiu com código {Codigo}: {Erro}", processo.ExitCode, erro);
                throw new ClaudeIndisponivelException("O Claude Code não respondeu. " + Resumir(erro));
            }

            var texto = r.TryGetProperty("result", out var res) ? res.GetString() ?? "" : "";
            if (r.TryGetProperty("is_error", out var ie) && ie.GetBoolean())
                throw new ClaudeIndisponivelException("O Claude Code deu erro: " + Resumir(texto.Length > 0 ? texto : erro));

            long entrada = 0, saida = 0;
            if (r.TryGetProperty("usage", out var u))
            {
                entrada = Num(u, "input_tokens") + Num(u, "cache_read_input_tokens") + Num(u, "cache_creation_input_tokens");
                saida = Num(u, "output_tokens");
            }
            return new ResultadoClaudeCode(texto, usadas, entrada, saida);
        }
        finally
        {
            try { Directory.Delete(pasta, true); } catch { /* temporário */ }
        }
    }

    private static long Num(JsonElement e, string nome) =>
        e.TryGetProperty(nome, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt64() : 0;

    private static string Resumir(string s) => s.Length > 400 ? s[..400] + "…" : s.Trim();

    /// <summary>O MCP lê o mesmo banco e a mesma pasta de arquivos que o site está usando.</summary>
    private List<string> ArgsMcp()
    {
        var conn = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder(config["ConnectionStrings:Default"]);
        conn.DataSource = PastaEscritorio.Absoluto(conn.DataSource, env);
        var lista = new List<string>
        {
            $"--ConnectionStrings:Default={conn.ConnectionString}",
            $"--Armazenamento:Pasta={PastaEscritorio.Absoluto(config["Armazenamento:Pasta"] ?? "arquivos", env)}",
        };
        if (config["Escritorio:Pasta"] is { Length: > 0 } p) lista.Add($"--Escritorio:Pasta={PastaEscritorio.Absoluto(p, env)}");
        return lista;
    }

    private string Mcp()
    {
        var caminho = opcoes.Value.McpExe is { Length: > 0 } c
            ? PastaEscritorio.Absoluto(c, env)
            : Path.GetFullPath(Path.Combine(env.ContentRootPath, "..", "..", "publicado", "mcp", "advocacia-mcp.exe"));
        if (!File.Exists(caminho))
            throw new ClaudeIndisponivelException(
                $"O servidor MCP não foi encontrado em {caminho}. Publique com: dotnet publish src/Advocacia.Mcp -c Release -o publicado/mcp");
        return caminho;
    }

    /// <summary>Claude:ClaudeCodeExe, o claude do PATH ou o que vem dentro do app do Claude (a versão mais nova).</summary>
    private string? AcharClaude()
    {
        if (opcoes.Value.ClaudeCodeExe is { Length: > 0 } c && File.Exists(c)) return c;

        var nomes = OperatingSystem.IsWindows() ? new[] { "claude.exe" } : ["claude"];
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            foreach (var n in nomes)
                if (File.Exists(Path.Combine(dir, n))) return Path.Combine(dir, n);

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var local = Path.Combine(home, ".local", "bin", nomes[0]);
        if (File.Exists(local)) return local;

        var dados = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Claude-Data");
        if (!Directory.Exists(dados)) return null;
        return Directory.GetDirectories(dados)
            .Select(d => Path.Combine(d, "claude-code"))
            .Where(Directory.Exists)
            .SelectMany(d => Directory.EnumerateFiles(d, nomes[0], SearchOption.AllDirectories))
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .FirstOrDefault();
    }
}
