using System.Diagnostics;
using Rango.Avisos;
using Rango.Catalogo;
using Rango.Pagamento;
using Rango.Plataforma;

namespace Rango.Pedidos;

/// <summary>O resultado do pedido, com o trace: cada etapa e o seu tempo (o slide 1.6).</summary>
public sealed record ResultadoDoPedido(int Status, string Mensagem, long Ms, IReadOnlyList<Etapa> Etapas, long? Id);

public sealed record Pedido(long Id, string Status, int? Entregador);

/// <summary>
/// A API pública do módulo Pedidos. Ele usa os outros módulos só pela API pública deles:
/// o preço vem de ModuloCatalogo.PrecosAsync (nunca da tabela do catálogo), a cobrança de ModuloPagamento,
/// os avisos de ModuloAvisos. O pedido e o seu entregador ficam aqui, no esquema pedidos, numa transação local.
/// </summary>
public sealed class ModuloPedidos
{
    private readonly IDadosDosPedidos _dados;
    private readonly ModuloCatalogo _catalogo;
    private readonly ModuloPagamento _pagamento;
    private readonly ModuloAvisos _avisos;
    private readonly ICenario _cenario;

    internal ModuloPedidos(IDadosDosPedidos dados, ModuloCatalogo catalogo, ModuloPagamento pagamento, ModuloAvisos avisos, ICenario cenario) =>
        (_dados, _catalogo, _pagamento, _avisos, _cenario) = (dados, catalogo, pagamento, avisos, cenario);

    public async Task<ResultadoDoPedido> CriarAsync(int restauranteId, IReadOnlyCollection<int> itens)
    {
        var trace = new TraceDoPedido();
        ResultadoDoPedido Fim(int status, string mensagem, long? id) => new(status, mensagem, trace.TotalMs, trace.Etapas, id);

        // 1. o preço, pela API do catálogo
        var relogio = Stopwatch.StartNew();
        var precos = await _catalogo.PrecosAsync(itens);
        trace.Anotar("preços (catálogo)", relogio);
        if (precos.Count != itens.Count)
            return Fim(400, "Item que não existe no cardápio.", null);

        // 2. gravar o pedido
        relogio.Restart();
        var id = await _dados.GravarAsync(restauranteId, precos.Values.Sum());
        trace.Anotar("gravar o pedido", relogio);

        // 3. o pagamento: síncrono sempre (o cliente precisa do "pago"), com ou sem timeout e circuit breaker
        relogio.Restart();
        var pagamento = await _pagamento.CobrarAsync(id);
        trace.Anotar("pagamento (gateway)", relogio, pagamento.Obs);
        if (!pagamento.Aprovado)
        {
            await _dados.MudarStatusAsync(id, "pagamento indisponível");
            return Fim(503, "Pagamento indisponível. Tente de novo em instantes.", id);
        }

        // 4. o restaurante e o push: esperar (síncrono) ou deixar na fila
        if (_cenario.Atual.Aviso == "fila")
        {
            relogio.Restart();
            await _avisos.EnfileirarAsync(id);
            trace.Anotar("restaurante e push", relogio, "na fila");
        }
        else
        {
            var (etapas, falhou) = await _avisos.AvisarAgoraAsync(id);
            foreach (var e in etapas) trace.Anotar(e);
            if (falhou is not null)
            {
                await _dados.MudarStatusAsync(id, "cancelado");
                return Fim(502, $"O {falhou} não respondeu: o pedido não entrou.", id);
            }
        }

        await _dados.MudarStatusAsync(id, "pago");
        return Fim(201, "Pedido criado.", id);
    }

    /// <summary>
    /// O entregador fica com o pedido? True: ganhou. False: outro chegou antes (a corrida do bloco 5).
    /// Com a condição na gravação, é um UPDATE só, com "AND entregador_id IS NULL". Sem ela, lê, decide e grava.
    /// </summary>
    public Task<bool> AtribuirEntregadorAsync(long pedidoId, int entregadorId) =>
        _cenario.Atual.AceiteSeguro
            ? _dados.AtribuirComCondicaoAsync(pedidoId, entregadorId)
            : _dados.AtribuirSemCondicaoAsync(pedidoId, entregadorId);

    public Task<Pedido?> ConsultarAsync(long pedidoId) => _dados.ConsultarAsync(pedidoId);

    /// <summary>Para a demonstração da corrida (5.4): um pedido pronto, esperando entregador.</summary>
    public Task<long> CriarPedidoProntoAsync() => _dados.CriarProntoAsync();
}
