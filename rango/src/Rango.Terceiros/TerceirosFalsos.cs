using System.Collections.Concurrent;

namespace Rango.Terceiros;

/// <summary>O estado da rede de cada terceiro, só no plano B (sem Docker). No Docker, quem estraga a rede é o Toxiproxy.</summary>
public sealed class RedeLocal
{
    public sealed class Estado { public int Atraso; public bool Fora; }
    public ConcurrentDictionary<string, Estado> PorTerceiro { get; } = new(TerceirosFalsos.Portas.Keys.ToDictionary(k => k, _ => new Estado()));
}

/// <summary>
/// Os terceiros só demoram o seu tempo normal e respondem 200: pagamento 300 ms, restaurante 150 ms, push 60 ms.
/// A lentidão e a queda vêm da rede (Toxiproxy, no Docker) ou da RedeLocal (no plano B).
/// </summary>
public static class TerceirosFalsos
{
    public static readonly IReadOnlyDictionary<string, int> Portas = new Dictionary<string, int> { ["pagamento"] = 9001, ["restaurante"] = 9002, ["push"] = 9003 };
    public static readonly IReadOnlyDictionary<string, int> NormalMs = new Dictionary<string, int> { ["pagamento"] = 300, ["restaurante"] = 150, ["push"] = 60 };

    public static WebApplication Criar(string host, RedeLocal? rede = null)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls(Portas.Values.Select(p => $"http://{host}:{p}").ToArray());
        builder.Logging.ClearProviders();
        var app = builder.Build();
        var porPorta = Portas.ToDictionary(kv => kv.Value, kv => kv.Key);

        app.Run(async ctx =>
        {
            var quem = porPorta[ctx.Connection.LocalPort];
            var estado = rede?.PorTerceiro[quem];
            if (estado is { Fora: true })
            {
                ctx.Abort();  // imita a conexão recusada: fecha sem responder
                return;
            }
            await Task.Delay(NormalMs[quem] + (estado?.Atraso ?? 0));
            await ctx.Response.WriteAsJsonAsync(new { ok = true, quem });
        });
        return app;
    }
}
