using System.Text;
using Advocacia.Api.Data;
using Advocacia.Api.Domain;
using Advocacia.Api.Services;
using Microsoft.EntityFrameworkCore;
using UglyToad.PdfPig;

namespace Advocacia.Mcp;

/// <summary>
/// Lê um documento do processo como texto. No site o PDF vai inteiro para a API do Claude;
/// aqui o texto é extraído no próprio computador, página por página.
/// </summary>
public class LeitorDocumentos(AppDbContext db, ArmazenamentoArquivos arquivos)
{
    public async Task<string> LerAsync(int id, CancellationToken ct)
    {
        var d = await db.Documentos.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NaoEncontradoException($"Documento {id} não encontrado.");
        var cabecalho = $"# {d.Nome} (documento {d.Id})\n\n";

        if (d.Tipo == TipoDocumento.Minuta) return cabecalho + d.Conteudo;

        await using var s = arquivos.Abrir(d.CaminhoArquivo!);
        if (d.ContentType == "text/plain")
        {
            using var leitor = new StreamReader(s, Encoding.UTF8);
            return cabecalho + await leitor.ReadToEndAsync(ct);
        }

        using var memoria = new MemoryStream();
        await s.CopyToAsync(memoria, ct);
        using var pdf = PdfDocument.Open(memoria.ToArray());
        var texto = new StringBuilder(cabecalho);
        var vazias = 0;
        foreach (var pagina in pdf.GetPages())
        {
            var conteudo = pagina.Text.Trim();
            if (conteudo.Length == 0) vazias++;
            texto.Append($"--- página {pagina.Number} ---\n{conteudo}\n\n");
        }
        if (vazias > 0)
            texto.Append($"[Atenção: {vazias} de {pdf.NumberOfPages} página(s) sem texto, provavelmente digitalizadas como imagem. " +
                         "Peça ao usuário para anexar essas páginas na conversa, se precisar delas.]");
        return texto.ToString();
    }
}
