using Microsoft.Extensions.DependencyInjection;
using Polly.CircuitBreaker;
using Rango.Avisos;
using Rango.Catalogo;
using Rango.Entrega;
using Rango.Pagamento;
using Rango.Pedidos;
using Rango.Plataforma;

namespace Rango.Tests;

/// <summary>As regras do Rango, com os dados em memória (o mesmo código do plano B).</summary>
public class RegrasTests
{
    private static (ServiceProvider sp, Ambiente ambiente) Montar()
    {
        var ambiente = Ambiente.EmMemoria();
        var opcoes = new OpcoesDoRango { Modo = Modo.Memoria, Nome = "teste", UrlPagamento = "http://127.0.0.1:1", UrlRestaurante = "http://127.0.0.1:1", UrlPush = "http://127.0.0.1:1" };
        var sp = new ServiceCollection().AddCatalogo(opcoes, ambiente).AddPagamento(opcoes, ambiente).AddAvisos(opcoes, ambiente)
            .AddPedidos(opcoes, ambiente).AddEntrega(opcoes).BuildServiceProvider();
        return (sp, ambiente);
    }

    [Fact]
    public async Task O_preco_vem_do_catalogo_pela_API_dele()
    {
        var (sp, _) = Montar();
        var precos = await sp.GetRequiredService<ModuloCatalogo>().PrecosAsync([701, 702]);
        Assert.Equal(2, precos.Count);
        Assert.All(precos.Values, p => Assert.InRange(p, 25m, 55m));
    }

    [Fact]
    public async Task Com_a_condicao_no_banco_so_um_entregador_vence()
    {
        var (sp, ambiente) = Montar();
        await ambiente.Cenario.GravarAsync(Cenario.Padrao with { AceiteSeguro = true });
        var pedido = await sp.GetRequiredService<ModuloPedidos>().CriarPedidoProntoAsync();
        var entrega = sp.GetRequiredService<ModuloEntrega>();
        var aceites = await Task.WhenAll(Enumerable.Range(1, 50).Select(i => Task.Run(() => entrega.AceitarAsync(pedido, i))));
        Assert.Equal(1, aceites.Count(a => a));
    }

    [Fact]
    public async Task Sem_a_condicao_mais_de_um_vence()
    {
        var (sp, _) = Montar();
        var pedido = await sp.GetRequiredService<ModuloPedidos>().CriarPedidoProntoAsync();
        var entrega = sp.GetRequiredService<ModuloEntrega>();
        var aceites = await Task.WhenAll(Enumerable.Range(1, 50).Select(i => Task.Run(() => entrega.AceitarAsync(pedido, i))));
        Assert.True(aceites.Count(a => a) > 1);
    }

    [Fact]
    public async Task O_circuit_breaker_abre_depois_de_3_falhas_e_para_de_chamar()
    {
        var log = Ambiente.EmMemoria().Log;
        var protecao = new ProtecaoDoPagamento(log, "teste");
        var cenario = Cenario.Padrao with { TimeoutMs = 1000, CircuitBreaker = true };
        var chamadas = 0;
        Task Falha(CancellationToken _) { chamadas++; throw new HttpRequestException("respondeu 500"); }

        for (var i = 0; i < 3; i++)
            await Assert.ThrowsAsync<HttpRequestException>(() => protecao.ExecutarAsync(cenario, Falha));
        Assert.Equal("aberto", protecao.Estado);
        await Assert.ThrowsAsync<BrokenCircuitException>(() => protecao.ExecutarAsync(cenario, Falha));
        Assert.Equal(3, chamadas);  // aberto: a quarta nem chega ao gateway
    }

    [Fact]
    public async Task O_bulkhead_recusa_na_hora_a_quarta_chamada_ao_pagamento()
    {
        var protecao = new ProtecaoDoPagamento(Ambiente.EmMemoria().Log, "teste");
        var cenario = Cenario.Padrao with { Bulkhead = true };
        var gatewayLento = new TaskCompletionSource();
        var presas = Enumerable.Range(0, 3).Select(_ => protecao.ExecutarAsync(cenario, _ => gatewayLento.Task)).ToArray();
        Assert.Equal(3, protecao.NoCompartimento);
        await Assert.ThrowsAsync<CompartimentoCheioException>(() => protecao.ExecutarAsync(cenario, _ => Task.CompletedTask));
        gatewayLento.SetResult();
        await Task.WhenAll(presas);
        Assert.Equal(0, protecao.NoCompartimento);
    }

    [Fact]
    public async Task Com_o_restaurante_fora_o_pedido_nao_entra_sem_a_fila()
    {
        var (sp, _) = Montar();
        var avisos = sp.GetRequiredService<ModuloAvisos>();
        var (etapas, falhou) = await avisos.AvisarAgoraAsync(1);
        Assert.Equal("restaurante", falhou);
        Assert.Contains("fora do ar", etapas[0].Obs);
    }
}
