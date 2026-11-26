using System.Text;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Rango.Plataforma;

/// <summary>
/// A fila "avisos" no RabbitMQ. Quem publica segue em frente; o consumidor avisa o restaurante e o push no ritmo deles.
/// Se o aviso falhar, a mensagem volta para a fila (nack com requeue) e é tentada de novo.
/// </summary>
internal sealed class FilaRabbitMq : IFila
{
    private const string NomeDaFila = "avisos";
    private readonly IConnection _conexao;
    private readonly IChannel _publicacao;
    private readonly SemaphoreSlim _uma = new(1, 1);  // o canal não aceita duas publicações ao mesmo tempo

    private FilaRabbitMq(IConnection conexao, IChannel publicacao) => (_conexao, _publicacao) = (conexao, publicacao);

    public static async Task<IFila> ConectarAsync(string amqp)
    {
        var conexao = await new ConnectionFactory { Uri = new Uri(amqp) }.CreateConnectionAsync();
        var canal = await conexao.CreateChannelAsync();
        await canal.QueueDeclareAsync(NomeDaFila, durable: true, exclusive: false, autoDelete: false);
        return new FilaRabbitMq(conexao, canal);
    }

    public async Task PublicarAsync(long pedidoId)
    {
        await _uma.WaitAsync();
        try { await _publicacao.BasicPublishAsync("", NomeDaFila, Encoding.UTF8.GetBytes(pedidoId.ToString())); }
        finally { _uma.Release(); }
    }

    public async Task ConsumirAsync(Func<long, Task> tratar, CancellationToken parar)
    {
        var canal = await _conexao.CreateChannelAsync(cancellationToken: parar);
        await canal.QueueDeclareAsync(NomeDaFila, durable: true, exclusive: false, autoDelete: false, cancellationToken: parar);
        await canal.BasicQosAsync(0, 1, false, parar);  // uma mensagem por vez
        var consumidor = new AsyncEventingBasicConsumer(canal);
        consumidor.ReceivedAsync += async (_, msg) =>
        {
            try
            {
                await tratar(long.Parse(Encoding.UTF8.GetString(msg.Body.Span)));
                await canal.BasicAckAsync(msg.DeliveryTag, false);
            }
            catch
            {
                await Task.Delay(1000);  // o restaurante não respondeu: devolve para a fila e tenta depois
                await canal.BasicNackAsync(msg.DeliveryTag, false, requeue: true);
            }
        };
        await canal.BasicConsumeAsync(NomeDaFila, autoAck: false, consumidor, parar);
        await Task.Delay(Timeout.Infinite, parar);
    }

    public int? Tamanho() => null;
}
