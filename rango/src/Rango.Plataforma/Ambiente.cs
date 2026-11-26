namespace Rango.Plataforma;

/// <summary>As peças de apoio que os módulos usam. O host escolhe: as de verdade (Docker) ou as em memória.</summary>
public sealed record Ambiente(ICenario Cenario, ILogDaDemo Log, ICache Cache, IFila Fila, IUltimasPosicoes Posicoes)
{
    /// <summary>No Docker: Redis (cenário, log, cache, posições) e RabbitMQ (fila). Espera as dependências subirem.</summary>
    public static async Task<Ambiente> NoDockerAsync(string redis = "redis", string amqp = "amqp://rango:rango@rabbitmq:5672/")
    {
        var r = await Esperar("Redis", () => StackExchange.Redis.ConnectionMultiplexer.ConnectAsync($"{redis},abortConnect=false"));
        var fila = await Esperar("RabbitMQ", () => FilaRabbitMq.ConectarAsync(amqp));
        var log = new LogNoRedis(r);
        return new Ambiente(new CenarioNoRedis(r), log, new CacheNoRedis(r), fila, new PosicoesNoRedis(r));
    }

    /// <summary>Plano B, sem Docker: tudo em memória, num processo só.</summary>
    public static Ambiente EmMemoria() =>
        new(new CenarioEmMemoria(), new LogEmMemoria(), new CacheEmMemoria(), new FilaEmMemoria(), new PosicoesEmMemoria());

    public static async Task<T> Esperar<T>(string oQue, Func<Task<T>> conectar)
    {
        while (true)
        {
            try { return await conectar(); }
            catch (Exception e)
            {
                Console.WriteLine($"esperando o {oQue}: {e.Message[..Math.Min(80, e.Message.Length)]}");
                await Task.Delay(2000);
            }
        }
    }
}
