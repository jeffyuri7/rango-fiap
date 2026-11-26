namespace Rango.Plataforma;

/// <summary>O HttpClient para um terceiro: sem o timeout padrão do HttpClient (quem decide quanto esperar é o módulo).</summary>
public static class Terceiro
{
    public static HttpClient Cliente(string url) => new(new SocketsHttpHandler
    {
        PooledConnectionLifetime = TimeSpan.FromMinutes(1),
        ConnectTimeout = TimeSpan.FromSeconds(5),
    })
    {
        BaseAddress = new Uri(url),
        Timeout = Timeout.InfiniteTimeSpan,
    };
}

/// <summary>Uma frase curta para a falha de rede (vai para o trace do pedido).</summary>
public static class Motivo
{
    public static string De(Exception e) => e switch
    {
        OperationCanceledException or TimeoutException => "tempo esgotado",
        HttpRequestException h when h.Message.StartsWith("respondeu") => h.Message,
        HttpRequestException or IOException => "fora do ar",
        _ => e.Message.Length > 60 ? e.Message[..60] : e.Message,
    };
}
