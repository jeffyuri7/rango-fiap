using Polly;
using Polly.CircuitBreaker;
using Rango.Plataforma;

namespace Rango.Pagamento;

/// <summary>
/// As proteções da chamada ao gateway: o timeout e o circuit breaker (do Polly) e o bulkhead.
/// O painel liga e desliga cada uma durante a aula; ao ligar o circuit breaker, ele começa fechado e sem histórico.
///
/// O bulkhead isola a ameaça, não a vítima: o pagamento ganha um compartimento de 3 chamadas ao mesmo tempo, e a quarta
/// é recusada na hora, sem esperar. Assim, o gateway lento prende no máximo 3 das 6 vagas do servidor, e o resto
/// (o cardápio, as posições) continua com as outras. No normal, o pagamento usa ~1,2 (4 pedidos/s × 0,3 s): 3 dão folga.
/// É o isolamento por dependência do Hystrix (Netflix), feito aqui com um semáforo.
/// </summary>
internal sealed class ProtecaoDoPagamento
{
    public const int FalhasParaAbrir = 3;
    public const int ChamadasNoCompartimento = 3;
    public static readonly TimeSpan TempoAberto = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan SemTimeout = TimeSpan.FromSeconds(60);  // "sem timeout": espera o que o gateway levar

    private readonly ILogDaDemo _log;
    private readonly string _quem;
    private readonly object _trava = new();
    private ResiliencePipeline? _circuitBreaker;
    private CircuitBreakerStateProvider? _estado;
    private (int ms, ResiliencePipeline pipeline)? _timeout;
    private readonly SemaphoreSlim _compartimento = new(ChamadasNoCompartimento);

    public ProtecaoDoPagamento(ILogDaDemo log, string quem) => (_log, _quem) = (log, quem);

    public string Estado => _estado?.CircuitState switch
    {
        CircuitState.Open or CircuitState.Isolated => "aberto",
        CircuitState.HalfOpen => "meio-aberto",
        _ => "fechado",
    };

    /// <summary>Quantas chamadas ao gateway estão no compartimento agora (o painel mostra, com o bulkhead ligado).</summary>
    public int NoCompartimento => ChamadasNoCompartimento - _compartimento.CurrentCount;

    public async Task ExecutarAsync(Cenario cenario, Func<CancellationToken, Task> chamada)
    {
        if (!cenario.Bulkhead)
        {
            await ProtegidaAsync(cenario, chamada);
            return;
        }
        if (!_compartimento.Wait(0))
            throw new CompartimentoCheioException();  // o compartimento está cheio: recusa na hora, sem gastar a vaga esperando
        try { await ProtegidaAsync(cenario, chamada); }
        finally { _compartimento.Release(); }
    }

    private async Task ProtegidaAsync(Cenario cenario, Func<CancellationToken, Task> chamada)
    {
        var comTimeout = Timeout(cenario.TimeoutMs);
        var circuitBreaker = CircuitBreaker(cenario.CircuitBreaker);
        if (circuitBreaker is null)
            await comTimeout.ExecuteAsync(async c => await chamada(c));
        else
            await circuitBreaker.ExecuteAsync(async c => await comTimeout.ExecuteAsync(async c2 => await chamada(c2), c));
    }

    private ResiliencePipeline Timeout(int ms)
    {
        lock (_trava)
        {
            if (_timeout is { } t && t.ms == ms) return t.pipeline;
            var pipeline = new ResiliencePipelineBuilder()
                .AddTimeout(ms > 0 ? TimeSpan.FromMilliseconds(ms) : SemTimeout)
                .Build();
            _timeout = (ms, pipeline);
            return pipeline;
        }
    }

    private ResiliencePipeline? CircuitBreaker(bool ligado)
    {
        lock (_trava)
        {
            if (!ligado)
            {
                (_circuitBreaker, _estado) = (null, null);  // desligou: na próxima vez, começa do zero
                return null;
            }
            if (_circuitBreaker is not null) return _circuitBreaker;

            _estado = new CircuitBreakerStateProvider();
            _circuitBreaker = new ResiliencePipelineBuilder()
                .AddCircuitBreaker(new CircuitBreakerStrategyOptions
                {
                    // abre quando todas as chamadas da janela falharam, a partir de 3 chamadas
                    FailureRatio = 1.0,
                    MinimumThroughput = FalhasParaAbrir,
                    SamplingDuration = TimeSpan.FromSeconds(30),
                    BreakDuration = TempoAberto,
                    StateProvider = _estado,
                    OnOpened = _ => Escrever($"ABERTO por {TempoAberto.TotalSeconds:0} s ({FalhasParaAbrir} falhas seguidas)"),
                    OnHalfOpened = _ => Escrever("MEIO-ABERTO (deixa uma chamada de teste passar)"),
                    OnClosed = _ => Escrever("FECHADO (o gateway voltou a responder)"),
                })
                .Build();
            return _circuitBreaker;
        }
    }

    private ValueTask Escrever(string estado)
    {
        _log.Escrever(_quem, "circuit breaker do pagamento: " + estado);
        return ValueTask.CompletedTask;
    }
}

/// <summary>O bulkhead recusou: as 3 chamadas do compartimento do pagamento estão em uso.</summary>
internal sealed class CompartimentoCheioException() : Exception("o compartimento do pagamento está cheio");
