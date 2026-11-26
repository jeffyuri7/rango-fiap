using Rango.Pedidos;

namespace Rango.Entrega;

/// <summary>
/// A API pública do módulo Entrega. O aceite usa ModuloPedidos.AtribuirEntregadorAsync: o entregador do pedido
/// é dado do módulo Pedidos, e é lá que a condição roda, na mesma transação do pedido (bloco 5).
/// No v1, as posições dos entregadores também passam por aqui e vão para o esquema entrega.
/// </summary>
public sealed class ModuloEntrega
{
    private readonly ModuloPedidos _pedidos;
    private readonly IDadosDaEntrega _dados;

    internal ModuloEntrega(ModuloPedidos pedidos, IDadosDaEntrega dados) => (_pedidos, _dados) = (pedidos, dados);

    /// <summary>True: pode ir buscar. False: já aceito por outro entregador.</summary>
    public Task<bool> AceitarAsync(long pedidoId, int entregadorId) => _pedidos.AtribuirEntregadorAsync(pedidoId, entregadorId);

    public Task RegistrarPosicaoAsync(int entregadorId, double lat, double lng) => _dados.GravarPosicaoAsync(entregadorId, lat, lng);
}
