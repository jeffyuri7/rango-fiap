using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Rango.Plataforma;

namespace Rango.Painel;

/// <summary>
/// O painel: gera a carga, mede (de fora, pelo load balancer, como um cliente mede), muda o cenário e guarda os resultados
/// das demonstrações (o trace do pedido, a corrida, o preço velho).
/// </summary>
public sealed class Painel
{
    // cada versão do board liga as decisões tomadas até ali (a 6 só muda o desenho)
    private static readonly Dictionary<int, Cenario> Versoes = new()
    {
        [1] = Cenario.Padrao,
        [2] = new() { TimeoutMs = 3000, CircuitBreaker = true },
        [3] = new() { TimeoutMs = 3000, CircuitBreaker = true, Aviso = "fila" },
        [4] = new() { TimeoutMs = 3000, CircuitBreaker = true, Aviso = "fila", Cache = true, Instancias = 2 },
        [5] = new() { TimeoutMs = 3000, CircuitBreaker = true, Aviso = "fila", Cache = true, Instancias = 2, AceiteSeguro = true, Posicoes = "servico" },
    };

    // requisições por segundo de cada tipo (os números da aula, em escala de notebook)
    private static readonly Dictionary<string, Dictionary<string, int>> Cargas = new()
    {
        ["parada"] = new() { ["cardapio"] = 0, ["pedido"] = 0, ["posicao"] = 0 },
        ["jantar"] = new() { ["cardapio"] = 40, ["pedido"] = 4, ["posicao"] = 20 },
        ["jantar10"] = new() { ["cardapio"] = 400, ["pedido"] = 4, ["posicao"] = 20 },
    };

    // depois disso, o app do cliente mostra erro
    private static readonly Dictionary<string, TimeSpan> EsperaDoCliente = new()
    {
        ["cardapio"] = TimeSpan.FromSeconds(2), ["pedido"] = TimeSpan.FromSeconds(10), ["posicao"] = TimeSpan.FromSeconds(2),
    };

    private readonly IControle _ctl;
    private readonly Metricas _metricas = new();
    private readonly Mapa _mapa = new();
    private readonly HttpClient _http = new(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromSeconds(30) })
    {
        Timeout = Timeout.InfiniteTimeSpan,
    };
    private readonly Dictionary<string, int> _pendentes = Metricas.Tipos.ToDictionary(t => t, _ => 0);
    private readonly Dictionary<string, Dictionary<string, object?>> _rede = new()
    {
        ["pagamento"] = new() { ["atraso"] = 0, ["fora"] = false },
        ["restaurante"] = new() { ["atraso"] = 0, ["fora"] = false },
        ["push"] = new() { ["atraso"] = 0, ["fora"] = false },
    };
    private readonly Dictionary<string, object?> _resultados = new();

    private int _versao = 1;
    private Cenario _cenario = Cenario.Padrao;
    private volatile string _carga = "parada";
    private object[] _apps = [];
    private int? _fila;

    public Painel(IControle ctl)
    {
        _ctl = ctl;
        foreach (var tipo in Metricas.Tipos) _ = Task.Run(() => GeradorAsync(tipo));
        _ = Task.Run(ObservarAsync);
    }

    public Task IniciarAsync() => _ctl.GravarCenarioAsync(_cenario);

    // ───────────── a carga
    private async Task GeradorAsync(string tipo)
    {
        while (true)
        {
            var taxa = Cargas[_carga][tipo];
            if (taxa == 0) { await Task.Delay(200); continue; }
            var modo = _carga;
            var relogio = Stopwatch.StartNew();
            long enviadas = 0;
            while (_carga == modo)
            {
                var devidas = (long)(relogio.Elapsed.TotalSeconds * taxa);
                for (; enviadas < devidas; enviadas++)
                {
                    lock (_pendentes)
                    {
                        if (_pendentes[tipo] > taxa * EsperaDoCliente[tipo].TotalSeconds * 1.5) continue;  // não fica refém de um app travado
                        _pendentes[tipo]++;
                    }
                    _ = Task.Run(() => RequisicaoAsync(tipo));
                }
                await Task.Delay(5);
            }
        }
    }

    private async Task RequisicaoAsync(string tipo)
    {
        var relogio = Stopwatch.StartNew();
        var ok = false;
        using var limite = new CancellationTokenSource(EsperaDoCliente[tipo]);
        try
        {
            HttpResponseMessage r;
            if (tipo == "cardapio")
            {
                r = await _http.GetAsync($"{_ctl.Base}/restaurantes/{Random.Shared.Next(1, 21)}/cardapio", limite.Token);
                ok = (int)r.StatusCode == 200;
            }
            else if (tipo == "pedido")
            {
                var rid = Random.Shared.Next(1, 21);
                r = await _http.PostAsJsonAsync($"{_ctl.Base}/pedidos", NovoPedido(rid), Json.Opcoes, limite.Token);
                ok = (int)r.StatusCode == 201;
                if (ok) _mapa.Pedido(rid);
            }
            else
            {
                var (ent, lat, lng) = _mapa.Mover();
                var destino = _cenario.Posicoes == "servico" ? _ctl.Localizacao : _ctl.Base;
                r = await _http.PutAsJsonAsync($"{destino}/entregadores/{ent}/posicao", new { lat, lng }, limite.Token);
                ok = (int)r.StatusCode == 200;
            }
            r.Dispose();
        }
        catch { ok = false; }
        finally
        {
            lock (_pendentes) _pendentes[tipo]--;
        }
        _metricas.Registrar(tipo, ok, relogio.Elapsed.TotalMilliseconds);
    }

    // os pratos 1 e 2 do restaurante (os itens têm id = restaurante × 100 + prato)
    private static object NovoPedido(int rid) => new { restaurante_id = rid, itens = new[] { rid * 100 + 1, rid * 100 + 2 } };

    // ───────────── o que os apps contam
    private async Task ObservarAsync()
    {
        while (true)
        {
            _apps = await Task.WhenAll(_ctl.Apps.Select(async url =>
            {
                try
                {
                    using var limite = new CancellationTokenSource(TimeSpan.FromMilliseconds(800));
                    return (object)(await _http.GetFromJsonAsync<JsonObject>($"{url}/status", limite.Token))!;
                }
                catch { return new { erro = "sem resposta" }; }
            }));
            _fila = await _ctl.FilaAsync();
            await Task.Delay(1000);
        }
    }

    public object Estado() => new
    {
        modo = _ctl.Modo,
        versao = _versao,
        config = JsonSerializer.SerializeToNode(_cenario, Json.Opcoes),
        carga = _carga,
        rede = _rede,
        apps = _apps,
        fila = _fila,
        log = _ctl.Log(),
        series = _metricas.Series(),
        mapa = _mapa.Estado(),
        resultados = _resultados,
    };

    // ───────────── os botões
    public async Task<object> AcaoAsync(JsonElement a)
    {
        switch (a.GetProperty("acao").GetString())
        {
            case "versao":
                _versao = a.GetProperty("v").GetInt32();
                _cenario = Versoes[_versao];
                await _ctl.GravarCenarioAsync(_cenario);
                break;
            case "config":
                var no = JsonSerializer.SerializeToNode(_cenario, Json.Opcoes)!.AsObject();
                no[a.GetProperty("chave").GetString()!] = JsonNode.Parse(a.GetProperty("valor").GetRawText());
                _cenario = no.Deserialize<Cenario>(Json.Opcoes)!;
                await _ctl.GravarCenarioAsync(_cenario);
                break;
            case "carga":
                _carga = a.GetProperty("modo").GetString()!;
                break;
            case "rede":
                var nome = a.GetProperty("nome").GetString()!;
                int? atraso = a.TryGetProperty("atraso", out var at) ? at.GetInt32() : null;
                bool? fora = a.TryGetProperty("fora", out var fo) ? fo.GetBoolean() : null;
                await _ctl.RedeAsync(nome, atraso, fora);
                if (atraso is not null) _rede[nome]["atraso"] = atraso;
                if (fora is not null) _rede[nome]["fora"] = fora;
                break;
            case "pedido":
                _resultados["pedido"] = await UmPedidoAsync();
                break;
            case "corrida":
                _resultados["corrida"] = await CorridaAsync();
                break;
            case "preco":
                _ = Task.Run(PrecoVelhoAsync);
                break;
            case "zerar":
                _carga = "parada";
                foreach (var t in _rede.Keys)
                {
                    await _ctl.RedeAsync(t, 0, false);
                    _rede[t]["atraso"] = 0;
                    _rede[t]["fora"] = false;
                }
                (_versao, _cenario) = (1, Cenario.Padrao);
                await _ctl.GravarCenarioAsync(_cenario);
                _ctl.LimparLog();
                _resultados.Clear();
                break;
        }
        return Estado();
    }

    private static string Agora => DateTime.Now.ToString("HH:mm:ss");

    private async Task<object> UmPedidoAsync()
    {
        try
        {
            using var limite = new CancellationTokenSource(TimeSpan.FromSeconds(70));
            using var r = await _http.PostAsJsonAsync($"{_ctl.Base}/pedidos", NovoPedido(1), Json.Opcoes, limite.Token);
            var corpo = await r.Content.ReadFromJsonAsync<JsonObject>() ?? new JsonObject();
            corpo["status"] = (int)r.StatusCode;
            corpo["quando"] = Agora;
            return corpo;
        }
        catch (Exception e)
        {
            return new { status = 0, mensagem = "sem resposta: " + e.Message, etapas = Array.Empty<object>(), quando = Agora };
        }
    }

    /// <summary>50 entregadores tocam em "aceitar" no mesmo instante, no mesmo pedido.</summary>
    private async Task<object> CorridaAsync(int n = 50)
    {
        using var criado = await _http.PostAsJsonAsync($"{_ctl.Base}/admin/pedido-livre", new { });
        var pedido = (await criado.Content.ReadFromJsonAsync<JsonObject>())!["id"]!.GetValue<long>();
        var largada = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tentativas = Enumerable.Range(0, n).Select(async i =>
        {
            await largada.Task;
            try
            {
                using var limite = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                using var r = await _http.PostAsJsonAsync($"{_ctl.Base}/pedidos/{pedido}/aceite", new { entregador = 1000 + i }, limite.Token);
                return (int)r.StatusCode;
            }
            catch { return 0; }
        }).ToList();
        await Task.Delay(50);
        largada.SetResult();
        var status = await Task.WhenAll(tentativas);
        var ficou = await _http.GetFromJsonAsync<JsonObject>($"{_ctl.Base}/pedidos/{pedido}");
        var vencedores = status.Count(s => s == 200);
        var recusados = status.Count(s => s == 409);
        return new
        {
            pedido, vencedores, recusados, erros = n - vencedores - recusados,
            ficou_com = ficou?["entregador"]?.GetValue<int?>(), seguro = _cenario.AceiteSeguro, quando = Agora,
        };
    }

    /// <summary>Muda o preço do primeiro prato e mede quanto tempo o cardápio continua mostrando o antigo.</summary>
    private async Task PrecoVelhoAsync()
    {
        try
        {
            await _http.GetAsync($"{_ctl.Base}/restaurantes/21/cardapio");  // alguém abre o cardápio (com cache, ele fica guardado por 10 s)
            using var r = await _http.PostAsJsonAsync($"{_ctl.Base}/admin/preco", new { });
            var novo = (await r.Content.ReadFromJsonAsync<JsonObject>())!["preco"]!.GetValue<decimal>();
            var relogio = Stopwatch.StartNew();
            var resultado = new Dictionary<string, object?> { ["novo"] = novo, ["visto"] = null, ["fonte"] = null, ["segundos"] = null, ["ate"] = null, ["cache"] = _cenario.Cache };
            _resultados["preco"] = resultado;
            while (relogio.Elapsed < TimeSpan.FromSeconds(15))
            {
                try
                {
                    var c = await _http.GetFromJsonAsync<JsonObject>($"{_ctl.Base}/restaurantes/21/cardapio");
                    var visto = c!["itens"]![0]!["preco"]!.GetValue<decimal>();
                    resultado["visto"] = visto;
                    resultado["fonte"] = c["fonte"]!.GetValue<string>();
                    resultado["segundos"] = Math.Round(relogio.Elapsed.TotalSeconds, 1);
                    if (visto == novo) { resultado["ate"] = resultado["segundos"]; return; }
                }
                catch { /* tenta de novo */ }
                await Task.Delay(500);
            }
        }
        catch { /* o resultado fica como estava */ }
    }
}
