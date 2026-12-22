namespace Advocacia.Api.Domain;

/// <summary>Administrador: tudo, inclusive usuários, agentes e integrações. Advogado: o dia a dia. Secretaria: sem excluir e sem configurações.</summary>
public enum PerfilUsuario { Administrador, Advogado, Secretaria }

/// <summary>Pessoa que entra no sistema.</summary>
public class Usuario
{
    public int Id { get; set; }
    public required string Nome { get; set; }
    /// <summary>Em minúsculas; é o login.</summary>
    public required string Email { get; set; }
    /// <summary>Nome de usuário opcional (em minúsculas), para entrar sem digitar o e-mail.</summary>
    public string? NomeUsuario { get; set; }
    public required string SenhaHash { get; set; }
    public PerfilUsuario Perfil { get; set; }
    /// <summary>Vê e mexe na cobrança (valores). O administrador sempre tem; para os outros, marcado em Usuários.</summary>
    public bool AcessoFinanceiro { get; set; }
    public bool TemFinanceiro => Perfil == PerfilUsuario.Administrador || AcessoFinanceiro;
    public bool Ativo { get; set; } = true;
    /// <summary>Senha provisória definida pelo administrador: pede uma nova no próximo acesso.</summary>
    public bool TrocarSenha { get; set; }
    /// <summary>Muda quando a senha, o perfil ou o acesso mudam: derruba as sessões abertas.</summary>
    public string Carimbo { get; set; } = Guid.NewGuid().ToString("N");
    public int TentativasFalhas { get; set; }
    public DateTime? BloqueadoAte { get; set; }
    /// <summary>Membro da equipe ligado ao usuário (responsável em tarefas, agenda e atendimentos).</summary>
    public int? MembroId { get; set; }
    public MembroEquipe? Membro { get; set; }
    public DateTime CriadoEm { get; set; }
    public DateTime? UltimoAcesso { get; set; }
}

/// <summary>Uma chamada à API do Claude, com o custo estimado. Base do controle da franquia mensal.</summary>
public class UsoIa
{
    public int Id { get; set; }
    /// <summary>Mês de referência (horário de Brasília), "AAAA-MM".</summary>
    public required string Mes { get; set; }
    public DateTime Em { get; set; }
    public int? ConversaId { get; set; }
    public int? UsuarioId { get; set; }
    /// <summary>"conversa" ou "resumo".</summary>
    public required string Tipo { get; set; }
    public required string Modelo { get; set; }
    public long Entrada { get; set; }
    public long CacheLeitura { get; set; }
    public long CacheEscrita { get; set; }
    public long Saida { get; set; }
    public decimal CustoUsd { get; set; }
}

/// <summary>Pacote adicional de IA contratado para um mês.</summary>
public class PacoteIa
{
    public int Id { get; set; }
    public required string Mes { get; set; }
    /// <summary>Quanto o pacote soma à franquia do mês (em dólares de API).</summary>
    public decimal ValorUsd { get; set; }
    /// <summary>Preço cobrado do escritório, como aparecia na hora da contratação.</summary>
    public string? Preco { get; set; }
    public int? UsuarioId { get; set; }
    public string? UsuarioNome { get; set; }
    public DateTime CriadoEm { get; set; }
}
