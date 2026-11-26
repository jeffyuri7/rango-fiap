using Dapper;
using Npgsql;

namespace Rango.Pedidos;

internal interface IDadosDosPedidos
{
    Task<long> GravarAsync(int restauranteId, decimal total);
    Task MudarStatusAsync(long id, string status);
    Task<bool> AtribuirComCondicaoAsync(long id, int entregador);
    Task<bool> AtribuirSemCondicaoAsync(long id, int entregador);
    Task<Pedido?> ConsultarAsync(long id);
    Task<long> CriarProntoAsync();
}

/// <summary>No PostgreSQL, com o usuário "pedidos", que só enxerga o esquema pedidos.</summary>
internal sealed class DadosDosPedidosNoPostgres(NpgsqlDataSource banco) : IDadosDosPedidos
{
    public static readonly TimeSpan JanelaDaCorrida = TimeSpan.FromMilliseconds(50);  // sem a condição: o tempo entre ler e gravar

    public async Task<long> GravarAsync(int restauranteId, decimal total)
    {
        await using var con = await banco.OpenConnectionAsync();
        return await con.ExecuteScalarAsync<long>(
            "INSERT INTO pedidos.pedidos (restaurante_id, total, status) VALUES (@restauranteId, @total, 'novo') RETURNING id",
            new { restauranteId, total });
    }

    public async Task MudarStatusAsync(long id, string status)
    {
        await using var con = await banco.OpenConnectionAsync();
        await con.ExecuteAsync("UPDATE pedidos.pedidos SET status = @status WHERE id = @id", new { id, status });
    }

    public async Task<bool> AtribuirComCondicaoAsync(long id, int entregador)
    {
        // a condição dentro da gravação: 1 linha afetada, ganhou; 0, outro entregador chegou antes
        await using var con = await banco.OpenConnectionAsync();
        return await con.ExecuteAsync(
            "UPDATE pedidos.pedidos SET entregador_id = @entregador WHERE id = @id AND entregador_id IS NULL",
            new { id, entregador }) == 1;
    }

    public async Task<bool> AtribuirSemCondicaoAsync(long id, int entregador)
    {
        await using var con = await banco.OpenConnectionAsync();
        var atual = await con.QuerySingleOrDefaultAsync<int?>("SELECT entregador_id FROM pedidos.pedidos WHERE id = @id", new { id });
        if (atual is not null) return false;
        await Task.Delay(JanelaDaCorrida);  // entre ler e gravar, outro entregador pode ler o mesmo "ninguém"
        await con.ExecuteAsync("UPDATE pedidos.pedidos SET entregador_id = @entregador WHERE id = @id", new { id, entregador });
        return true;
    }

    public async Task<Pedido?> ConsultarAsync(long id)
    {
        await using var con = await banco.OpenConnectionAsync();
        return await con.QuerySingleOrDefaultAsync<Pedido>(
            "SELECT id, status, entregador_id AS entregador FROM pedidos.pedidos WHERE id = @id", new { id });
    }

    public async Task<long> CriarProntoAsync()
    {
        await using var con = await banco.OpenConnectionAsync();
        return await con.ExecuteScalarAsync<long>(
            "INSERT INTO pedidos.pedidos (restaurante_id, total, status) VALUES (1, 59.90, 'pronto') RETURNING id");
    }
}

/// <summary>Plano B, sem Docker: os pedidos em memória, com a mesma janela da corrida.</summary>
internal sealed class DadosDosPedidosEmMemoria : IDadosDosPedidos
{
    private sealed class Linha { public required string Status; public int? Entregador; }
    private readonly Dictionary<long, Linha> _pedidos = new();
    private long _proximo;

    public async Task<long> GravarAsync(int restauranteId, decimal total)
    {
        await Task.Delay(3);
        var id = Interlocked.Increment(ref _proximo);
        lock (_pedidos) _pedidos[id] = new Linha { Status = "novo" };
        return id;
    }

    public Task MudarStatusAsync(long id, string status)
    {
        lock (_pedidos) _pedidos[id].Status = status;
        return Task.CompletedTask;
    }

    public Task<bool> AtribuirComCondicaoAsync(long id, int entregador)
    {
        lock (_pedidos)
        {
            var p = _pedidos[id];
            if (p.Entregador is not null) return Task.FromResult(false);
            p.Entregador = entregador;
            return Task.FromResult(true);
        }
    }

    public async Task<bool> AtribuirSemCondicaoAsync(long id, int entregador)
    {
        Linha p;
        lock (_pedidos) p = _pedidos[id];
        if (p.Entregador is not null) return false;
        await Task.Delay(DadosDosPedidosNoPostgres.JanelaDaCorrida);
        p.Entregador = entregador;
        return true;
    }

    public Task<Pedido?> ConsultarAsync(long id)
    {
        lock (_pedidos)
            return Task.FromResult(_pedidos.TryGetValue(id, out var p) ? new Pedido(id, p.Status, p.Entregador) : null);
    }

    public async Task<long> CriarProntoAsync()
    {
        var id = await GravarAsync(1, 59.90m);
        await MudarStatusAsync(id, "pronto");
        return id;
    }
}
