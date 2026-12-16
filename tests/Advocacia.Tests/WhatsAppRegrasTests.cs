using Advocacia.Api.Services.Claude;

namespace Advocacia.Tests;

/// <summary>O envio pelo WhatsApp só é liberado quando a mensagem do usuário é uma confirmação curta.</summary>
public class WhatsAppRegrasTests
{
    [Theory]
    [InlineData("ok")]
    [InlineData("OK!")]
    [InlineData("pode enviar")]
    [InlineData("Pode mandar.")]
    [InlineData("sim, manda")]
    [InlineData("confirmo")]
    [InlineData("envia")]
    [InlineData("Lança")]
    [InlineData("pode lançar")]
    public void Confirmacoes_liberam(string texto) => Assert.True(WhatsAppRegras.EhConfirmacao(texto));

    [Theory]
    [InlineData("")]
    [InlineData("não envia")]
    [InlineData("ok, mas troca boa tarde por bom dia")]
    [InlineData("espera")]
    [InlineData("manda uma mensagem para o William dizendo boa tarde e perguntando do processo")]
    [InlineData("escreve uma mensagem de boa tarde para o william")]
    [InlineData("sim, pode cancelar")]
    [InlineData("lança 300 do João Silva")]
    public void Outros_pedidos_nao_liberam(string texto) => Assert.False(WhatsAppRegras.EhConfirmacao(texto));
}
