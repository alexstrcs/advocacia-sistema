namespace Advocacia.Api.Domain;

public enum TipoPessoa { Fisica, Juridica }

public enum StatusProcesso { Ativo, AguardandoCliente, AguardandoParteContraria, Suspenso, Arquivado, Encerrado }

public enum TipoDocumento
{
    /// <summary>Arquivo enviado (PDF, TXT).</summary>
    Arquivo,
    /// <summary>Texto gerado por um agente e salvo como rascunho.</summary>
    Minuta,
}

public class Cliente
{
    public int Id { get; set; }
    public TipoPessoa Tipo { get; set; }
    public required string Nome { get; set; }
    /// <summary>Nome sem acentos e em minúsculas, para a busca.</summary>
    public string NomeBusca { get; set; } = "";
    /// <summary>Somente dígitos. Opcional: o cliente pode ser cadastrado antes de mandar os documentos.</summary>
    public string? CpfCnpj { get; set; }
    public string? Rg { get; set; }
    public DateOnly? DataNascimento { get; set; }
    public string? Email { get; set; }
    public string? Telefone { get; set; }
    /// <summary>Somente dígitos, com DDD.</summary>
    public string? WhatsApp { get; set; }
    public string? Endereco { get; set; }
    public string? Observacoes { get; set; }
    public DateTime CriadoEm { get; set; }

    public List<Processo> Processos { get; set; } = [];
    public List<ItemChecklist> Checklist { get; set; } = [];
    public List<Anotacao> Anotacoes { get; set; } = [];
}

public class Processo
{
    public int Id { get; set; }
    public int ClienteId { get; set; }
    public Cliente? Cliente { get; set; }
    /// <summary>Número CNJ (NNNNNNN-DD.AAAA.J.TR.OOOO) ou interno.</summary>
    public string? Numero { get; set; }
    public required string Titulo { get; set; }
    public string? Area { get; set; }
    public string? Tribunal { get; set; }
    public string? ParteContraria { get; set; }
    public StatusProcesso Status { get; set; } = StatusProcesso.Ativo;
    public string? Observacoes { get; set; }
    public DateTime CriadoEm { get; set; }

    // Dados vindos do DataJud (CNJ)
    public string? ClasseJudicial { get; set; }
    public string? OrgaoJulgador { get; set; }
    /// <summary>Última vez que o DataJud foi consultado (UTC).</summary>
    public DateTime? DataJudConsultadoEm { get; set; }
    /// <summary>Erro da última consulta, se houve.</summary>
    public string? DataJudErro { get; set; }

    public List<Documento> Documentos { get; set; } = [];
    public List<Movimentacao> Movimentacoes { get; set; } = [];
}

/// <summary>Andamento do processo trazido do DataJud.</summary>
public class Movimentacao
{
    public int Id { get; set; }
    public int ProcessoId { get; set; }
    public Processo? Processo { get; set; }
    /// <summary>Data e hora do andamento (UTC).</summary>
    public DateTime DataHora { get; set; }
    public required string Nome { get; set; }
    public string? Complemento { get; set; }
    public int Codigo { get; set; }
    /// <summary>G1, G2, JE, TR...</summary>
    public string? Grau { get; set; }
    /// <summary>Identifica o andamento para não importar duas vezes.</summary>
    public required string Chave { get; set; }
    /// <summary>Falso enquanto ninguém abriu o processo depois que o andamento chegou.</summary>
    public bool Lida { get; set; }
    public DateTime ImportadaEm { get; set; }
}

public class Documento
{
    public int Id { get; set; }
    public int ProcessoId { get; set; }
    public Processo? Processo { get; set; }
    public required string Nome { get; set; }
    public TipoDocumento Tipo { get; set; }
    public string? ContentType { get; set; }
    /// <summary>Caminho relativo à pasta de armazenamento (arquivos enviados).</summary>
    public string? CaminhoArquivo { get; set; }
    /// <summary>Conteúdo em texto (minutas).</summary>
    public string? Conteudo { get; set; }
    public long Tamanho { get; set; }
    /// <summary>Id do arquivo na Files API da Anthropic, enviado na primeira leitura.</summary>
    public string? AnthropicFileId { get; set; }
    public DateTime CriadoEm { get; set; }
}

public class Agente
{
    public int Id { get; set; }
    public required string Nome { get; set; }
    public string? Descricao { get; set; }
    /// <summary>Instruções do agente (vão no prompt de sistema).</summary>
    public required string Instrucoes { get; set; }
    public string Modelo { get; set; } = "claude-opus-5-5";
    /// <summary>low, medium, high, xhigh ou max.</summary>
    public string Esforco { get; set; } = "medium";
    public bool Ativo { get; set; } = true;
    public DateTime CriadoEm { get; set; }
    /// <summary>Identifica um agente padrão do sistema (null para agentes criados pelo escritório).</summary>
    public string? Chave { get; set; }
    /// <summary>Versão das instruções padrão aplicada; agentes personalizados não são atualizados.</summary>
    public int VersaoPadrao { get; set; }
    /// <summary>Verdadeiro quando o escritório editou o agente: as atualizações do sistema não mexem nele.</summary>
    public bool Personalizado { get; set; }
    /// <summary>Ferramentas liberadas, separadas por vírgula (null = todas).</summary>
    public string? Ferramentas { get; set; }
}

public class Conversa
{
    public int Id { get; set; }
    public int AgenteId { get; set; }
    public Agente? Agente { get; set; }
    public int? ProcessoId { get; set; }
    public Processo? Processo { get; set; }
    public required string Titulo { get; set; }
    /// <summary>Cópia das instruções e do modelo do agente na criação: editar o agente não muda conversas em andamento.</summary>
    public required string InstrucoesSistema { get; set; }
    public required string Modelo { get; set; }
    public required string Esforco { get; set; }
    public DateTime CriadaEm { get; set; }
    public long TokensEntrada { get; set; }
    public long TokensSaida { get; set; }
    /// <summary>Ferramentas liberadas (cópia do agente; null = todas).</summary>
    public string? Ferramentas { get; set; }
    /// <summary>Resumo do começo da conversa, usado no lugar das mensagens antigas para o contexto não crescer sem limite.</summary>
    public string? Resumo { get; set; }
    /// <summary>Mensagens com Id até este valor já estão no resumo e não são mais enviadas ao modelo.</summary>
    public int? ResumoAteMensagemId { get; set; }
    public int? UsuarioId { get; set; }

    public List<Mensagem> Mensagens { get; set; } = [];
}

public class Mensagem
{
    public int Id { get; set; }
    public int ConversaId { get; set; }
    /// <summary>"user" ou "assistant".</summary>
    public required string Papel { get; set; }
    /// <summary>Blocos de conteúdo no formato da API, em JSON. Reenviados sem alteração.</summary>
    public required string ConteudoJson { get; set; }
    /// <summary>Texto para mostrar na tela; null para mensagens internas (resultados de ferramentas).</summary>
    public string? TextoExibicao { get; set; }
    public DateTime CriadaEm { get; set; }
}
