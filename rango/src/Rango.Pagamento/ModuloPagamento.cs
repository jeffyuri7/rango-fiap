using Polly;
using Polly.CircuitBreaker;
using Polly.Timeout;
using Rango.Plataforma;

namespace Rango.Pagamento;

/// <summary>O resultado da cobrança: aprovada, ou o motivo de não ter sido (vai para o trace do pedido).</summary>
public sealed record ResultadoDoPagamento(bool Aprovado, string Obs = "");

/// <summary>
/// A API pública do módulo Pagamento: cobra no gateway, um terceiro, pela rede.
/// O pagamento fica na cadeia do pedido (o cliente precisa do "pago" agora), então a chamada é protegida (bloco 2):
/// - timeout: desiste de esperar e libera a vaga do servidor;
/// - circuit breaker: depois de 3 falhas, para de chamar por 10 s e falha na hora; depois, deixa uma chamada de teste passar;
/// - bulkhead: no máximo 3 chamadas ao gateway ao mesmo tempo; a quarta é recusada na hora.
/// O timeout e o circuit breaker são do Polly (a mesma biblioteca do Microsoft.Extensions.Http.Resilience); o painel liga cada um.
/// </summary>
public sealed class ModuloPagamento
{
    private readonly HttpClient _gateway;
    private readonly ICenario _cenario;
    private readonly ProtecaoDoPagamento _protecao;

    internal ModuloPagamento(HttpClient gateway, ICenario cenario, ProtecaoDoPagamento protecao) =>
        (_gateway, _cenario, _protecao) = (gateway, cenario, protecao);

    /// <summary>"fechado", "aberto", "meio-aberto" ou "desligado": o painel mostra no diagrama.</summary>
    public string EstadoDoCircuitBreaker => _cenario.Atual.CircuitBreaker ? _protecao.Estado : "desligado";

    /// <summary>As chamadas ao gateway em andamento, de 3 (o compartimento do bulkhead).</summary>
    public int ChamadasNoCompartimento => _protecao.NoCompartimento;

    public async Task<ResultadoDoPagamento> CobrarAsync(long pedidoId)
    {
        var cenario = _cenario.Atual;
        try
        {
            await _protecao.ExecutarAsync(cenario, async cancelar =>
            {
                using var resposta = await _gateway.GetAsync($"/pagar?pedido={pedidoId}", cancelar);
                if (!resposta.IsSuccessStatusCode)
                    throw new HttpRequestException($"respondeu {(int)resposta.StatusCode}");
            });
            return new ResultadoDoPagamento(true);
        }
        catch (CompartimentoCheioException)
        {
            return new ResultadoDoPagamento(false, "bulkhead: o compartimento do pagamento está cheio (3 de 3); recusado na hora");
        }
        catch (BrokenCircuitException)
        {
            return new ResultadoDoPagamento(false, "circuit breaker aberto: nem tentou");
        }
        catch (TimeoutRejectedException)
        {
            return new ResultadoDoPagamento(false, "desistiu: tempo esgotado");
        }
        catch (Exception e)
        {
            return new ResultadoDoPagamento(false, "desistiu: " + Motivo.De(e));
        }
    }
}
