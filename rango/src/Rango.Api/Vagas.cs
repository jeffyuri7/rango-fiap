using System.Threading.RateLimiting;
using Rango.Plataforma;

namespace Rango.Api;

/// <summary>
/// As vagas do servidor: cada instância do Rango atende no máximo 6 requisições ao mesmo tempo, e o que chega
/// com as 6 ocupadas espera numa fila. É esse limite que deixa a falha se espalhar (bloco 2): com as vagas presas
/// esperando o pagamento, não sobra nenhuma para o cardápio.
///
/// No .NET, uma chamada assíncrona não prende uma thread enquanto espera; o limite aqui é explícito
/// (o ConcurrencyLimiter do System.Threading.RateLimiting, o mesmo do rate limiting do ASP.NET Core), para a
/// demonstração ser previsível. Em produção, o recurso que acaba costuma ser o thread pool (código síncrono
/// esperando rede), o pool de conexões ou um limite como este, na frente da aplicação.
///
/// O bulkhead não mora aqui: ele é um compartimento na chamada ao pagamento (ProtecaoDoPagamento), que prende no máximo 3 destas 6 vagas.
/// </summary>
internal sealed class Vagas
{
    public const int PorInstancia = 6;
    public static readonly TimeSpan Desistencia = TimeSpan.FromSeconds(2.5);  // na fila por mais que isso, o cliente já desistiu

    private readonly ConcurrencyLimiter[] _instancias;  // no plano B, as "2 instâncias" são dois conjuntos de vagas no mesmo processo
    private int _vez;

    public Vagas(int conjuntos) => _instancias = Enumerable.Range(0, conjuntos).Select(_ => Novo(PorInstancia)).ToArray();

    private static ConcurrencyLimiter Novo(int vagas) => new(new ConcurrencyLimiterOptions
    {
        PermitLimit = vagas,
        QueueLimit = 2000,
        QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
    });

    public ConcurrencyLimiter Escolher(Cenario cenario, string caminho)
    {
        if (cenario.Instancias == 2 && _instancias.Length == 2)
            return _instancias[Interlocked.Increment(ref _vez) & 1];
        return _instancias[0];
    }

    /// <summary>As vagas em uso agora: no plano B, com "2 instâncias" ligado, são dois conjuntos de 6.</summary>
    public int Total(Cenario cenario) => (cenario.Instancias == 2 ? _instancias.Length : 1) * PorInstancia;
    public int Ocupadas => _instancias.Sum(l => PorInstancia - (int)(l.GetStatistics()?.CurrentAvailablePermits ?? PorInstancia));
}
