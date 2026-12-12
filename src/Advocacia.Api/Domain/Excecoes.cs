namespace Advocacia.Api.Domain;

/// <summary>Registro não encontrado (404).</summary>
public class NaoEncontradoException(string mensagem) : Exception(mensagem);

/// <summary>Regra de negócio violada (422).</summary>
public class RegraNegocioException(string mensagem) : Exception(mensagem);

/// <summary>Registro duplicado (409).</summary>
public class DuplicadoException(string mensagem) : Exception(mensagem);

/// <summary>Claude não configurado ou indisponível (503).</summary>
public class ClaudeIndisponivelException(string mensagem) : Exception(mensagem);

/// <summary>Login recusado (401).</summary>
public class NaoAutorizadoException(string mensagem) : Exception(mensagem);

/// <summary>Franquia mensal de IA esgotada (402).</summary>
public class FranquiaIaEsgotadaException(string mensagem) : Exception(mensagem);
