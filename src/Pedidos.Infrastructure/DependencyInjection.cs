using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pedidos.Application.Abstractions;
using Pedidos.Infrastructure.Persistence;

namespace Pedidos.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string connectionString, string provider = "SqlServer")
    {
        // Sem EnableRetryOnFailure: ele exige envolver transações explícitas (usadas em PedidoRepository)
        // numa execution strategy, e no Docker a API só sobe depois do banco estar saudável.
        services.AddDbContext<PedidosDbContext>(options => _ = provider switch
        {
            "SqlServer" => options.UseSqlServer(connectionString),
            "Postgres" => options.UseNpgsql(connectionString),
            _ => throw new InvalidOperationException($"Database:Provider inválido: '{provider}'. Use SqlServer ou Postgres."),
        });

        services.AddScoped<IClienteRepository, ClienteRepository>();
        services.AddScoped<IProdutoRepository, ProdutoRepository>();
        services.AddScoped<IPedidoRepository, PedidoRepository>();
        services.AddScoped<IPedidoQueries, PedidoQueries>();
        services.AddScoped<IRelatorioQueries, RelatorioQueries>();
        services.AddScoped<ICatalogoQueries, CatalogoQueries>();

        return services;
    }
}
