using System.Collections.Concurrent;
using System.Threading.Channels;

namespace Rango.Plataforma;

// Plano B, sem Docker: as mesmas peças, em memória, num processo só.

internal sealed class CenarioEmMemoria : ICenario
{
    private volatile Cenario _atual = Cenario.Padrao;
    public Cenario Atual => _atual;
    public Task GravarAsync(Cenario cenario) { _atual = cenario; return Task.CompletedTask; }
}

internal sealed class LogEmMemoria : ILogDaDemo
{
    private readonly LinkedList<string> _linhas = new();
    public void Escrever(string quem, string mensagem)
    {
        lock (_linhas)
        {
            _linhas.AddFirst($"{DateTime.Now:HH:mm:ss} {quem}: {mensagem}");
            while (_linhas.Count > 40) _linhas.RemoveLast();
        }
    }
    public IReadOnlyList<string> Ultimas(int n = 15) { lock (_linhas) return _linhas.Take(n).ToList(); }
    public void Limpar() { lock (_linhas) _linhas.Clear(); }
}

internal sealed class CacheEmMemoria : ICache
{
    private readonly ConcurrentDictionary<string, (DateTime ate, string valor)> _itens = new();
    public Task<string?> LerAsync(string chave) =>
        Task.FromResult(_itens.TryGetValue(chave, out var v) && v.ate > DateTime.UtcNow ? v.valor : null);
    public Task GravarAsync(string chave, string valor, TimeSpan validade)
    {
        _itens[chave] = (DateTime.UtcNow + validade, valor);
        return Task.CompletedTask;
    }
}

internal sealed class FilaEmMemoria : IFila
{
    private readonly Channel<long> _fila = Channel.CreateUnbounded<long>();
    private int _tamanho;

    public Task PublicarAsync(long pedidoId)
    {
        Interlocked.Increment(ref _tamanho);
        return _fila.Writer.WriteAsync(pedidoId).AsTask();
    }

    public async Task ConsumirAsync(Func<long, Task> tratar, CancellationToken parar)
    {
        await foreach (var pedido in _fila.Reader.ReadAllAsync(parar))
        {
            try
            {
                await tratar(pedido);
                Interlocked.Decrement(ref _tamanho);
            }
            catch
            {
                await Task.Delay(1000, parar);
                await _fila.Writer.WriteAsync(pedido, parar);  // volta para o fim da fila
            }
        }
    }

    public int? Tamanho() => Volatile.Read(ref _tamanho);
}

internal sealed class PosicoesEmMemoria : IUltimasPosicoes
{
    private readonly ConcurrentDictionary<int, (double, double)> _posicoes = new();
    public Task GravarAsync(int entregador, double lat, double lng) { _posicoes[entregador] = (lat, lng); return Task.CompletedTask; }
}
