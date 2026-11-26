using System.Text.Json;
using StackExchange.Redis;

namespace Rango.Plataforma;

/// <summary>O cenário no Redis: o painel grava; cada app relê a cada 0,2 s.</summary>
internal sealed class CenarioNoRedis : ICenario
{
    private const string Chave = "rango:config";
    private readonly IDatabase _db;
    private volatile Cenario _atual = Cenario.Padrao;

    public CenarioNoRedis(IConnectionMultiplexer r)
    {
        _db = r.GetDatabase();
        _ = Task.Run(async () =>
        {
            while (true)
            {
                try
                {
                    var bruto = await _db.StringGetAsync(Chave);
                    _atual = bruto.HasValue ? JsonSerializer.Deserialize<Cenario>(bruto.ToString(), Json.Opcoes) ?? Cenario.Padrao : Cenario.Padrao;
                }
                catch { /* o Redis piscou: fica com o último cenário */ }
                await Task.Delay(200);
            }
        });
    }

    public Cenario Atual => _atual;

    public async Task GravarAsync(Cenario cenario)
    {
        _atual = cenario;
        await _db.StringSetAsync(Chave, JsonSerializer.Serialize(cenario, Json.Opcoes));
    }
}

internal sealed class LogNoRedis(IConnectionMultiplexer r) : ILogDaDemo
{
    private const string Chave = "rango:log";
    private readonly IDatabase _db = r.GetDatabase();

    public void Escrever(string quem, string mensagem)
    {
        try
        {
            _db.ListLeftPush(Chave, $"{DateTime.Now:HH:mm:ss} {quem}: {mensagem}", flags: CommandFlags.FireAndForget);
            _db.ListTrim(Chave, 0, 40, CommandFlags.FireAndForget);
        }
        catch { /* o log é só para o painel */ }
    }

    public IReadOnlyList<string> Ultimas(int n = 15)
    {
        try { return _db.ListRange(Chave, 0, n - 1).Select(v => v.ToString()).ToList(); }
        catch { return []; }
    }

    public void Limpar() => _db.KeyDelete(Chave);
}

internal sealed class CacheNoRedis(IConnectionMultiplexer r) : ICache
{
    private readonly IDatabase _db = r.GetDatabase();
    public async Task<string?> LerAsync(string chave) => await _db.StringGetAsync("cache:" + chave) is { HasValue: true } v ? v.ToString() : null;
    public Task GravarAsync(string chave, string valor, TimeSpan validade) => _db.StringSetAsync("cache:" + chave, valor, validade);
}

internal sealed class PosicoesNoRedis(IConnectionMultiplexer r) : IUltimasPosicoes
{
    private readonly IDatabase _db = r.GetDatabase();
    public Task GravarAsync(int entregador, double lat, double lng) =>
        _db.HashSetAsync("rango:posicoes", entregador, FormattableString.Invariant($"{lat:F5},{lng:F5}"));
}
