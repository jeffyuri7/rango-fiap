using Dapper;
using Npgsql;

namespace Rango.Catalogo;

/// <summary>Os dados do catálogo. Internal: os outros módulos não enxergam esta interface nem as classes abaixo.</summary>
internal interface IDadosDoCatalogo
{
    Task<IReadOnlyList<Restaurante>> RestaurantesAsync(int quantos);
    Task<IReadOnlyList<ItemDoCardapio>> CardapioAsync(int restauranteId);
    Task<IReadOnlyDictionary<int, decimal>> PrecosAsync(IReadOnlyCollection<int> itens);
    Task<decimal> MudarUmPrecoAsync(int restauranteDaDemonstracao);
}

/// <summary>No PostgreSQL, com o usuário "catalogo", que só enxerga o esquema catalogo.</summary>
internal sealed class DadosDoCatalogoNoPostgres(NpgsqlDataSource banco) : IDadosDoCatalogo
{
    public async Task<IReadOnlyList<Restaurante>> RestaurantesAsync(int quantos)
    {
        await using var con = await banco.OpenConnectionAsync();
        return (await con.QueryAsync<Restaurante>(
            "SELECT id, nome, lat::float8 AS lat, lng::float8 AS lng FROM catalogo.restaurantes ORDER BY id LIMIT @quantos", new { quantos })).ToList();
    }

    public async Task<IReadOnlyList<ItemDoCardapio>> CardapioAsync(int restauranteId)
    {
        await using var con = await banco.OpenConnectionAsync();
        await con.ExecuteAsync("SELECT pg_sleep(0.03)");  // ~30 ms de propósito: é "a consulta pesada"
        return (await con.QueryAsync<ItemDoCardapio>(
            "SELECT id, nome, preco FROM catalogo.itens WHERE restaurante_id = @restauranteId ORDER BY id", new { restauranteId })).ToList();
    }

    public async Task<IReadOnlyDictionary<int, decimal>> PrecosAsync(IReadOnlyCollection<int> itens)
    {
        await using var con = await banco.OpenConnectionAsync();
        var linhas = await con.QueryAsync<(int Id, decimal Preco)>(
            "SELECT id, preco FROM catalogo.itens WHERE id = ANY(@ids)", new { ids = itens.ToArray() });
        return linhas.ToDictionary(l => l.Id, l => l.Preco);
    }

    public async Task<decimal> MudarUmPrecoAsync(int restauranteDaDemonstracao)
    {
        await using var con = await banco.OpenConnectionAsync();
        return await con.ExecuteScalarAsync<decimal>(
            "UPDATE catalogo.itens SET preco = preco + 1 WHERE id = (SELECT min(id) FROM catalogo.itens WHERE restaurante_id = @r) RETURNING preco",
            new { r = restauranteDaDemonstracao });
    }
}

/// <summary>Plano B, sem Docker: os mesmos dados, em memória, com o mesmo tempo da consulta pesada.</summary>
internal sealed class DadosDoCatalogoEmMemoria : IDadosDoCatalogo
{
    private readonly List<Restaurante> _restaurantes;
    private readonly Dictionary<int, List<ItemDoCardapio>> _itens;

    public DadosDoCatalogoEmMemoria()
    {
        var rnd = new Random(7);
        _restaurantes = Enumerable.Range(1, 21)  // o 21 é o da demonstração do preço: a carga não o usa
            .Select(i => new Restaurante(i, i == 21 ? "Restaurante da demonstração" : $"Restaurante {i}", -22.95 + rnd.NextDouble() / 10, -47.10 + rnd.NextDouble() / 10))
            .ToList();
        _itens = _restaurantes.ToDictionary(r => r.Id, r => Enumerable.Range(1, 12)
            .Select(j => new ItemDoCardapio(r.Id * 100 + j, $"Prato {j}", Math.Round(25 + (decimal)rnd.NextDouble() * 30, 2))).ToList());
    }

    public Task<IReadOnlyList<Restaurante>> RestaurantesAsync(int quantos) => Task.FromResult<IReadOnlyList<Restaurante>>(_restaurantes.Take(quantos).ToList());

    public async Task<IReadOnlyList<ItemDoCardapio>> CardapioAsync(int restauranteId)
    {
        await Task.Delay(30);
        lock (_itens) return _itens.GetValueOrDefault(restauranteId, []).ToList();
    }

    public Task<IReadOnlyDictionary<int, decimal>> PrecosAsync(IReadOnlyCollection<int> itens)
    {
        lock (_itens)
            return Task.FromResult<IReadOnlyDictionary<int, decimal>>(
                _itens.Values.SelectMany(l => l).Where(i => itens.Contains(i.Id)).ToDictionary(i => i.Id, i => i.Preco));
    }

    public Task<decimal> MudarUmPrecoAsync(int restauranteDaDemonstracao)
    {
        lock (_itens)
        {
            var lista = _itens[restauranteDaDemonstracao];
            lista[0] = lista[0] with { Preco = lista[0].Preco + 1 };
            return Task.FromResult(lista[0].Preco);
        }
    }
}
