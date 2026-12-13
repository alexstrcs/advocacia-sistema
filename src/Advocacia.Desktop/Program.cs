namespace Advocacia.Desktop;

/// <summary>
/// App de Windows do sistema: abre o servidor do sistema neste PC (só para este PC, em 127.0.0.1)
/// e mostra as telas numa janela própria, sem navegador. Os dados ficam na pasta do escritório.
/// </summary>
static class Program
{
    [STAThread]
    static void Main()
    {
        using var unico = new Mutex(true, @"Local\Advocacia.Desktop", out var primeiro);
        if (!primeiro)
        {
            MessageBox.Show("O sistema já está aberto neste computador.", "Sistema do Escritório",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        ApplicationConfiguration.Initialize();
        var config = Configuracao.Carregar();
        if (config is null) return;
        Application.Run(new JanelaPrincipal(config));
    }
}
