using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Rango.Avisos;
using Rango.Catalogo;
using Rango.Pagamento;
using Rango.Plataforma;

namespace Rango.Pedidos;

public static class RegistroDosPedidos
{
    public static IServiceCollection AddPedidos(this IServiceCollection servicos, OpcoesDoRango opcoes, Ambiente ambiente)
    {
        IDadosDosPedidos dados = opcoes.Modo == Modo.Docker
            ? new DadosDosPedidosNoPostgres(NpgsqlDataSource.Create(opcoes.ConexaoPedidos))
            : new DadosDosPedidosEmMemoria();
        return servicos.AddSingleton(sp => new ModuloPedidos(dados, sp.GetRequiredService<ModuloCatalogo>(),
            sp.GetRequiredService<ModuloPagamento>(), sp.GetRequiredService<ModuloAvisos>(), ambiente.Cenario));
    }
}
