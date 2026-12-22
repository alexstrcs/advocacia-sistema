using Advocacia.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Advocacia.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Cliente> Clientes => Set<Cliente>();
    public DbSet<Processo> Processos => Set<Processo>();
    public DbSet<Documento> Documentos => Set<Documento>();
    public DbSet<Agente> Agentes => Set<Agente>();
    public DbSet<Conversa> Conversas => Set<Conversa>();
    public DbSet<Mensagem> Mensagens => Set<Mensagem>();
    public DbSet<MembroEquipe> Equipe => Set<MembroEquipe>();
    public DbSet<Atendimento> Atendimentos => Set<Atendimento>();
    public DbSet<Compromisso> Compromissos => Set<Compromisso>();
    public DbSet<ExclusaoGooglePendente> ExclusoesGoogle => Set<ExclusaoGooglePendente>();
    public DbSet<Movimentacao> Movimentacoes => Set<Movimentacao>();
    public DbSet<Tarefa> Tarefas => Set<Tarefa>();
    public DbSet<ItemChecklist> Checklist => Set<ItemChecklist>();
    public DbSet<Anotacao> Anotacoes => Set<Anotacao>();
    public DbSet<ModeloMensagem> ModelosMensagem => Set<ModeloMensagem>();
    public DbSet<Usuario> Usuarios => Set<Usuario>();
    public DbSet<UsoIa> UsosIa => Set<UsoIa>();
    public DbSet<PacoteIa> PacotesIa => Set<PacoteIa>();
    public DbSet<Cobranca> Cobrancas => Set<Cobranca>();
    public DbSet<Pagamento> Pagamentos => Set<Pagamento>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Cliente>(e =>
        {
            e.Property(x => x.Nome).HasMaxLength(200);
            e.Property(x => x.CpfCnpj).HasMaxLength(14);
            e.HasIndex(x => x.CpfCnpj).IsUnique();   // vários nulos são permitidos
            e.HasIndex(x => x.NomeBusca);
            e.Property(x => x.Tipo).HasConversion<string>().HasMaxLength(20);
            e.HasMany(x => x.Checklist).WithOne().HasForeignKey(i => i.ClienteId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Anotacoes).WithOne().HasForeignKey(a => a.ClienteId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<MembroEquipe>(e => e.Property(x => x.Nome).HasMaxLength(100));

        b.Entity<Atendimento>(e =>
        {
            e.Property(x => x.Nome).HasMaxLength(200);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(30);
            e.HasIndex(x => x.Status);
            e.HasOne(x => x.Responsavel).WithMany().HasForeignKey(x => x.ResponsavelId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.Cliente).WithMany().HasForeignKey(x => x.ClienteId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<Compromisso>(e =>
        {
            e.Property(x => x.Titulo).HasMaxLength(200);
            e.Property(x => x.Tipo).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(x => x.Inicio);
            e.HasIndex(x => x.GoogleSincronizado);
            e.HasOne(x => x.Responsavel).WithMany().HasForeignKey(x => x.ResponsavelId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.Cliente).WithMany().HasForeignKey(x => x.ClienteId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<Tarefa>(e =>
        {
            e.Property(x => x.Titulo).HasMaxLength(300);
            e.Property(x => x.Coluna).HasConversion<string>().HasMaxLength(20);
            e.HasOne(x => x.Responsavel).WithMany().HasForeignKey(x => x.ResponsavelId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.Cliente).WithMany().HasForeignKey(x => x.ClienteId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<Processo>(e =>
        {
            e.Property(x => x.Titulo).HasMaxLength(300);
            e.Property(x => x.Numero).HasMaxLength(30);
            e.HasIndex(x => x.Numero);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.HasOne(x => x.Cliente).WithMany(c => c.Processos).HasForeignKey(x => x.ClienteId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Movimentacao>(e =>
        {
            e.Property(x => x.Nome).HasMaxLength(300);
            e.Property(x => x.Chave).HasMaxLength(400);
            e.HasIndex(x => new { x.ProcessoId, x.Chave }).IsUnique();
            e.HasIndex(x => new { x.ProcessoId, x.Lida });
            e.HasOne(x => x.Processo).WithMany(p => p.Movimentacoes).HasForeignKey(x => x.ProcessoId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Documento>(e =>
        {
            e.Property(x => x.Nome).HasMaxLength(260);
            e.Property(x => x.Tipo).HasConversion<string>().HasMaxLength(20);
            e.HasOne(x => x.Processo).WithMany(p => p.Documentos).HasForeignKey(x => x.ProcessoId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Agente>(e =>
        {
            e.Property(x => x.Nome).HasMaxLength(100);
            e.Property(x => x.Chave).HasMaxLength(40);
        });

        b.Entity<Usuario>(e =>
        {
            e.Property(x => x.Nome).HasMaxLength(100);
            e.Property(x => x.Email).HasMaxLength(200);
            e.HasIndex(x => x.Email).IsUnique();
            e.Property(x => x.NomeUsuario).HasMaxLength(40);
            e.HasIndex(x => x.NomeUsuario).IsUnique();
            e.Property(x => x.Perfil).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Carimbo).HasMaxLength(40);
            e.HasOne(x => x.Membro).WithMany().HasForeignKey(x => x.MembroId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<UsoIa>(e =>
        {
            e.Property(x => x.Mes).HasMaxLength(7);
            e.Property(x => x.Tipo).HasMaxLength(20);
            e.Property(x => x.Modelo).HasMaxLength(60);
            e.Property(x => x.CustoUsd).HasConversion<double>();
            e.HasIndex(x => x.Mes);
        });

        b.Entity<PacoteIa>(e =>
        {
            e.Property(x => x.Mes).HasMaxLength(7);
            e.Property(x => x.ValorUsd).HasConversion<double>();
            e.HasIndex(x => x.Mes);
        });

        b.Entity<Cobranca>(e =>
        {
            e.Property(x => x.Descricao).HasMaxLength(300);
            e.Property(x => x.ValorTotal).HasConversion<double>();
            // Excluir o cliente não pode apagar o histórico de cobrança.
            e.HasOne(x => x.Cliente).WithMany().HasForeignKey(x => x.ClienteId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Processos).WithMany().UsingEntity("CobrancaProcesso");
            e.HasMany(x => x.Pagamentos).WithOne().HasForeignKey(p => p.CobrancaId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Pagamento>(e =>
        {
            e.Property(x => x.Valor).HasConversion<double>();
            e.Property(x => x.Forma).HasMaxLength(40);
            e.HasIndex(x => x.Data);
        });

        b.Entity<Conversa>(e =>
        {
            e.HasOne(x => x.Agente).WithMany().HasForeignKey(x => x.AgenteId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Processo).WithMany().HasForeignKey(x => x.ProcessoId).OnDelete(DeleteBehavior.SetNull);
            e.HasMany(x => x.Mensagens).WithOne().HasForeignKey(m => m.ConversaId).OnDelete(DeleteBehavior.Cascade);
        });

        // Datas de registro são gravadas em UTC, mas o SQLite devolve sem dizer isso, e a tela mostrava 3 horas a mais.
        // Ficam de fora as que já são horário local: o início do compromisso e a data do andamento no tribunal.
        foreach (var p in b.Model.GetEntityTypes().SelectMany(e => e.GetProperties()))
        {
            if (p.ClrType != typeof(DateTime) && p.ClrType != typeof(DateTime?)) continue;
            if (p.Name is nameof(Compromisso.Inicio) or nameof(Movimentacao.DataHora)) continue;
            p.SetValueConverter(new ValueConverter<DateTime, DateTime>(v => v, v => DateTime.SpecifyKind(v, DateTimeKind.Utc)));
        }
    }
}
