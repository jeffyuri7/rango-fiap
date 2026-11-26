using System.Diagnostics;
using Rango.Plataforma;

namespace Rango.Avisos;

/// <summary>
/// A API pública do módulo Avisos: o restaurante e o push precisam saber do pedido.
/// Síncrono, o pedido espera os dois (e cai se o restaurante cair). Com a fila (bloco 3), o pedido publica e segue;
/// o consumidor avisa no ritmo deles, e a mensagem que falha volta para a fila.
/// </summary>
public sealed class ModuloAvisos
{
    private static readonly TimeSpan EsperaSincrona = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan EsperaDoConsumidor = TimeSpan.FromSeconds(10);

    private readonly HttpClient _restaurante, _push;
    private readonly IFila _fila;

    internal ModuloAvisos(HttpClient restaurante, HttpClient push, IFila fila) => (_restaurante, _push, _fila) = (restaurante, push, fila);

    /// <summary>Avisa agora, esperando cada um. Devolve as etapas e, se alguém não respondeu, quem foi.</summary>
    public async Task<(IReadOnlyList<Etapa> Etapas, string? Falhou)> AvisarAgoraAsync(long pedidoId)
    {
        var etapas = new List<Etapa>();
        foreach (var (nome, cliente) in new[] { ("restaurante", _restaurante), ("push", _push) })
        {
            var relogio = Stopwatch.StartNew();
            try
            {
                await AvisarAsync(cliente, pedidoId, EsperaSincrona);
                etapas.Add(new Etapa(nome, relogio.ElapsedMilliseconds));
            }
            catch (Exception e)
            {
                etapas.Add(new Etapa(nome, relogio.ElapsedMilliseconds, "falhou: " + Motivo.De(e)));
                return (etapas, nome);
            }
        }
        return (etapas, null);
    }

    /// <summary>Deixa o aviso na fila e segue: o pedido não espera o restaurante nem o push.</summary>
    public Task EnfileirarAsync(long pedidoId) => _fila.PublicarAsync(pedidoId);

    /// <summary>O que o consumidor da fila faz com cada mensagem. Se lançar exceção, a mensagem volta para a fila.</summary>
    internal async Task AvisarOsDoisAsync(long pedidoId)
    {
        await AvisarAsync(_restaurante, pedidoId, EsperaDoConsumidor);
        await AvisarAsync(_push, pedidoId, EsperaDoConsumidor);
    }

    private static async Task AvisarAsync(HttpClient cliente, long pedidoId, TimeSpan espera)
    {
        using var limite = new CancellationTokenSource(espera);
        using var resposta = await cliente.GetAsync($"/avisar?pedido={pedidoId}", limite.Token);
        if (!resposta.IsSuccessStatusCode)
            throw new HttpRequestException($"respondeu {(int)resposta.StatusCode}");
    }
}
