namespace Advocacia.Desktop;

/// <summary>
/// App de Windows do sistema: abre o servidor do sistema neste PC (só para este PC, em 127.0.0.1)
/// e mostra as telas numa janela própria, sem navegador. Os dados ficam na pasta do escritório.
/// </summary>
static class Program
{
    [STAThread]
    /// <param name="args">"--escritorio pasta" abre outra pasta de escritório só desta vez (ex.: a demonstração).</param>
    static void Main(string[] args)
    {
        var i = Array.FindIndex(args, a => a.Equals("--escritorio", StringComparison.OrdinalIgnoreCase));
        var pastaPedida = i >= 0 && i + 1 < args.Length ? args[i + 1] : null;

        using var unico = new Mutex(true, @"Local\Advocacia.Desktop", out var primeiro);
        if (!primeiro)
        {
            MessageBox.Show("O sistema já está aberto neste computador.", "Sistema do Escritório",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        ApplicationConfiguration.Initialize();
        var config = Configuracao.Carregar(pastaPedida);
        if (config is null) return;
        Application.Run(new JanelaPrincipal(config));
    }
}
