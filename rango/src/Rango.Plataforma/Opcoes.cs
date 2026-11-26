namespace Rango.Plataforma;

/// <summary>Onde o Rango roda: no Docker (PostgreSQL, Redis, RabbitMQ, terceiros atrás do Toxiproxy) ou tudo em memória.</summary>
public enum Modo { Docker, Memoria }

/// <summary>As configurações que os módulos recebem do host.</summary>
public sealed class OpcoesDoRango
{
    public Modo Modo { get; init; } = Modo.Docker;
    public string Nome { get; init; } = "app1";

    // um usuário do PostgreSQL por módulo: cada um só enxerga o próprio esquema
    public string ConexaoCatalogo { get; init; } = "Host=postgres;Database=rango;Username=catalogo;Password=catalogo";
    public string ConexaoPedidos { get; init; } = "Host=postgres;Database=rango;Username=pedidos;Password=pedidos";
    public string ConexaoEntrega { get; init; } = "Host=postgres;Database=rango;Username=entrega;Password=entrega";

    // os terceiros, pela rede (no Docker, passando pelo Toxiproxy)
    public string UrlPagamento { get; init; } = "http://toxiproxy:21001";
    public string UrlRestaurante { get; init; } = "http://toxiproxy:21002";
    public string UrlPush { get; init; } = "http://toxiproxy:21003";

    public static OpcoesDoRango DoAmbiente(Modo modo = Modo.Docker)
    {
        string Env(string nome, string padrao) => Environment.GetEnvironmentVariable(nome) is { Length: > 0 } v ? v : padrao;
        var o = new OpcoesDoRango();
        return new OpcoesDoRango
        {
            Modo = modo,
            Nome = Env("NOME", o.Nome),
            ConexaoCatalogo = Env("CONEXAO_CATALOGO", o.ConexaoCatalogo),
            ConexaoPedidos = Env("CONEXAO_PEDIDOS", o.ConexaoPedidos),
            ConexaoEntrega = Env("CONEXAO_ENTREGA", o.ConexaoEntrega),
            UrlPagamento = Env("URL_PAGAMENTO", o.UrlPagamento),
            UrlRestaurante = Env("URL_RESTAURANTE", o.UrlRestaurante),
            UrlPush = Env("URL_PUSH", o.UrlPush),
        };
    }
}
