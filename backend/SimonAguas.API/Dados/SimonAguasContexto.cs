using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using SimonAguas.API.Modelos;

namespace SimonAguas.API.Dados;

public class SimonAguasContexto : IdentityDbContext<IdentityUser>
{
    public SimonAguasContexto(
        DbContextOptions<SimonAguasContexto> options
    ) : base(options)
    {
    }

    public DbSet<Cliente> Clientes => Set<Cliente>();
    public DbSet<Produto> Produtos => Set<Produto>();
    public DbSet<Venda> Vendas => Set<Venda>();
    public DbSet<ItemVenda> ItensVenda => Set<ItemVenda>();
    public DbSet<Pagamento> Pagamentos => Set<Pagamento>();
    public DbSet<ContaReceber> ContasReceber => Set<ContaReceber>();
    public DbSet<Despesa> Despesas => Set<Despesa>();
    public DbSet<CategoriaDespesa> CategoriasDespesa => Set<CategoriaDespesa>();
    public DbSet<MovimentacaoEstoque> MovimentacoesEstoque => Set<MovimentacaoEstoque>();

    public DbSet<EmprestimoGarrafao> EmprestimosGarrafao => Set<EmprestimoGarrafao>();
    public DbSet<DevolucaoGarrafao> DevolucoesGarrafao => Set<DevolucaoGarrafao>();

    public DbSet<ConsumoGemini> ConsumosGemini => Set<ConsumoGemini>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<ConsumoGemini>(entity =>
        {
            entity.ToTable("ConsumosGemini", tabela =>
            {
                tabela.HasCheckConstraint("CK_ConsumoGemini_IdGlobal", "Id = 1");
                tabela.HasCheckConstraint("CK_ConsumoGemini_Quantidade", "RequisicoesHoje >= 0");
                tabela.HasCheckConstraint("CK_ConsumoGemini_Versao", "Versao >= 0");
            });

            entity.HasKey(c => c.Id);
            entity.Property(c => c.Id).ValueGeneratedNever();
            entity.Property(c => c.DiaCota).IsRequired().HasMaxLength(10);
            entity.Property(c => c.RequisicoesRecentesJson).IsRequired().HasColumnType("longtext");
            entity.Property(c => c.Versao).IsConcurrencyToken();

            entity.HasData(new ConsumoGemini
            {
                Id = ConsumoGemini.IdGlobal,
                DiaCota = "0001-01-01",
                RequisicoesHoje = 0,
                RequisicoesRecentesJson = "[]",
                Versao = 0
            });
        });

        modelBuilder.Entity<EmprestimoGarrafao>(e =>
        {
            e.ToTable("EmprestimosGarrafao", tabela => tabela.HasCheckConstraint(
                "CK_Emprestimo_Saldo", "Quantidade > 0 AND Saldo >= 0 AND Saldo <= Quantidade"));
            e.HasIndex(x => x.IdSincronizacao).IsUnique();
            // VendaId nulo permite várias anotações antigas do mesmo produto no MySQL.
            e.HasIndex(x => new { x.VendaId, x.ProdutoId }).IsUnique();
            e.HasIndex(x => new { x.ClienteId, x.ProdutoId, x.Saldo });
            e.Property(x => x.Saldo).IsConcurrencyToken();
            e.HasOne(x => x.Cliente).WithMany().HasForeignKey(x => x.ClienteId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Produto).WithMany().HasForeignKey(x => x.ProdutoId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Venda).WithMany().HasForeignKey(x => x.VendaId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<DevolucaoGarrafao>(e =>
        {
            e.ToTable("DevolucoesGarrafao", tabela => tabela.HasCheckConstraint(
                "CK_Devolucao_Quantidade", "Quantidade > 0"));
            e.HasIndex(x => x.IdSincronizacao).IsUnique();
            e.HasOne(x => x.Emprestimo).WithMany(x => x.Devolucoes)
                .HasForeignKey(x => x.EmprestimoId).OnDelete(DeleteBehavior.Restrict);
        });

        // Cliente
        modelBuilder.Entity<Cliente>(entity =>
        {
            entity.Property(c => c.Nome)
                .IsRequired()
                .HasMaxLength(100);

            entity.Property(c => c.Telefone)
                .HasMaxLength(20);

            entity.Property(c => c.Endereco)
                .HasMaxLength(250);

            entity.Property(c => c.PontoReferencia)
                .HasMaxLength(250);

            entity.HasIndex(c => c.IdSincronizacao)
                .IsUnique();
        });

        // Produto
        modelBuilder.Entity<Produto>(entity =>
        {
            entity.Property(p => p.Nome)
                .IsRequired()
                .HasMaxLength(100);

            entity.Property(p => p.AdicionalTransferencia)
                .HasPrecision(12, 2).HasDefaultValue(1m);

            entity.Property(p => p.PrecoTroca)
                .HasPrecision(12, 2);

            entity.Property(p => p.PrecoCompleto)
                .HasPrecision(12, 2);
        });

        // Venda
        modelBuilder.Entity<Venda>(entity =>
        {
            entity.Property(v => v.ValorTotal)
                .HasPrecision(12, 2);

            entity.HasIndex(v => v.IdSincronizacao)
                .IsUnique();

            entity.HasOne(v => v.Cliente)
                .WithMany()
                .HasForeignKey(v => v.ClienteId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // ItemVenda
        modelBuilder.Entity<ItemVenda>(entity =>
        {
            entity.Property(i => i.PrecoUnitario)
                .HasPrecision(12, 2);

            entity.HasOne(i => i.Venda)
                .WithMany(v => v.Itens)
                .HasForeignKey(i => i.VendaId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(i => i.Produto)
                .WithMany()
                .HasForeignKey(i => i.ProdutoId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // Pagamento
        modelBuilder.Entity<Pagamento>(entity =>
        {
            entity.Property(p => p.Valor)
                .HasPrecision(12, 2);

            entity.HasIndex(p => p.IdSincronizacao)
                .IsUnique();

            entity.HasOne(p => p.Venda)
                .WithMany(v => v.Pagamentos)
                .HasForeignKey(p => p.VendaId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // ContaReceber
        modelBuilder.Entity<ContaReceber>(entity =>
        {
            entity.HasOne(c => c.Venda)
                .WithOne(v => v.ContaReceber)
                .HasForeignKey<ContaReceber>(c => c.VendaId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // CategoriaDespesa
        modelBuilder.Entity<CategoriaDespesa>(entity =>
        {
            entity.Property(c => c.Nome)
                .IsRequired()
                .HasMaxLength(100);
        });

        // Despesa
        modelBuilder.Entity<Despesa>(entity =>
        {
            entity.Property(d => d.Descricao)
                .HasMaxLength(500);

            entity.Property(d => d.Valor)
                .HasPrecision(12, 2);

            entity.HasIndex(d => d.IdSincronizacao)
                .IsUnique();

            entity.HasOne(d => d.CategoriaDespesa)
                .WithMany()
                .HasForeignKey(d => d.CategoriaDespesaId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // MovimentacaoEstoque
        modelBuilder.Entity<MovimentacaoEstoque>(entity =>
        {
            entity.Property(m => m.CustoUnitario)
                .HasPrecision(12, 2);

            entity.HasIndex(m => m.IdSincronizacao)
                .IsUnique();

            entity.HasOne(m => m.Produto)
                .WithMany()
                .HasForeignKey(m => m.ProdutoId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(m => m.ItemVenda)
                .WithMany()
                .HasForeignKey(m => m.ItemVendaId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(m => m.Despesa)
                .WithMany()
                .HasForeignKey(m => m.DespesaId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}
