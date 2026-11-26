using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Rango.Pedidos;
using Rango.Plataforma;

namespace Rango.Entrega;

public static class RegistroDaEntrega
{
    public static IServiceCollection AddEntrega(this IServiceCollection servicos, OpcoesDoRango opcoes)
    {
        IDadosDaEntrega dados = opcoes.Modo == Modo.Docker
            ? new DadosDaEntregaNoPostgres(NpgsqlDataSource.Create(opcoes.ConexaoEntrega))
            : new DadosDaEntregaEmMemoria();
        return servicos.AddSingleton(sp => new ModuloEntrega(sp.GetRequiredService<ModuloPedidos>(), dados));
    }
}
