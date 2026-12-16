namespace Advocacia.Api.Domain;

/// <summary>Pessoa da equipe (responsável por atendimentos, compromissos e tarefas).</summary>
public class MembroEquipe
{
    public int Id { get; set; }
    public required string Nome { get; set; }
    public string? Email { get; set; }
    public bool Ativo { get; set; } = true;
}

// ---------- CRM ----------

public enum StatusAtendimento { Novo, AguardandoDocumentos, PropostaEnviada, ClienteFechado, NaoFechou }

/// <summary>Contato de quem procurou o escritório (lead). Vira cliente quando fecha.</summary>
public class Atendimento
{
    public int Id { get; set; }
    public required string Nome { get; set; }
    /// <summary>Nome sem acentos e em minúsculas, para a busca.</summary>
    public string NomeBusca { get; set; } = "";
    public string? Telefone { get; set; }
    /// <summary>Previdenciário, Trabalhista, Penal...</summary>
    public string? Area { get; set; }
    /// <summary>Google, Instagram, Indicação...</summary>
    public string? Origem { get; set; }
    public StatusAtendimento Status { get; set; } = StatusAtendimento.Novo;
    public string? Observacoes { get; set; }
    public int? ResponsavelId { get; set; }
    public MembroEquipe? Responsavel { get; set; }
    /// <summary>Cliente gerado quando o atendimento fechou.</summary>
    public int? ClienteId { get; set; }
    public Cliente? Cliente { get; set; }
    public DateTime CriadoEm { get; set; }
    public DateTime AtualizadoEm { get; set; }
}

// ---------- Agenda ----------

public enum TipoCompromisso { Audiencia, Pericia, Reuniao, Retorno, Prazo, Outro }

public class Compromisso
{
    public int Id { get; set; }
    public required string Titulo { get; set; }
    public TipoCompromisso Tipo { get; set; }
    /// <summary>Data e hora no horário de Brasília (sem fuso).</summary>
    public DateTime Inicio { get; set; }
    public string? Local { get; set; }
    public string? Observacoes { get; set; }
    public int? ClienteId { get; set; }
    public Cliente? Cliente { get; set; }
    public int? ResponsavelId { get; set; }
    public MembroEquipe? Responsavel { get; set; }
    public DateTime CriadoEm { get; set; }

    // Google Agenda
    public string? GoogleEventoId { get; set; }
    /// <summary>Falso quando a última alteração ainda não foi enviada ao Google Agenda.</summary>
    public bool GoogleSincronizado { get; set; }
    public string? GoogleErro { get; set; }
    /// <summary>Marcado direto no Google Agenda e trazido para cá. Se apagarem lá, sai daqui também.</summary>
    public bool CriadoNoGoogle { get; set; }
}

/// <summary>Evento que precisa ser apagado no Google Agenda (o compromisso já foi excluído aqui).</summary>
public class ExclusaoGooglePendente
{
    public int Id { get; set; }
    public required string GoogleEventoId { get; set; }
    public DateTime CriadaEm { get; set; }
}

// ---------- Tarefas ----------

public enum ColunaTarefa { Hoje, EstaSemana, MaisTarde, Feito }

public class Tarefa
{
    public int Id { get; set; }
    public required string Titulo { get; set; }
    public string? Descricao { get; set; }
    public ColunaTarefa Coluna { get; set; } = ColunaTarefa.Hoje;
    public int Ordem { get; set; }
    public DateOnly? Prazo { get; set; }
    public int? ResponsavelId { get; set; }
    public MembroEquipe? Responsavel { get; set; }
    public int? ClienteId { get; set; }
    public Cliente? Cliente { get; set; }
    public DateTime CriadaEm { get; set; }
    public DateTime? ConcluidaEm { get; set; }
}

// ---------- Junto do cliente ----------

public class ItemChecklist
{
    public int Id { get; set; }
    public int ClienteId { get; set; }
    public required string Nome { get; set; }
    public bool Recebido { get; set; }
    public DateTime? RecebidoEm { get; set; }
    public int Ordem { get; set; }
}

public class Anotacao
{
    public int Id { get; set; }
    public int ClienteId { get; set; }
    public required string Texto { get; set; }
    public string? Autor { get; set; }
    public DateTime CriadaEm { get; set; }
}

/// <summary>Modelo de mensagem para copiar e mandar no WhatsApp. Aceita {nome}, {primeiro_nome} e {documentos_pendentes}.</summary>
public class ModeloMensagem
{
    public int Id { get; set; }
    public required string Nome { get; set; }
    public required string Texto { get; set; }
    public int Ordem { get; set; }
}
