using System.Text;
using Advocacia.Api.Contracts;
using Advocacia.Api.Data;
using Advocacia.Api.Domain;
using Advocacia.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Advocacia.Api.Controllers;

[ApiController]
public class DocumentosController(AppDbContext db, ArmazenamentoArquivos arquivos) : ControllerBase
{
    private static readonly Dictionary<string, string> TiposAceitos = new(StringComparer.OrdinalIgnoreCase)
    {
        [".pdf"] = "application/pdf",
        [".txt"] = "text/plain",
        [".md"] = "text/plain",
    };

    /// <summary>Envia um ou mais arquivos (PDF ou TXT) para o processo.</summary>
    [HttpPost("api/processos/{processoId:int}/documentos")]
    [RequestSizeLimit(200 * 1024 * 1024)]
    public async Task<List<DocumentoResumo>> Enviar(int processoId, [FromForm] List<IFormFile> arquivosEnviados, CancellationToken ct)
    {
        if (!await db.Processos.AnyAsync(p => p.Id == processoId, ct))
            throw new NaoEncontradoException($"Processo {processoId} não encontrado.");
        if (arquivosEnviados.Count == 0)
            throw new RegraNegocioException("Nenhum arquivo enviado (campo 'arquivosEnviados').");

        var criados = new List<Documento>();
        foreach (var f in arquivosEnviados)
        {
            var ext = Path.GetExtension(f.FileName);
            if (!TiposAceitos.TryGetValue(ext, out var contentType))
                throw new RegraNegocioException($"'{f.FileName}': só aceitamos PDF ou TXT por enquanto.");
            if (f.Length > arquivos.TamanhoMaximoBytes)
                throw new RegraNegocioException($"'{f.FileName}' passa do tamanho máximo. Divida o arquivo em partes.");

            await using var s = f.OpenReadStream();
            var caminho = await arquivos.SalvarAsync(processoId, f.FileName, s, ct);
            criados.Add(new Documento
            {
                ProcessoId = processoId,
                Nome = Path.GetFileName(f.FileName),
                Tipo = TipoDocumento.Arquivo,
                ContentType = contentType,
                CaminhoArquivo = caminho,
                Tamanho = f.Length,
                CriadoEm = DateTime.UtcNow,
            });
        }

        db.Documentos.AddRange(criados);
        await db.SaveChangesAsync(ct);
        return criados.Select(Resumo).ToList();
    }

    /// <summary>Baixa o arquivo original, ou a minuta em .txt.</summary>
    [HttpGet("api/documentos/{id:int}/conteudo")]
    public async Task<IActionResult> Baixar(int id, CancellationToken ct)
    {
        var d = await Carregar(id, ct);
        if (d.Tipo == TipoDocumento.Minuta)
            return File(Encoding.UTF8.GetBytes(d.Conteudo ?? ""), "text/plain; charset=utf-8", $"{d.Nome}.txt");
        return File(arquivos.Abrir(d.CaminhoArquivo!), d.ContentType ?? "application/octet-stream", d.Nome);
    }

    /// <summary>Texto de uma minuta gerada por agente.</summary>
    [HttpGet("api/documentos/{id:int}/minuta")]
    public async Task<DocumentoMinuta> Minuta(int id, CancellationToken ct)
    {
        var d = await Carregar(id, ct);
        if (d.Tipo != TipoDocumento.Minuta) throw new RegraNegocioException("Documento não é uma minuta.");
        return new DocumentoMinuta(d.Id, d.ProcessoId, d.Nome, d.Conteudo, d.CriadoEm);
    }

    [HttpDelete("api/documentos/{id:int}")]
    public async Task<IActionResult> Excluir(int id, CancellationToken ct)
    {
        var d = await Carregar(id, ct);
        if (d.CaminhoArquivo is not null) arquivos.Excluir(d.CaminhoArquivo);
        db.Documentos.Remove(d);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    private async Task<Documento> Carregar(int id, CancellationToken ct) =>
        await db.Documentos.FirstOrDefaultAsync(d => d.Id == id, ct)
        ?? throw new NaoEncontradoException($"Documento {id} não encontrado.");

    public static DocumentoResumo Resumo(Documento d) => new(d.Id, d.Nome, d.Tipo, d.ContentType, d.Tamanho, d.CriadoEm);
}
