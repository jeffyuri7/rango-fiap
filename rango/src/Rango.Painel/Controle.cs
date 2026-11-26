using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Rango.Plataforma;
using Rango.Terceiros;

namespace Rango.Painel;

/// <summary>O que o painel controla: o cenário dos apps, a rede dos terceiros, o log e o tamanho da fila.</summary>
public interface IControle
{
    string Modo { get; }
    string Base { get; }            // o Rango, pelo load balancer
    string Localizacao { get; }     // o serviço de localização (v5)
    IReadOnlyList<string> Apps { get; }
    Task GravarCenarioAsync(Cenario cenario);
    void LimparLog();
    IReadOnlyList<string> Log();
    Task RedeAsync(string terceiro, int? atraso, bool? fora);
    Task<int?> FilaAsync();
}

/// <summary>No Docker: o cenário e o log no Redis, a rede pelo Toxiproxy, a fila pela API do RabbitMQ.</summary>
public sealed class ControleDocker : IControle
{
    private const string Toxiproxy = "http://toxiproxy:8474";
    private readonly Ambiente _ambiente;
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(3) };

    private ControleDocker(Ambiente ambiente) => _ambiente = ambiente;

    public string Modo => "docker";
    public string Base => "http://nginx";
    public string Localizacao => "http://localizacao:8000";
    public IReadOnlyList<string> Apps { get; } = ["http://app1:8000", "http://app2:8000"];

    public static async Task<ControleDocker> CriarAsync()
    {
        var c = new ControleDocker(await Ambiente.NoDockerAsync());
        // os três proxies do Toxiproxy: o app chama toxiproxy:2100x, que repassa para terceiros:900x
        await Ambiente.Esperar("Toxiproxy", async () =>
        {
            foreach (var (nome, porta, destino) in new[] { ("pagamento", 21001, 9001), ("restaurante", 21002, 9002), ("push", 21003, 9003) })
            {
                await c._http.DeleteAsync($"{Toxiproxy}/proxies/{nome}");
                var r = await c._http.PostAsJsonAsync($"{Toxiproxy}/proxies",
                    new { name = nome, listen = $"0.0.0.0:{porta}", upstream = $"terceiros:{destino}", enabled = true });
                r.EnsureSuccessStatusCode();
            }
            return true;
        });
        return c;
    }

    public async Task GravarCenarioAsync(Cenario cenario)
    {
        await _ambiente.Cenario.GravarAsync(cenario);
        await Task.Delay(600);  // os apps releem o cenário a cada 0,2 s: o próximo clique já encontra o cenário novo
    }

    public void LimparLog() => _ambiente.Log.Limpar();
    public IReadOnlyList<string> Log() => _ambiente.Log.Ultimas();

    public async Task RedeAsync(string terceiro, int? atraso, bool? fora)
    {
        if (atraso is not null)
        {
            await _http.DeleteAsync($"{Toxiproxy}/proxies/{terceiro}/toxics/lento");
            if (atraso > 0)
                await _http.PostAsJsonAsync($"{Toxiproxy}/proxies/{terceiro}/toxics",
                    new { name = "lento", type = "latency", stream = "downstream", toxicity = 1.0, attributes = new { latency = atraso } });
        }
        if (fora is not null)
            await _http.PostAsJsonAsync($"{Toxiproxy}/proxies/{terceiro}", new { enabled = !fora.Value });
    }

    public async Task<int?> FilaAsync()
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, "http://rabbitmq:15672/api/queues/%2F/avisos");
            req.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.ASCII.GetBytes("rango:rango")));
            using var r = await _http.SendAsync(req);
            using var doc = JsonDocument.Parse(await r.Content.ReadAsStringAsync());
            return doc.RootElement.TryGetProperty("messages", out var m) ? m.GetInt32() : 0;
        }
        catch { return null; }
    }
}

/// <summary>Plano B, sem Docker: tudo em memória, no mesmo processo; a rede dos terceiros muda na RedeLocal.</summary>
public sealed class ControleLocal(Ambiente ambiente, RedeLocal rede, int portaApp, int portaLocalizacao) : IControle
{
    public string Modo => "local";
    public string Base => $"http://127.0.0.1:{portaApp}";
    public string Localizacao => $"http://127.0.0.1:{portaLocalizacao}";
    public IReadOnlyList<string> Apps => [Base];
    public Task GravarCenarioAsync(Cenario cenario) => ambiente.Cenario.GravarAsync(cenario);
    public void LimparLog() => ambiente.Log.Limpar();
    public IReadOnlyList<string> Log() => ambiente.Log.Ultimas();

    public Task RedeAsync(string terceiro, int? atraso, bool? fora)
    {
        var e = rede.PorTerceiro[terceiro];
        if (atraso is not null) e.Atraso = atraso.Value;
        if (fora is not null) e.Fora = fora.Value;
        return Task.CompletedTask;
    }

    public Task<int?> FilaAsync() => Task.FromResult(ambiente.Fila.Tamanho());
}
