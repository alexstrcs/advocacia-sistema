using System.Globalization;
using Advocacia.Api.Contracts;
using Advocacia.Api.Data;
using Advocacia.Api.Domain;
using Advocacia.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Advocacia.Api.Controllers;

[ApiController]
[Route("api/clientes")]
public class ClientesController(AppDbContext db, TimeProvider relogio) : ControllerBase
{
    /// <summary>Lista clientes, com busca por nome, CPF/CNPJ, telefone ou e-mail.</summary>
    [HttpGet]
    public async Task<Pagina<ClienteResumo>> Listar(string? busca, bool? pendentes, int pagina = 1, int tamanho = 20, CancellationToken ct = default)
    {
        (pagina, tamanho) = (Math.Max(1, pagina), Math.Clamp(tamanho, 1, 200));
        var q = Filtrar(db.Clientes.AsNoTracking(), busca);
        if (pendentes == true) q = q.Where(c => c.Checklist.Any(i => !i.Recebido));

        var total = await q.CountAsync(ct);
        var itens = await q.OrderBy(c => c.Nome).Skip((pagina - 1) * tamanho).Take(tamanho)
            .Select(c => new ClienteResumo(c.Id, c.Tipo, c.Nome, c.CpfCnpj, c.Telefone, c.WhatsApp,
                c.Processos.Count, c.Checklist.Count(i => !i.Recebido)))
            .ToListAsync(ct);
        return new Pagina<ClienteResumo>(itens, pagina, tamanho, total);
    }

    /// <summary>Filtro de busca compartilhado com a pesquisa rápida.</summary>
    public static IQueryable<Cliente> Filtrar(IQueryable<Cliente> q, string? busca)
    {
        if (string.IsNullOrWhiteSpace(busca)) return q;
        var digitos = CpfCnpj.SomenteDigitos(busca);
        var padrao = $"%{busca.Trim()}%";
        var padraoNome = $"%{TextoBusca.Normalizar(busca)}%";
        return q.Where(c => EF.Functions.Like(c.NomeBusca, padraoNome) || (c.Email != null && EF.Functions.Like(c.Email, padrao))
                            || (digitos.Length >= 3 && ((c.CpfCnpj != null && c.CpfCnpj.Contains(digitos))
                                                        || (c.Telefone != null && c.Telefone.Contains(digitos))
                                                        || (c.WhatsApp != null && c.WhatsApp.Contains(digitos)))));
    }

    [HttpGet("{id:int}")]
    public async Task<ClienteDetalhe> Obter(int id, CancellationToken ct) => Mapear(await Carregar(id, ct, rastrear: false));

    /// <summary>Cria o cliente já com o checklist padrão de documentos.</summary>
    [HttpPost]
    public async Task<ActionResult<ClienteDetalhe>> Criar(ClienteRequest req, CancellationToken ct)
    {
        var c = await NovoClienteAsync(db, req, relogio, ct);
        await db.SaveChangesAsync(ct);
        return CreatedAtAction(nameof(Obter), new { id = c.Id }, Mapear(c));
    }

    /// <summary>Usado também ao converter um atendimento em cliente.</summary>
    public static async Task<Cliente> NovoClienteAsync(AppDbContext db, ClienteRequest req, TimeProvider relogio, CancellationToken ct)
    {
        var c = new Cliente { Nome = "", CriadoEm = relogio.GetUtcNow().UtcDateTime };
        await Aplicar(db, c, req, ct);
        c.Checklist = ChecklistPadrao.Itens.Select((n, i) => new ItemChecklist { Nome = n, Ordem = i }).ToList();
        db.Clientes.Add(c);
        return c;
    }

    [HttpPut("{id:int}")]
    public async Task<ClienteDetalhe> Atualizar(int id, ClienteRequest req, CancellationToken ct)
    {
        var c = await Carregar(id, ct);
        await Aplicar(db, c, req, ct);
        await db.SaveChangesAsync(ct);
        return Mapear(c);
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Excluir(int id, CancellationToken ct)
    {
        var c = await Carregar(id, ct);
        if (c.Processos.Count > 0)
            throw new RegraNegocioException("Cliente tem processos cadastrados. Exclua ou transfira os processos antes.");
        if (await db.Cobrancas.AnyAsync(x => x.ClienteId == id, ct))
            throw new RegraNegocioException("Cliente tem cobranças cadastradas. Exclua as cobranças antes.");
        db.Clientes.Remove(c);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    // ---------- checklist de documentos ----------

    [HttpPost("{id:int}/checklist")]
    public async Task<ItemChecklistDto> AdicionarItem(int id, ItemChecklistRequest req, CancellationToken ct)
    {
        var c = await Carregar(id, ct);
        var item = new ItemChecklist { ClienteId = id, Nome = req.Nome.Trim(), Ordem = c.Checklist.Count == 0 ? 0 : c.Checklist.Max(i => i.Ordem) + 1 };
        db.Checklist.Add(item);
        await db.SaveChangesAsync(ct);
        return Item(item);
    }

    [HttpPut("{id:int}/checklist/{itemId:int}")]
    public async Task<ItemChecklistDto> MarcarItem(int id, int itemId, MarcarItemRequest req, CancellationToken ct)
    {
        var item = await db.Checklist.FirstOrDefaultAsync(i => i.Id == itemId && i.ClienteId == id, ct)
                   ?? throw new NaoEncontradoException("Item do checklist não encontrado.");
        item.Recebido = req.Recebido;
        item.RecebidoEm = req.Recebido ? relogio.GetUtcNow().UtcDateTime : null;
        await db.SaveChangesAsync(ct);
        return Item(item);
    }

    [HttpDelete("{id:int}/checklist/{itemId:int}")]
    public async Task<IActionResult> RemoverItem(int id, int itemId, CancellationToken ct)
    {
        var item = await db.Checklist.FirstOrDefaultAsync(i => i.Id == itemId && i.ClienteId == id, ct)
                   ?? throw new NaoEncontradoException("Item do checklist não encontrado.");
        db.Checklist.Remove(item);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    // ---------- anotações ----------

    [HttpPost("{id:int}/anotacoes")]
    public async Task<AnotacaoDto> Anotar(int id, AnotacaoRequest req, CancellationToken ct)
    {
        if (!await db.Clientes.AnyAsync(c => c.Id == id, ct)) throw new NaoEncontradoException($"Cliente {id} não encontrado.");
        var a = new Anotacao { ClienteId = id, Texto = req.Texto.Trim(), Autor = User.Identity?.Name ?? Vazio(req.Autor), CriadaEm = relogio.GetUtcNow().UtcDateTime };
        db.Anotacoes.Add(a);
        await db.SaveChangesAsync(ct);
        return new AnotacaoDto(a.Id, a.Texto, a.Autor, a.CriadaEm);
    }

    [HttpDelete("{id:int}/anotacoes/{anotacaoId:int}")]
    public async Task<IActionResult> ExcluirAnotacao(int id, int anotacaoId, CancellationToken ct)
    {
        var a = await db.Anotacoes.FirstOrDefaultAsync(x => x.Id == anotacaoId && x.ClienteId == id, ct)
                ?? throw new NaoEncontradoException("Anotação não encontrada.");
        db.Anotacoes.Remove(a);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    // ---------- mensagens prontas para WhatsApp ----------

    /// <summary>Modelos de mensagem já preenchidos com os dados do cliente, com link do WhatsApp.</summary>
    [HttpGet("{id:int}/mensagens")]
    public async Task<List<MensagemPronta>> Mensagens(int id, CancellationToken ct)
    {
        var c = await Carregar(id, ct, rastrear: false);
        var agora = relogio.Agora();
        var proximo = await db.Compromissos.AsNoTracking()
            .Where(x => x.ClienteId == id && x.Inicio >= agora).OrderBy(x => x.Inicio).FirstOrDefaultAsync(ct);
        var modelos = await db.ModelosMensagem.AsNoTracking().OrderBy(m => m.Ordem).ThenBy(m => m.Id).ToListAsync(ct);

        var pendentes = c.Checklist.Where(i => !i.Recebido).OrderBy(i => i.Ordem).Select(i => i.Nome).ToList();
        var listaPendentes = pendentes.Count switch
        {
            0 => "[nenhum documento pendente]",
            1 => pendentes[0],
            _ => string.Join(", ", pendentes[..^1]) + " e " + pendentes[^1],
        };
        var pt = new CultureInfo("pt-BR");
        var textoProximo = proximo is null
            ? "[data e hora]"
            : $"no dia {proximo.Inicio.ToString("dd/MM (dddd)", pt)}, às {proximo.Inicio:HH\\:mm}{(proximo.Local is null ? "" : $", em {proximo.Local}")}";

        var numero = Whats(c);
        return modelos.Select(m =>
        {
            var texto = m.Texto
                .Replace("{primeiro_nome}", c.Nome.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0])
                .Replace("{nome}", c.Nome)
                .Replace("{documentos_pendentes}", listaPendentes)
                .Replace("{proximo_compromisso}", textoProximo);
            var link = numero is null ? null : $"https://wa.me/{numero}?text={Uri.EscapeDataString(texto)}";
            return new MensagemPronta(m.Id, m.Nome, texto, link);
        }).ToList();
    }

    /// <summary>Número no formato internacional (55 + DDD + número) para o link wa.me.</summary>
    private static string? Whats(Cliente c)
    {
        var d = CpfCnpj.SomenteDigitos(c.WhatsApp ?? c.Telefone ?? "");
        if (d.Length is 10 or 11) return "55" + d;
        if (d.Length is 12 or 13 && d.StartsWith("55")) return d;
        return null;
    }

    // ---------- auxiliares ----------

    private async Task<Cliente> Carregar(int id, CancellationToken ct, bool rastrear = true)
    {
        var q = db.Clientes.Include(x => x.Processos).Include(x => x.Checklist).Include(x => x.Anotacoes).AsSplitQuery();
        if (!rastrear) q = q.AsNoTracking();
        return await q.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NaoEncontradoException($"Cliente {id} não encontrado.");
    }

    private static async Task Aplicar(AppDbContext db, Cliente c, ClienteRequest req, CancellationToken ct)
    {
        string? doc = null;
        if (!string.IsNullOrWhiteSpace(req.CpfCnpj))
        {
            if (!CpfCnpj.Valido(req.CpfCnpj)) throw new RegraNegocioException("CPF/CNPJ inválido.");
            doc = CpfCnpj.SomenteDigitos(req.CpfCnpj);
            if (await db.Clientes.AnyAsync(x => x.CpfCnpj == doc && x.Id != c.Id, ct))
                throw new DuplicadoException("Já existe um cliente com este CPF/CNPJ.");
        }

        c.Nome = req.Nome.Trim();
        c.NomeBusca = TextoBusca.Normalizar(c.Nome);
        c.CpfCnpj = doc;
        c.Tipo = doc is null ? TipoPessoa.Fisica : CpfCnpj.TipoDe(doc);
        c.Rg = Vazio(req.Rg);
        c.DataNascimento = req.DataNascimento;
        c.Email = Vazio(req.Email);
        c.Telefone = Telefone(req.Telefone);
        c.WhatsApp = Telefone(req.WhatsApp);
        c.Endereco = Vazio(req.Endereco);
        c.Observacoes = Vazio(req.Observacoes);
    }

    private static string? Vazio(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    /// <summary>Guarda telefones só com dígitos, para a busca e o link do WhatsApp funcionarem.</summary>
    public static string? Telefone(string? s)
    {
        var d = CpfCnpj.SomenteDigitos(s ?? "");
        return d.Length == 0 ? null : d;
    }

    private static ItemChecklistDto Item(ItemChecklist i) => new(i.Id, i.Nome, i.Recebido, i.RecebidoEm);

    private static ClienteDetalhe Mapear(Cliente c) => new(
        c.Id, c.Tipo, c.Nome, c.CpfCnpj, c.Rg, c.DataNascimento, c.Email, c.Telefone, c.WhatsApp,
        c.Endereco, c.Observacoes, c.CriadoEm,
        c.Processos.OrderBy(p => p.Titulo)
            .Select(p => new ProcessoResumo(p.Id, p.Numero, p.Titulo, p.Area, p.Status, c.Id, c.Nome)).ToList(),
        c.Checklist.OrderBy(i => i.Ordem).ThenBy(i => i.Id).Select(Item).ToList(),
        c.Anotacoes.OrderByDescending(a => a.CriadaEm).Select(a => new AnotacaoDto(a.Id, a.Texto, a.Autor, a.CriadaEm)).ToList());
}
