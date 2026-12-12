namespace Advocacia.Api.Domain;

public static class CpfCnpj
{
    public static string SomenteDigitos(string valor) => new(valor.Where(char.IsDigit).ToArray());

    public static bool Valido(string valor)
    {
        var d = SomenteDigitos(valor);
        return d.Length switch
        {
            11 => CpfValido(d),
            14 => CnpjValido(d),
            _ => false,
        };
    }

    public static TipoPessoa TipoDe(string valor) =>
        SomenteDigitos(valor).Length == 14 ? TipoPessoa.Juridica : TipoPessoa.Fisica;

    private static bool CpfValido(string d)
    {
        if (d.Distinct().Count() == 1) return false;
        return d[9] - '0' == Digito(d[..9], 10) && d[10] - '0' == Digito(d[..10], 11);

        static int Digito(string s, int pesoInicial)
        {
            var soma = 0;
            for (var i = 0; i < s.Length; i++) soma += (s[i] - '0') * (pesoInicial - i);
            var resto = soma % 11;
            return resto < 2 ? 0 : 11 - resto;
        }
    }

    private static bool CnpjValido(string d)
    {
        if (d.Distinct().Count() == 1) return false;
        int[] p1 = [5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2];
        int[] p2 = [6, 5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2];
        return d[12] - '0' == Digito(d[..12], p1) && d[13] - '0' == Digito(d[..13], p2);

        static int Digito(string s, int[] pesos)
        {
            var soma = 0;
            for (var i = 0; i < s.Length; i++) soma += (s[i] - '0') * pesos[i];
            var resto = soma % 11;
            return resto < 2 ? 0 : 11 - resto;
        }
    }
}
