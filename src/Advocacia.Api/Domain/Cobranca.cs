namespace Advocacia.Api.Domain;

/// <summary>
/// Valor que o cliente deve ao escritório (honorários, custas…), dividido em parcelas iguais.
/// Os pagamentos são lançados pelo valor que entrou de fato: pode ser mais ou menos que a parcela.
/// </summary>
public class Cobranca
{
    public int Id { get; set; }
    public int ClienteId { get; set; }
    public Cliente? Cliente { get; set; }
    /// <summary>Do que é a cobrança. Ex.: "Honorários da ação de aposentadoria".</summary>
    public required string Descricao { get; set; }
    public decimal ValorTotal { get; set; }
    public int Parcelas { get; set; } = 1;
    /// <summary>Vencimento da 1ª parcela; as outras vencem no mesmo dia dos meses seguintes. Null = sem data.</summary>
    public DateOnly? PrimeiroVencimento { get; set; }
    public string? Observacoes { get; set; }
    public DateTime CriadaEm { get; set; }

    public List<Processo> Processos { get; set; } = [];
    public List<Pagamento> Pagamentos { get; set; } = [];
}

/// <summary>Baixa: quanto o cliente pagou e quando.</summary>
public class Pagamento
{
    public int Id { get; set; }
    public int CobrancaId { get; set; }
    public DateOnly Data { get; set; }
    public decimal Valor { get; set; }
    /// <summary>Pix, dinheiro, boleto, cartão, transferência…</summary>
    public string? Forma { get; set; }
    public string? Observacao { get; set; }
    /// <summary>Quem lançou.</summary>
    public string? UsuarioNome { get; set; }
    public DateTime CriadoEm { get; set; }
}

public enum SituacaoParcela { Paga, Parcial, Aberta, Atrasada }

public record Parcela(int Numero, DateOnly? Vencimento, decimal Valor, decimal Pago, SituacaoParcela Situacao)
{
    public decimal Falta => Valor - Pago;
}

/// <summary>Conta das parcelas: os pagamentos vão quitando as parcelas em ordem, o que sobra passa para a próxima.</summary>
public static class CalculoCobranca
{
    /// <summary>Parcelas iguais; a diferença dos centavos fica na última.</summary>
    public static List<decimal> ValoresParcelas(decimal total, int parcelas)
    {
        parcelas = Math.Max(1, parcelas);
        var valor = Math.Floor(total / parcelas * 100) / 100;
        var lista = Enumerable.Repeat(valor, parcelas).ToList();
        lista[^1] = total - valor * (parcelas - 1);
        return lista;
    }

    public static List<Parcela> Parcelas(decimal total, int parcelas, DateOnly? primeiroVencimento, decimal pago, DateOnly hoje)
    {
        var valores = ValoresParcelas(total, parcelas);
        var resto = pago;
        var lista = new List<Parcela>(valores.Count);
        for (var i = 0; i < valores.Count; i++)
        {
            var quitado = Math.Clamp(resto, 0, valores[i]);
            resto -= quitado;
            var venc = primeiroVencimento?.AddMonths(i);
            var situacao = quitado >= valores[i] ? SituacaoParcela.Paga
                : venc is not null && venc < hoje ? SituacaoParcela.Atrasada
                : quitado > 0 ? SituacaoParcela.Parcial
                : SituacaoParcela.Aberta;
            lista.Add(new Parcela(i + 1, venc, valores[i], quitado, situacao));
        }
        return lista;
    }
}
