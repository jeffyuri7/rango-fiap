using System.Text.Json;
using System.Text.Json.Serialization;

namespace Rango.Plataforma;

/// <summary>
/// O cenário da demonstração: as decisões que o painel liga e desliga durante a aula.
/// O padrão é o v1 do board: nenhuma proteção.
/// </summary>
public sealed record Cenario
{
    public int TimeoutMs { get; init; }               // 0: espera o gateway sem limite
    public bool CircuitBreaker { get; init; }
    public bool Bulkhead { get; init; }               // o pagamento num compartimento de 3 chamadas
    public string Aviso { get; init; } = "sincrono";  // "sincrono" ou "fila"
    public bool Cache { get; init; }
    public int Instancias { get; init; } = 1;         // 1 ou 2 atrás do load balancer
    public bool AceiteSeguro { get; init; }           // a condição na gravação (bloco 5)
    public string Posicoes { get; init; } = "banco";  // "banco" ou "servico" (v5)

    public static readonly Cenario Padrao = new();
}

/// <summary>O mesmo formato de JSON em todo o Rango: nomes em snake_case (timeout_ms, aceite_seguro...).</summary>
public static class Json
{
    public static readonly JsonSerializerOptions Opcoes = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };
}

/// <summary>Onde o cenário fica: no Redis (Docker) ou na memória (plano B). Os apps releem a cada 0,2 s.</summary>
public interface ICenario
{
    Cenario Atual { get; }
    Task GravarAsync(Cenario cenario);
}

/// <summary>O que os apps contam ao painel (o circuit breaker abrindo e fechando, por exemplo).</summary>
public interface ILogDaDemo
{
    void Escrever(string quem, string mensagem);
    IReadOnlyList<string> Ultimas(int n = 15);
    void Limpar();
}

/// <summary>Um cache com validade (o cache-aside do bloco 4).</summary>
public interface ICache
{
    Task<string?> LerAsync(string chave);
    Task GravarAsync(string chave, string valor, TimeSpan validade);
}

/// <summary>A fila do aviso ao restaurante e ao push (bloco 3).</summary>
public interface IFila
{
    Task PublicarAsync(long pedidoId);
    /// <summary>Consome para sempre, uma mensagem por vez; se o tratamento falhar, a mensagem volta para a fila.</summary>
    Task ConsumirAsync(Func<long, Task> tratar, CancellationToken parar);
    int? Tamanho();  // só a fila em memória sabe; no Docker, o painel pergunta ao RabbitMQ
}

/// <summary>A última posição de cada entregador (o serviço de localização do v5).</summary>
public interface IUltimasPosicoes
{
    Task GravarAsync(int entregador, double lat, double lng);
}
