using System.Text.Json;

namespace Advocacia.Desktop;

/// <summary>
/// advocacia-desktop.json, ao lado do app: qual pasta de escritório abrir e em qual porta local.
/// A pasta pode ser relativa ao app (ex.: "..\escritorios\pcp"), assim o pacote funciona copiado para qualquer lugar.
/// </summary>
public class Configuracao
{
    public string PastaEscritorio { get; set; } = "";
    public int Porta { get; set; } = 5290;

    private static string Arquivo => Path.Combine(AppContext.BaseDirectory, "advocacia-desktop.json");

    /// <summary>Pasta do escritório já resolvida (absoluta).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string PastaAbsoluta => Absoluto(PastaEscritorio);

    /// <summary>
    /// Lê a configuração; na primeira vez, pede a pasta do escritório. Null se a pessoa cancelar.
    /// <paramref name="pastaPedida"/> (do atalho, "--escritorio pasta") vale só nesta abertura e não é salva.
    /// </summary>
    public static Configuracao? Carregar(string? pastaPedida = null)
    {
        Configuracao c;
        try { c = File.Exists(Arquivo) ? JsonSerializer.Deserialize<Configuracao>(File.ReadAllText(Arquivo)) ?? new() : new(); }
        catch (JsonException) { c = new(); }

        if (!string.IsNullOrWhiteSpace(pastaPedida))
        {
            if (!Directory.Exists(Absoluto(pastaPedida)))
            {
                MessageBox.Show($"Não encontrei a pasta do escritório:\n{Absoluto(pastaPedida)}", "Sistema do Escritório",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return null;
            }
            return new Configuracao { PastaEscritorio = pastaPedida, Porta = c.Porta };
        }

        if (string.IsNullOrWhiteSpace(c.PastaEscritorio) || !Directory.Exists(c.PastaAbsoluta))
        {
            using var dlg = new FolderBrowserDialog
            {
                Description = "Escolha a pasta do escritório (a que tem banco, arquivos, backups e config). " +
                              "Se for a primeira vez, escolha ou crie uma pasta vazia.",
                UseDescriptionForTitle = true,
                ShowNewFolderButton = true,
            };
            if (dlg.ShowDialog() != DialogResult.OK) return null;
            c.PastaEscritorio = dlg.SelectedPath;
            c.Salvar();
        }
        return c;
    }

    public void Salvar() =>
        File.WriteAllText(Arquivo, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));

    private static string Absoluto(string pasta) =>
        Path.GetFullPath(Path.IsPathRooted(pasta) ? pasta : Path.Combine(AppContext.BaseDirectory, pasta));
}
