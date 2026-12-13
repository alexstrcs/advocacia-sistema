using System.Text.Json;

namespace Advocacia.Desktop;

/// <summary>advocacia-desktop.json, ao lado do app: qual pasta de escritório abrir e em qual porta local.</summary>
public class Configuracao
{
    public string PastaEscritorio { get; set; } = "";
    public int Porta { get; set; } = 5290;

    private static string Arquivo => Path.Combine(AppContext.BaseDirectory, "advocacia-desktop.json");

    /// <summary>Lê a configuração; na primeira vez, pede a pasta do escritório. Null se a pessoa cancelar.</summary>
    public static Configuracao? Carregar()
    {
        Configuracao c;
        try { c = File.Exists(Arquivo) ? JsonSerializer.Deserialize<Configuracao>(File.ReadAllText(Arquivo)) ?? new() : new(); }
        catch (JsonException) { c = new(); }

        if (string.IsNullOrWhiteSpace(c.PastaEscritorio) || !Directory.Exists(c.PastaEscritorio))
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
}
