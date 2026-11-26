namespace Rango.Painel;

/// <summary>Quantas requisições deram certo e errado a cada segundo, e o p95 das que deram certo.</summary>
public sealed class Metricas
{
    public static readonly string[] Tipos = ["cardapio", "pedido", "posicao"];
    private sealed class Segundo { public int Ok, Erro; public List<double> Ms = []; }
    private readonly Dictionary<long, Dictionary<string, Segundo>> _s = new();

    public void Registrar(string tipo, bool ok, double ms)
    {
        var seg = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        lock (_s)
        {
            if (!_s.TryGetValue(seg, out var porTipo)) _s[seg] = porTipo = new();
            if (!porTipo.TryGetValue(tipo, out var d)) porTipo[tipo] = d = new();
            if (ok) { d.Ok++; d.Ms.Add(ms); } else d.Erro++;
        }
    }

    public Dictionary<string, List<object>> Series(int n = 60)
    {
        var agora = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 1;
        var saida = Tipos.ToDictionary(t => t, _ => new List<object>());
        lock (_s)
        {
            foreach (var velho in _s.Keys.Where(k => k < agora - 120).ToList()) _s.Remove(velho);
            for (var seg = agora - n + 1; seg <= agora; seg++)
                foreach (var t in Tipos)
                {
                    if (!_s.TryGetValue(seg, out var porTipo) || !porTipo.TryGetValue(t, out var d))
                    {
                        saida[t].Add(new { ok = 0, erro = 0, p95 = (long?)null });
                        continue;
                    }
                    var ms = d.Ms.Order().ToList();
                    long? p95 = ms.Count > 0 ? (long)Math.Round(ms[Math.Min(ms.Count - 1, (int)(ms.Count * 0.95))]) : null;
                    saida[t].Add(new { ok = d.Ok, erro = d.Erro, p95 });
                }
        }
        return saida;
    }
}

/// <summary>Uma cidade de mentira: 20 restaurantes parados e 60 entregadores andando (cada posição enviada move um).</summary>
public sealed class Mapa
{
    private readonly Random _rnd = new(42);
    private readonly double[][] _restaurantes;
    private readonly double[][] _entregadores;
    private readonly List<(int rid, DateTime quando)> _flash = [];

    public Mapa()
    {
        _restaurantes = Enumerable.Range(0, 20).Select(_ => new[] { 0.08 + _rnd.NextDouble() * 0.84, 0.1 + _rnd.NextDouble() * 0.8 }).ToArray();
        _entregadores = Enumerable.Range(0, 60).Select(_ => new[] { 0.05 + _rnd.NextDouble() * 0.9, 0.05 + _rnd.NextDouble() * 0.9, _rnd.NextDouble() * 6.28 }).ToArray();
    }

    public (int entregador, double lat, double lng) Mover()
    {
        lock (_entregadores)
        {
            var i = _rnd.Next(_entregadores.Length);
            var e = _entregadores[i];
            e[2] += _rnd.NextDouble() * 1.2 - 0.6;
            e[0] = Math.Clamp(e[0] + 0.025 * Math.Cos(e[2]), 0.03, 0.97);
            e[1] = Math.Clamp(e[1] + 0.025 * Math.Sin(e[2]), 0.03, 0.97);
            return (1 + i, -22.95 + e[1] / 10, -47.10 + e[0] / 10);
        }
    }

    public void Pedido(int restauranteId)
    {
        lock (_flash)
        {
            _flash.Add((restauranteId, DateTime.UtcNow));
            _flash.RemoveAll(f => (DateTime.UtcNow - f.quando).TotalSeconds > 2.5);
        }
    }

    public object Estado()
    {
        int[] flash;
        lock (_flash) flash = _flash.Where(f => (DateTime.UtcNow - f.quando).TotalSeconds < 2.5).Select(f => f.rid).ToArray();
        lock (_entregadores)
            return new
            {
                restaurantes = _restaurantes,
                entregadores = _entregadores.Select(e => new[] { Math.Round(e[0], 3), Math.Round(e[1], 3) }).ToArray(),
                flash,
            };
    }
}
