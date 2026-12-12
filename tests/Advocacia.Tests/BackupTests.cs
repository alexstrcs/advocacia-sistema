using Advocacia.Api.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Advocacia.Tests;

public class BackupTests(ApiFactory f) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Faz_uma_copia_do_banco_por_dia_na_pasta_backups_do_escritorio()
    {
        _ = f.CreateClient(); // sobe o sistema (cria o banco)
        using var scope = f.Services.CreateScope();
        var backup = scope.ServiceProvider.GetRequiredService<BackupBanco>();

        var arquivo = await backup.FazerSeAindaNaoFezHojeAsync(CancellationToken.None);
        Assert.NotNull(arquivo);
        Assert.True(File.Exists(arquivo));
        Assert.Equal("backups", Path.GetFileName(Path.GetDirectoryName(arquivo)));
        Assert.True(new FileInfo(arquivo).Length > 0);

        // No mesmo dia não repete.
        Assert.Null(await backup.FazerSeAindaNaoFezHojeAsync(CancellationToken.None));
    }
}
