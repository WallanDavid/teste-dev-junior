using Microsoft.EntityFrameworkCore;
using Pedidos.Domain.Entities;

namespace Pedidos.Infrastructure.Persistence;

/// <summary>
/// Mapeia as tabelas criadas por <c>database/02-create-tables.sql</c> ou <c>database/postgres/schema.sql</c>. O schema NÃO é gerado pelo EF.
/// </summary>
public sealed class PedidosDbContext(DbContextOptions<PedidosDbContext> options) : DbContext(options)
{
    public DbSet<Cliente> Clientes => Set<Cliente>();
    public DbSet<Produto> Produtos => Set<Produto>();
    public DbSet<Pedido> Pedidos => Set<Pedido>();
    public DbSet<ItemPedido> ItensPedido => Set<ItemPedido>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PedidosDbContext).Assembly);

        // As configurações usam tipos do SQL Server; aqui ficam os equivalentes do PostgreSQL.
        if (Database.IsNpgsql())
        {
            modelBuilder.Entity<Cliente>().Property(c => c.DataCadastro)
                .HasColumnType("timestamp(3) with time zone").HasDefaultValueSql("now()");
            modelBuilder.Entity<Pedido>().Property(p => p.DataPedido)
                .HasColumnType("timestamp(3) with time zone");
        }
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Tudo é gravado em UTC; o SQL Server devolve DateTimeKind.Unspecified, então marcamos como UTC
        // na leitura para o JSON sair com "Z" e o frontend converter corretamente para o fuso local.
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();

        // Valores monetários: DECIMAL(18,2) por padrão (inclui tipos sem tabela, como o resultado do relatório).
        configurationBuilder.Properties<decimal>().HavePrecision(18, 2);
    }
}
