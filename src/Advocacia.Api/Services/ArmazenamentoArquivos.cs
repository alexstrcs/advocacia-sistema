namespace Advocacia.Api.Services;

public class ArmazenamentoOptions
{
    public const string Secao = "Armazenamento";
    /// <summary>Pasta onde os arquivos enviados ficam guardados.</summary>
    public string Pasta { get; set; } = "arquivos";
    /// <summary>Tamanho máximo por arquivo, em MB. A API do Claude aceita até 32 MB por requisição.</summary>
    public int TamanhoMaximoMb { get; set; } = 30;
}

/// <summary>Guarda arquivos em disco. Trocar por S3/Azure Blob em produção, mantendo a mesma interface.</summary>
public class ArmazenamentoArquivos(Microsoft.Extensions.Options.IOptions<ArmazenamentoOptions> opcoes, IWebHostEnvironment env)
{
    private readonly string _raiz = Path.GetFullPath(Path.Combine(env.ContentRootPath, opcoes.Value.Pasta));

    public long TamanhoMaximoBytes { get; } = opcoes.Value.TamanhoMaximoMb * 1024L * 1024L;

    public async Task<string> SalvarAsync(int processoId, string nomeOriginal, Stream conteudo, CancellationToken ct)
    {
        var extensao = Path.GetExtension(nomeOriginal).ToLowerInvariant();
        var relativo = Path.Combine($"processo-{processoId}", $"{Guid.NewGuid():N}{extensao}");
        var completo = Path.Combine(_raiz, relativo);
        Directory.CreateDirectory(Path.GetDirectoryName(completo)!);
        await using var destino = File.Create(completo);
        await conteudo.CopyToAsync(destino, ct);
        return relativo;
    }

    public Stream Abrir(string relativo) => File.OpenRead(CaminhoSeguro(relativo));

    public void Excluir(string relativo)
    {
        var completo = CaminhoSeguro(relativo);
        if (File.Exists(completo)) File.Delete(completo);
    }

    private string CaminhoSeguro(string relativo)
    {
        var completo = Path.GetFullPath(Path.Combine(_raiz, relativo));
        if (!completo.StartsWith(_raiz + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Caminho de arquivo inválido.");
        return completo;
    }
}
