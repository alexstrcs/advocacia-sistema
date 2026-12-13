using System.Diagnostics;
using System.Net;
using System.Net.Sockets;

namespace Advocacia.Desktop;

/// <summary>
/// Roda o servidor do sistema (api\Advocacia.Api.exe) escondido, só em 127.0.0.1: nenhum outro computador acessa.
/// Fecha junto com a janela.
/// </summary>
public sealed class ServidorLocal(Configuracao config) : IDisposable
{
    private Process? _processo;
    private readonly Queue<string> _saida = new();

    public Uri Endereco { get; private set; } = new("http://127.0.0.1/");

    public async Task IniciarAsync(CancellationToken ct)
    {
        var api = Achar(Path.Combine("api", "Advocacia.Api.exe"))
                  ?? throw new InvalidOperationException("Não encontrei o servidor do sistema (pasta api ao lado do app). Publique o app de novo.");
        var mcp = Achar(Path.Combine("mcp", "advocacia-mcp.exe"));
        FecharOrfaos(api);
        var porta = PortaLivre(config.Porta);
        Endereco = new Uri($"http://127.0.0.1:{porta}/");

        var psi = new ProcessStartInfo(api)
        {
            WorkingDirectory = Path.GetDirectoryName(api)!,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        psi.ArgumentList.Add($"--urls={Endereco.ToString().TrimEnd('/')}");
        psi.ArgumentList.Add($"--contentRoot={Path.GetDirectoryName(api)}");
        psi.ArgumentList.Add($"--Escritorio:Pasta={config.PastaEscritorio}");
        if (mcp is not null) psi.ArgumentList.Add($"--Claude:McpExe={mcp}");
        psi.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";

        _processo = Process.Start(psi) ?? throw new InvalidOperationException("Não consegui abrir o servidor do sistema.");
        _processo.OutputDataReceived += (_, e) => Guardar(e.Data);
        _processo.ErrorDataReceived += (_, e) => Guardar(e.Data);
        _processo.BeginOutputReadLine();
        _processo.BeginErrorReadLine();

        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
        var limite = DateTime.UtcNow.AddSeconds(90);
        while (DateTime.UtcNow < limite)
        {
            ct.ThrowIfCancellationRequested();
            if (_processo.HasExited)
                throw new InvalidOperationException("O servidor do sistema fechou ao abrir.\n\n" + UltimasLinhas());
            try
            {
                using var r = await http.GetAsync(new Uri(Endereco, "api/auth/situacao"), ct);
                if (r.IsSuccessStatusCode) return;
            }
            catch (HttpRequestException) { }
            catch (TaskCanceledException) when (!ct.IsCancellationRequested) { }
            await Task.Delay(300, ct);
        }
        throw new InvalidOperationException("O servidor do sistema demorou demais para abrir.\n\n" + UltimasLinhas());
    }

    public string UltimasLinhas()
    {
        lock (_saida) return string.Join(Environment.NewLine, _saida.TakeLast(15));
    }

    private void Guardar(string? linha)
    {
        if (string.IsNullOrWhiteSpace(linha)) return;
        lock (_saida)
        {
            _saida.Enqueue(linha);
            while (_saida.Count > 200) _saida.Dequeue();
        }
    }

    /// <summary>Se o app fechou à força da última vez, o servidor dele pode ter ficado rodando: fecha antes de abrir outro.</summary>
    private static void FecharOrfaos(string api)
    {
        foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(api)))
        {
            try
            {
                if (string.Equals(p.MainModule?.FileName, api, StringComparison.OrdinalIgnoreCase))
                {
                    p.Kill(entireProcessTree: true);
                    p.WaitForExit(5000);
                }
            }
            catch { /* sem acesso ou já fechou */ }
            finally { p.Dispose(); }
        }
    }

    /// <summary>Procura ao lado do app e, rodando do código-fonte, em publicado\desktop.</summary>
    private static string? Achar(string relativo)
    {
        var aoLado = Path.Combine(AppContext.BaseDirectory, relativo);
        if (File.Exists(aoLado)) return aoLado;
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
        {
            var p = Path.Combine(d.FullName, "publicado", "desktop", relativo);
            if (File.Exists(p)) return p;
        }
        return null;
    }

    /// <summary>A porta configurada (o login fica salvo entre aberturas); se estiver ocupada, a próxima livre.</summary>
    private static int PortaLivre(int preferida)
    {
        for (var p = preferida; p < preferida + 20; p++)
        {
            try
            {
                var l = new TcpListener(IPAddress.Loopback, p);
                l.Start();
                l.Stop();
                return p;
            }
            catch (SocketException) { }
        }
        throw new InvalidOperationException($"As portas {preferida} a {preferida + 19} estão ocupadas neste computador.");
    }

    public void Dispose()
    {
        try
        {
            if (_processo is { HasExited: false }) _processo.Kill(entireProcessTree: true);
        }
        catch { /* já fechou */ }
        _processo?.Dispose();
    }
}
