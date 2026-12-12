using System.Text.Json;
using Advocacia.Api.Data;
using Advocacia.Api.Domain;
using Anthropic.Models.Beta.Messages;
using Microsoft.EntityFrameworkCore;

namespace Advocacia.Api.Services.Claude;

public record ResultadoFerramenta(List<JsonElement> Conteudo, bool Erro);

/// <summary>
/// Ferramentas que os agentes podem usar para consultar o sistema. Só leitura,
/// com uma exceção: salvar_minuta, que grava um rascunho (nunca altera cadastros).
/// </summary>
public class FerramentasAgente(AppDbContext db, DocumentosClaude documentos)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = false };

    public static IReadOnlyList<BetaToolUnion> Definicoes { get; } =
    [
        Ferramenta("buscar_clientes",
            "Busca clientes do escritório por nome, CPF/CNPJ ou e-mail. Devolve até 20 resultados com id.",
            new() { ["termo"] = Prop("string", "Parte do nome, CPF/CNPJ ou e-mail") },
            ["termo"]),
        Ferramenta("obter_cliente",
            "Dados cadastrais completos de um cliente: processos, documentos recebidos e pendentes, anotações e próximos compromissos.",
            new() { ["cliente_id"] = Prop("integer", "Id do cliente") },
            ["cliente_id"]),
        Ferramenta("buscar_processos",
            "Busca processos por título, número, parte contrária ou nome do cliente. Pode filtrar por cliente.",
            new()
            {
                ["termo"] = Prop("string", "Texto a procurar (opcional)"),
                ["cliente_id"] = Prop("integer", "Filtra pelos processos deste cliente (opcional)"),
            },
            []),
        Ferramenta("obter_processo",
            "Dados de um processo (partes, tribunal, status, observações, últimos andamentos do DataJud) e a lista dos documentos anexados, com id.",
            new() { ["processo_id"] = Prop("integer", "Id do processo") },
            ["processo_id"]),
        Ferramenta("ler_documento",
            "Abre um documento do processo (PDF, texto ou minuta) para leitura. Use o id que obter_processo devolve.",
            new() { ["documento_id"] = Prop("integer", "Id do documento") },
            ["documento_id"]),
        Ferramenta("salvar_minuta",
            "Salva um texto elaborado (petição, notificação, parecer, contrato) como minuta no processo, para revisão do advogado.",
            new()
            {
                ["processo_id"] = Prop("integer", "Id do processo"),
                ["titulo"] = Prop("string", "Nome da minuta, ex.: 'Contestação - rascunho'"),
                ["conteudo"] = Prop("string", "Texto completo da minuta"),
            },
            ["processo_id", "titulo", "conteudo"]),
    ];

    public async Task<ResultadoFerramenta> ExecutarAsync(string nome, IReadOnlyDictionary<string, JsonElement> entrada, CancellationToken ct)
    {
        try
        {
            return nome switch
            {
                "buscar_clientes" => Ok(await BuscarClientes(Texto(entrada, "termo")!, ct)),
                "obter_cliente" => Ok(await ObterCliente(Inteiro(entrada, "cliente_id")!.Value, ct)),
                "buscar_processos" => Ok(await BuscarProcessos(Texto(entrada, "termo"), Inteiro(entrada, "cliente_id"), ct)),
                "obter_processo" => Ok(await ObterProcesso(Inteiro(entrada, "processo_id")!.Value, ct)),
                "ler_documento" => await LerDocumento(Inteiro(entrada, "documento_id")!.Value, ct),
                "salvar_minuta" => Ok(await SalvarMinuta(
                    Inteiro(entrada, "processo_id")!.Value, Texto(entrada, "titulo")!, Texto(entrada, "conteudo")!, ct)),
                _ => Falha($"Ferramenta desconhecida: {nome}"),
            };
        }
        catch (NaoEncontradoException ex)
        {
            return Falha(ex.Message);
        }
        catch (Exception ex) when (ex is KeyNotFoundException or InvalidOperationException or FormatException or NullReferenceException)
        {
            return Falha($"Parâmetros inválidos para {nome}: {ex.Message}");
        }
    }

    private async Task<object> BuscarClientes(string termo, CancellationToken ct) =>
        await Controllers.ClientesController.Filtrar(db.Clientes.AsNoTracking(), termo)
            .OrderBy(c => c.Nome).Take(20)
            .Select(c => new { c.Id, c.Nome, c.CpfCnpj, Tipo = c.Tipo.ToString(), c.Telefone, c.WhatsApp })
            .ToListAsync(ct);

    private async Task<object> ObterCliente(int id, CancellationToken ct)
    {
        var c = await db.Clientes.AsNoTracking().Include(x => x.Processos).Include(x => x.Checklist).Include(x => x.Anotacoes)
                    .AsSplitQuery().FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NaoEncontradoException($"Cliente {id} não encontrado.");
        var agora = DateTime.UtcNow.AddHours(-3);
        var agenda = await db.Compromissos.AsNoTracking().Where(x => x.ClienteId == id && x.Inicio >= agora.Date)
            .OrderBy(x => x.Inicio).Take(10)
            .Select(x => new { x.Titulo, Tipo = x.Tipo.ToString(), Quando = x.Inicio.ToString("dd/MM/yyyy HH:mm"), x.Local })
            .ToListAsync(ct);
        return new
        {
            c.Id, c.Nome, c.CpfCnpj, c.Rg, c.DataNascimento, Tipo = c.Tipo.ToString(), c.Email, c.Telefone, c.WhatsApp,
            c.Endereco, c.Observacoes,
            Processos = c.Processos.Select(p => new { p.Id, p.Numero, p.Titulo, p.Area, Status = p.Status.ToString() }),
            DocumentosRecebidos = c.Checklist.Where(i => i.Recebido).Select(i => i.Nome),
            DocumentosPendentes = c.Checklist.Where(i => !i.Recebido).Select(i => i.Nome),
            Anotacoes = c.Anotacoes.OrderByDescending(a => a.CriadaEm).Take(30)
                .Select(a => new { Data = a.CriadaEm.AddHours(-3).ToString("dd/MM/yyyy HH:mm"), a.Autor, a.Texto }),
            ProximosCompromissos = agenda,
        };
    }

    private async Task<object> BuscarProcessos(string? termo, int? clienteId, CancellationToken ct)
    {
        var q = db.Processos.AsNoTracking();
        if (clienteId is not null) q = q.Where(p => p.ClienteId == clienteId);
        if (!string.IsNullOrWhiteSpace(termo))
        {
            var padrao = $"%{termo}%";
            q = q.Where(p => EF.Functions.Like(p.Titulo, padrao) || (p.Numero != null && EF.Functions.Like(p.Numero, padrao))
                             || (p.ParteContraria != null && EF.Functions.Like(p.ParteContraria, padrao))
                             || EF.Functions.Like(p.Cliente!.Nome, padrao));
        }
        return await q.OrderByDescending(p => p.CriadoEm).Take(20)
            .Select(p => new { p.Id, p.Numero, p.Titulo, p.Area, Status = p.Status.ToString(), p.ClienteId, Cliente = p.Cliente!.Nome })
            .ToListAsync(ct);
    }

    private async Task<object> ObterProcesso(int id, CancellationToken ct)
    {
        var p = await db.Processos.AsNoTracking().Include(x => x.Cliente).Include(x => x.Documentos)
                    .FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NaoEncontradoException($"Processo {id} não encontrado.");
        var andamentos = await db.Movimentacoes.AsNoTracking().Where(m => m.ProcessoId == id)
            .OrderByDescending(m => m.DataHora).Take(20)
            .Select(m => new { Data = m.DataHora.AddHours(-3).ToString("dd/MM/yyyy"), m.Nome, m.Complemento, m.Grau })
            .ToListAsync(ct);
        return new
        {
            p.Id, p.Numero, p.Titulo, p.Area, p.Tribunal, p.ParteContraria, Status = p.Status.ToString(), p.Observacoes,
            p.ClasseJudicial, p.OrgaoJulgador,
            UltimosAndamentosDataJud = andamentos,
            Cliente = new { p.Cliente!.Id, p.Cliente.Nome, p.Cliente.CpfCnpj },
            Documentos = p.Documentos.OrderBy(d => d.CriadoEm)
                .Select(d => new { d.Id, d.Nome, Tipo = d.Tipo.ToString(), EnviadoEm = d.CriadoEm.ToString("dd/MM/yyyy") }),
        };
    }

    private async Task<ResultadoFerramenta> LerDocumento(int id, CancellationToken ct)
    {
        var d = await db.Documentos.FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NaoEncontradoException($"Documento {id} não encontrado.");
        return new ResultadoFerramenta([await documentos.BlocoAsync(d, ct)], false);
    }

    private async Task<object> SalvarMinuta(int processoId, string titulo, string conteudo, CancellationToken ct)
    {
        if (!await db.Processos.AnyAsync(p => p.Id == processoId, ct))
            throw new NaoEncontradoException($"Processo {processoId} não encontrado.");
        var d = new Documento
        {
            ProcessoId = processoId,
            Nome = titulo.Length > 250 ? titulo[..250] : titulo,
            Tipo = TipoDocumento.Minuta,
            ContentType = "text/plain",
            Conteudo = conteudo,
            Tamanho = conteudo.Length,
            CriadoEm = DateTime.UtcNow,
        };
        db.Documentos.Add(d);
        await db.SaveChangesAsync(ct);
        return new { Salvo = true, DocumentoId = d.Id, Mensagem = "Minuta salva no processo para revisão." };
    }

    // ---------- auxiliares ----------

    private static ResultadoFerramenta Ok(object dados) =>
        new([Blocos.Texto(JsonSerializer.Serialize(dados, Json))], false);

    private static ResultadoFerramenta Falha(string mensagem) => new([Blocos.Texto(mensagem)], true);

    private static string? Texto(IReadOnlyDictionary<string, JsonElement> e, string chave) =>
        e.TryGetValue(chave, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static int? Inteiro(IReadOnlyDictionary<string, JsonElement> e, string chave)
    {
        if (!e.TryGetValue(chave, out var v)) return null;
        return v.ValueKind switch
        {
            JsonValueKind.Number => v.GetInt32(),
            JsonValueKind.String when int.TryParse(v.GetString(), out var n) => n,
            _ => null,
        };
    }

    private static JsonElement Prop(string tipo, string descricao) =>
        JsonSerializer.SerializeToElement(new { type = tipo, description = descricao });

    private static BetaToolUnion Ferramenta(string nome, string descricao, Dictionary<string, JsonElement> props, List<string> obrigatorios) =>
        new BetaTool
        {
            Name = nome,
            Description = descricao,
            InputSchema = new() { Properties = props, Required = obrigatorios },
        };
}
