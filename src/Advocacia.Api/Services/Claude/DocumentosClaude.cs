using System.Text;
using System.Text.Json;
using Advocacia.Api.Data;
using Advocacia.Api.Domain;

namespace Advocacia.Api.Services.Claude;

/// <summary>Transforma um documento do sistema em bloco que o Claude lê.</summary>
public class DocumentosClaude(AppDbContext db, ArmazenamentoArquivos arquivos, IClaudeGateway claude)
{
    public async Task<JsonElement> BlocoAsync(Documento d, CancellationToken ct)
    {
        var titulo = $"{d.Nome} (documento {d.Id})";

        if (d.Tipo == TipoDocumento.Minuta)
            return Blocos.DocumentoTexto(d.Conteudo ?? "", titulo);

        if (d.ContentType == "text/plain")
        {
            await using var s = arquivos.Abrir(d.CaminhoArquivo!);
            using var leitor = new StreamReader(s, Encoding.UTF8);
            return Blocos.DocumentoTexto(await leitor.ReadToEndAsync(ct), titulo);
        }

        // PDF: envia uma vez para a Files API e reaproveita o id nas próximas leituras.
        if (d.AnthropicFileId is null)
        {
            await using var s = arquivos.Abrir(d.CaminhoArquivo!);
            d.AnthropicFileId = await claude.EnviarArquivoAsync(s, d.Nome, d.ContentType ?? "application/pdf", ct);
            await db.SaveChangesAsync(ct);
        }
        return Blocos.DocumentoArquivo(d.AnthropicFileId, titulo);
    }
}
