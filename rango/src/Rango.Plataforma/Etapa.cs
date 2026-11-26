using System.Diagnostics;
using System.Text.Json.Serialization;

namespace Rango.Plataforma;

/// <summary>Um trecho do pedido, com o seu tempo: juntas, as etapas são o trace feito à mão do slide 1.6.</summary>
public sealed record Etapa([property: JsonPropertyName("etapa")] string Nome, long Ms, string Obs = "");

/// <summary>Anota as etapas de uma requisição, cada uma com o tempo que levou.</summary>
public sealed class TraceDoPedido
{
    private readonly List<Etapa> _etapas = [];
    private readonly Stopwatch _total = Stopwatch.StartNew();

    public IReadOnlyList<Etapa> Etapas => _etapas;
    public long TotalMs => _total.ElapsedMilliseconds;

    public void Anotar(string nome, Stopwatch relogio, string obs = "") => _etapas.Add(new Etapa(nome, relogio.ElapsedMilliseconds, obs));
    public void Anotar(Etapa etapa) => _etapas.Add(etapa);
}
