using System.ComponentModel.DataAnnotations;
using Advocacia.Api.Domain;

namespace Advocacia.Api.Contracts;

// ---------- Clientes ----------

public record ClienteRequest(
    [Required, MaxLength(200)] string Nome,
    string? CpfCnpj = null,
    string? Rg = null,
    DateOnly? DataNascimento = null,
    [EmailAddress] string? Email = null,
    string? Telefone = null,
    string? WhatsApp = null,
    string? Endereco = null,
    string? Observacoes = null);

public record ClienteResumo(
    int Id, TipoPessoa Tipo, string Nome, string? CpfCnpj, string? Telefone, string? WhatsApp,
    int Processos, int DocumentosPendentes);

public record ClienteDetalhe(
    int Id, TipoPessoa Tipo, string Nome, string? CpfCnpj, string? Rg, DateOnly? DataNascimento,
    string? Email, string? Telefone, string? WhatsApp, string? Endereco, string? Observacoes, DateTime CriadoEm,
    List<ProcessoResumo> Processos, List<ItemChecklistDto> Checklist, List<AnotacaoDto> Anotacoes);

public record ItemChecklistDto(int Id, string Nome, bool Recebido, DateTime? RecebidoEm);
public record ItemChecklistRequest([Required, MaxLength(100)] string Nome);
public record MarcarItemRequest(bool Recebido);

public record AnotacaoDto(int Id, string Texto, string? Autor, DateTime CriadaEm);
public record AnotacaoRequest([Required] string Texto, string? Autor);

public record MensagemPronta(int ModeloId, string Nome, string Texto, string? LinkWhatsApp);

// ---------- Processos ----------

public record ProcessoRequest(
    [Range(1, int.MaxValue)] int ClienteId,
    [Required, MaxLength(300)] string Titulo,
    [MaxLength(30)] string? Numero,
    string? Area,
    string? Tribunal,
    string? ParteContraria,
    StatusProcesso Status = StatusProcesso.Ativo,
    string? Observacoes = null);

public record ProcessoResumo(int Id, string? Numero, string Titulo, string? Area, StatusProcesso Status, int ClienteId, string? ClienteNome);

public record ProcessoDetalhe(
    int Id, string? Numero, string Titulo, string? Area, string? Tribunal, string? ParteContraria,
    StatusProcesso Status, string? Observacoes, DateTime CriadoEm,
    int ClienteId, string? ClienteNome, List<DocumentoResumo> Documentos);

// ---------- Documentos ----------

public record DocumentoResumo(int Id, string Nome, TipoDocumento Tipo, string? ContentType, long Tamanho, DateTime CriadoEm);

public record DocumentoMinuta(int Id, int ProcessoId, string Nome, string? Conteudo, DateTime CriadoEm);

// ---------- Agentes ----------

public record AgenteRequest(
    [Required, MaxLength(100)] string Nome,
    string? Descricao,
    [Required] string Instrucoes,
    string? Modelo,
    [RegularExpression("^(low|medium|high|xhigh|max)$")] string? Esforco,
    bool Ativo = true);

public record AgenteDto(int Id, string Nome, string? Descricao, string Instrucoes, string Modelo, string Esforco, bool Ativo);

// ---------- Conversas ----------

public record NovaConversaRequest([Range(1, int.MaxValue)] int AgenteId, int? ProcessoId, string? Titulo);

public record ConversaResumo(int Id, string Titulo, int AgenteId, string? AgenteNome, int? ProcessoId, string? ProcessoTitulo, DateTime CriadaEm);

public record MensagemDto(int Id, string Papel, string Texto, DateTime CriadaEm);

public record ConversaDetalhe(
    int Id, string Titulo, int AgenteId, string? AgenteNome, int? ProcessoId, string? ProcessoTitulo,
    DateTime CriadaEm, long TokensEntrada, long TokensSaida, List<MensagemDto> Mensagens, bool Resumida = false);

/// <param name="Texto">Pergunta ou pedido do usuário.</param>
/// <param name="DocumentoIds">Documentos a anexar nesta mensagem (o agente também pode abrir outros com ferramentas).</param>
public record EnviarMensagemRequest([Required] string Texto, List<int>? DocumentoIds);

public record RespostaAgente(MensagemDto Resposta, List<string> FerramentasUsadas, long TokensEntrada, long TokensSaida, bool ContextoResumido = false);

// ---------- Equipe ----------

public record MembroRequest([Required, MaxLength(100)] string Nome, [EmailAddress] string? Email, bool Ativo = true);
public record MembroDto(int Id, string Nome, string? Email, bool Ativo);

// ---------- Atendimentos (CRM) ----------

public record AtendimentoRequest(
    [Required, MaxLength(200)] string Nome,
    string? Telefone = null,
    string? Area = null,
    string? Origem = null,
    StatusAtendimento Status = StatusAtendimento.Novo,
    string? Observacoes = null,
    int? ResponsavelId = null);

public record AtendimentoDto(
    int Id, string Nome, string? Telefone, string? Area, string? Origem, StatusAtendimento Status,
    string? Observacoes, int? ResponsavelId, string? ResponsavelNome, int? ClienteId,
    DateTime CriadoEm, DateTime AtualizadoEm);

public record MudarStatusRequest(StatusAtendimento Status);

// ---------- Agenda ----------

public record CompromissoRequest(
    [Required, MaxLength(200)] string Titulo,
    TipoCompromisso Tipo,
    DateTime Inicio,
    string? Local = null,
    string? Observacoes = null,
    int? ClienteId = null,
    int? ResponsavelId = null);

public record CompromissoDto(
    int Id, string Titulo, TipoCompromisso Tipo, DateTime Inicio, string? Local, string? Observacoes,
    int? ClienteId, string? ClienteNome, int? ResponsavelId, string? ResponsavelNome,
    bool NoGoogle = false, string? GoogleErro = null);

// ---------- Tarefas ----------

public record TarefaRequest(
    [Required, MaxLength(300)] string Titulo,
    string? Descricao = null,
    ColunaTarefa Coluna = ColunaTarefa.Hoje,
    DateOnly? Prazo = null,
    int? ResponsavelId = null,
    int? ClienteId = null);

public record TarefaDto(
    int Id, string Titulo, string? Descricao, ColunaTarefa Coluna, int Ordem, DateOnly? Prazo,
    int? ResponsavelId, string? ResponsavelNome, int? ClienteId, string? ClienteNome, DateTime? ConcluidaEm);

/// <param name="Coluna">Coluna de destino.</param>
/// <param name="Posicao">Posição dentro da coluna (0 = topo).</param>
public record MoverTarefaRequest(ColunaTarefa Coluna, int Posicao);

// ---------- Modelos de mensagem ----------

public record ModeloMensagemRequest([Required, MaxLength(100)] string Nome, [Required] string Texto);
public record ModeloMensagemDto(int Id, string Nome, string Texto);

// ---------- Pesquisa rápida e início ----------

public record ResultadoBusca(
    List<ClienteBusca> Clientes,
    List<AtendimentoDto> Atendimentos,
    List<ProcessoResumo> Processos);

public record ClienteBusca(
    int Id, string Nome, string? CpfCnpj, string? Telefone, string? WhatsApp, string? Observacoes,
    List<ProcessoResumo> Processos, string? UltimaAnotacao);

public record PainelInicio(
    List<CompromissoDto> CompromissosHoje,
    List<CompromissoDto> ProximosCompromissos,
    List<TarefaDto> TarefasHoje,
    Dictionary<StatusAtendimento, int> AtendimentosPorStatus,
    int ClientesComDocumentosPendentes);

// ---------- Paginação ----------

public record Pagina<T>(List<T> Itens, int Numero, int Tamanho, int Total);

// ---------- Andamentos (DataJud) ----------

public record MovimentacaoDto(int Id, DateTime DataHora, string Nome, string? Complemento, string? Grau, bool Nova);

public record AndamentosDto(
    int ProcessoId, string? Numero, string? TribunalDataJud, bool NumeroValido,
    string? ClasseJudicial, string? OrgaoJulgador, DateTime? ConsultadoEm, string? Erro,
    int Total, int Novas, List<MovimentacaoDto> Itens);

public record ResultadoConsultaDto(int Novas, string? Erro, AndamentosDto Andamentos);

public record ProcessoComNovidade(
    int ProcessoId, string Titulo, string? Numero, string ClienteNome, int Novas, string UltimaNome, DateTime UltimaData);

public record ConsultaGeralDto(int Processos, int Novas, int ComErro);

// ---------- Integrações ----------

public record IntegracoesDto(DataJudSituacao DataJud, GoogleAgendaSituacao GoogleAgenda);

public record DataJudSituacao(
    bool ConsultaAutomatica, int HoraConsulta, int ProcessosMonitorados, int ProcessosSemNumero, int ComErro, DateTime? UltimaConsulta);

public record GoogleAgendaSituacao(
    bool Configurado, string? CalendarioId, string? EmailContaServico, int Pendentes, string? UltimoErro);

public record TesteGoogleDto(string NomeAgenda, int Marcados, int Enviados, int Recebidos);

// ---------- Cobranças ----------

public record CobrancaRequest(
    int ClienteId,
    [Required, MaxLength(300)] string Descricao,
    [Range(0.01, 100_000_000)] decimal ValorTotal,
    [Range(1, 360)] int Parcelas = 1,
    DateOnly? PrimeiroVencimento = null,
    List<int>? ProcessoIds = null,
    string? Observacoes = null);

public record PagamentoRequest(
    [Range(0.01, 100_000_000)] decimal Valor,
    DateOnly? Data = null,
    [MaxLength(40)] string? Forma = null,
    [MaxLength(500)] string? Observacao = null);

/// <param name="Situacao">EmDia, Atrasada ou Quitada.</param>
public record CobrancaResumo(
    int Id, int ClienteId, string ClienteNome, string Descricao, decimal ValorTotal, int Parcelas, decimal ValorParcela,
    decimal Pago, decimal Saldo, int ParcelasPagas, int ParcelasAtrasadas, decimal ValorAtrasado,
    DateOnly? ProximoVencimento, decimal? ProximoValor, string Situacao, List<string> Processos);

public record CobrancaTotais(decimal AReceber, decimal Atrasado, decimal RecebidoNoMes, int Atrasadas);

public record ListaCobrancas(List<CobrancaResumo> Itens, CobrancaTotais Totais);

public record ProcessoCobranca(int Id, string Titulo, string? Numero);

public record PagamentoDto(int Id, DateOnly Data, decimal Valor, string? Forma, string? Observacao, string? UsuarioNome);

public record CobrancaDetalhe(
    CobrancaResumo Resumo, DateOnly? PrimeiroVencimento, string? Observacoes,
    List<ProcessoCobranca> Processos, List<Parcela> ListaParcelas, List<PagamentoDto> Pagamentos);
