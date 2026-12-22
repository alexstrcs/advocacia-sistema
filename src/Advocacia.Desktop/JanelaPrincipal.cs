using System.Diagnostics;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Advocacia.Desktop;

/// <summary>A janela do app: as telas do sistema dentro de um WebView2 (o Edge embutido no Windows).</summary>
public class JanelaPrincipal : Form
{
    private readonly ServidorLocal _servidor;
    private readonly WebView2 _web = new() { Dock = DockStyle.Fill, Visible = false };
    private readonly Label _aviso = new()
    {
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleCenter,
        Font = new Font("Segoe UI", 14f),
        Text = "Abrindo o sistema…",
    };
    private readonly CancellationTokenSource _fechando = new();

    public JanelaPrincipal(Configuracao config)
    {
        _servidor = new ServidorLocal(config);
        Text = "Sistema do Escritório";
        using (var s = typeof(JanelaPrincipal).Assembly.GetManifestResourceStream("Advocacia.Desktop.app.ico"))
            if (s is not null) Icon = new Icon(s);
        MinimumSize = new Size(1100, 650);
        Size = new Size(1600, 900);
        StartPosition = FormStartPosition.CenterScreen;
        WindowState = FormWindowState.Maximized;
        Controls.Add(_web);
        Controls.Add(_aviso);
        Shown += async (_, _) => await AbrirAsync();
        FormClosing += (_, _) => { _fechando.Cancel(); _servidor.Dispose(); };
    }

    private async Task AbrirAsync()
    {
        try
        {
            await _servidor.IniciarAsync(_fechando.Token);

            var dados = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Advocacia.Desktop", "WebView2");
            var ambiente = await CoreWebView2Environment.CreateAsync(null, dados);
            await _web.EnsureCoreWebView2Async(ambiente);
            var core = _web.CoreWebView2;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.AreDevToolsEnabled = Debugger.IsAttached;
            core.Settings.IsGeneralAutofillEnabled = false;
            // O Edge embutido oferece salvar a senha do login (fica guardada e criptografada pelo Windows, só neste usuário do PC).
            core.Settings.IsPasswordAutosaveEnabled = true;
            core.DocumentTitleChanged += (_, _) =>
                Text = string.IsNullOrWhiteSpace(core.DocumentTitle) ? "Sistema do Escritório" : core.DocumentTitle;

            // Endereços de fora do sistema (Google Agenda, tribunais, sites) abrem no navegador padrão.
            core.NavigationStarting += (_, e) =>
            {
                if (!DoSistema(e.Uri)) { e.Cancel = true; AbrirFora(e.Uri); }
            };
            core.NewWindowRequested += (_, e) =>
            {
                if (!DoSistema(e.Uri)) { e.Handled = true; AbrirFora(e.Uri); }
                // Do sistema (ex.: abrir um documento): janela do próprio app, com o mesmo login.
            };

            core.Navigate(_servidor.Endereco.ToString());
            _aviso.Visible = false;
            _web.Visible = true;
        }
        catch (OperationCanceledException) when (_fechando.IsCancellationRequested) { }
        catch (Exception ex)
        {
            _aviso.Font = new Font("Segoe UI", 10f);
            _aviso.Text = "Não consegui abrir o sistema.\n\n" + ex.Message;
            if (ex is WebView2RuntimeNotFoundException)
                _aviso.Text += "\n\nInstale o Microsoft Edge WebView2 Runtime e abra de novo.";
        }
    }

    private bool DoSistema(string uri) =>
        Uri.TryCreate(uri, UriKind.Absolute, out var u)
        && (u.Scheme is "about" or "data" or "blob"
            || (u.Host == _servidor.Endereco.Host && u.Port == _servidor.Endereco.Port));

    private static void AbrirFora(string uri)
    {
        if (!Uri.TryCreate(uri, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https" or "mailto" or "tel")) return;
        try { Process.Start(new ProcessStartInfo(u.ToString()) { UseShellExecute = true }); } catch { }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _servidor.Dispose(); _fechando.Dispose(); }
        base.Dispose(disposing);
    }
}
