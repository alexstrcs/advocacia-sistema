using Advocacia.Api.Data;
using Advocacia.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Advocacia.Api.Services;

public class BackupOptions
{
    public const string Secao = "Backup";
    /// <summary>Pasta das cópias (por padrão, backups/ dentro da pasta do escritório).</summary>
    public string? Pasta { get; set; }
    /// <summary>Quantos dias de cópias manter.</summary>
    public int Dias { get; set; } = 30;
}

/// <summary>Uma cópia do banco por dia (advocacia-AAAA-MM-DD.db), feita com o sistema rodando, sem parar ninguém.</summary>
public class BackupBanco(AppDbContext db, IOptions<BackupOptions> opcoes, IHostEnvironment env, TimeProvider relogio, ILogger<BackupBanco> log)
{
    /// <summary>Faz a cópia de hoje se ainda não existir. Devolve o caminho criado, ou null se já havia.</summary>
    public async Task<string?> FazerSeAindaNaoFezHojeAsync(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(opcoes.Value.Pasta)) return null;
        var pasta = PastaEscritorio.Absoluto(opcoes.Value.Pasta, env);
        Directory.CreateDirectory(pasta);

        var arquivo = Path.Combine(pasta, $"advocacia-{relogio.Hoje():yyyy-MM-dd}.db");
        if (File.Exists(arquivo)) return null;

        // VACUUM INTO gera uma cópia consistente e compacta, mesmo com o banco em uso.
        var temporario = arquivo + ".parcial";
        if (File.Exists(temporario)) File.Delete(temporario);
        await db.Database.ExecuteSqlRawAsync("VACUUM INTO {0}", [temporario], ct);
        File.Move(temporario, arquivo);
        log.LogInformation("Backup do banco gravado em {Arquivo}", arquivo);

        foreach (var antigo in Directory.GetFiles(pasta, "advocacia-*.db")
                     .OrderByDescending(f => f).Skip(Math.Max(1, opcoes.Value.Dias)))
            File.Delete(antigo);
        return arquivo;
    }
}
