# Rango · a demonstração da aula 1

O **Rango** é o app de delivery da aula, em **C# (.NET 10)**, rodando na sua máquina. Ele tem peças de verdade e um painel no navegador. O diagrama do painel mostra **o que está rodando**: quando você liga uma decisão (timeout, fila, cache…), a peça aparece no desenho. Cada peça muda de cor pela saúde: verde, amarelo ou vermelho.

| Peça | O que é |
|---|---|
| **nginx** | O load balancer, na frente de 2 instâncias do app. Com "2 instâncias" desligado, a segunda instância sai do load balancer. |
| **app1, app2** | O Rango (.NET 10), um monólito modular. Cada instância atende **6 requisições ao mesmo tempo** (as "vagas"). É esse limite que deixa a falha se espalhar. |
| **PostgreSQL** | Um banco, **um esquema por módulo** (catalogo, pedidos, entrega) e **um usuário por módulo**, que só enxerga o próprio esquema. A consulta do cardápio leva ~30 ms **de propósito**: é "a consulta pesada". |
| **Redis** | O cache do cardápio (validade de 10 s), a última posição de cada entregador (v5) e o cenário que o painel liga. |
| **RabbitMQ** | A fila do aviso ao restaurante e ao push. A tela dele fica em http://localhost:15672 (usuário e senha: `rango`). |
| **Toxiproxy** | Fica **na rede** entre o app e os terceiros. É ele que deixa o pagamento lento ou o restaurante fora do ar. |
| **terceiros** | O gateway de pagamento (300 ms), o sistema do restaurante (150 ms) e o provedor de push (60 ms), todos falsos. |
| **localizacao** | O serviço de localização do v5: só recebe as posições e guarda a última no Redis. |
| **painel** | Gera a carga ("o jantar"), mede como um cliente mede (de fora, pelo nginx) e liga o cenário. Fica em http://localhost:8080. |

## O código

```
Rango.slnx
src/
  Rango.Api           o host: um deploy só. As rotas, as 6 vagas por instância e o cenário do painel
  Rango.Catalogo      módulo: restaurantes e cardápios (esquema catalogo)
  Rango.Pedidos       módulo: o pedido e o seu entregador (esquema pedidos)
  Rango.Pagamento     módulo: a chamada ao gateway, com timeout e circuit breaker (Polly) e o bulkhead (um semáforo de 3)
  Rango.Avisos        módulo: o restaurante e o push, esperando ou pela fila (RabbitMQ)
  Rango.Entrega       módulo: o aceite (pela API de Pedidos) e as posições do v1 (esquema entrega)
  Rango.Plataforma    o que os módulos usam por baixo: cenário, log, cache, fila (as versões de verdade e as em memória)
  Rango.Localizacao   o serviço separado do v5
  Rango.Terceiros     os três terceiros falsos
  Rango.Painel        o painel (a carga, as medidas e a página painel.html)
  Rango.Local         o plano B: tudo num processo só, em memória
tests/Rango.Tests     as fronteiras entre os módulos (NetArchTest) e as regras (12 testes)
db/schema.sql         os esquemas, os usuários por módulo e os dados
```

**Cada módulo é um projeto** com uma classe pública, a API dele (`ModuloCatalogo`, `ModuloPedidos`, `ModuloPagamento`, `ModuloAvisos`, `ModuloEntrega`). O resto é `internal`: os dados (`DadosDoCatalogoNoPostgres`…) nenhum outro projeto enxerga. O pedido pega o preço com `ModuloCatalogo.PrecosAsync`, e não lendo a tabela do catálogo. A fronteira é imposta três vezes:
- **pelo compilador:** usar a classe de dados de outro módulo dá `error CS0122` (inacessível devido ao nível de proteção);
- **pelo banco:** o usuário `pedidos` não enxerga o esquema `catalogo` ("permission denied for schema catalogo");
- **pelos testes:** `FronteirasTests` confere a direção das dependências (Catálogo, Pagamento e Avisos não dependem de ninguém; Pedidos não depende de Entrega).

O `./mostrar-atalho.sh` mostra as duas primeiras, ao vivo (slide 6.5).

As bibliotecas: Npgsql com Dapper, StackExchange.Redis, RabbitMQ.Client, Polly e, nos testes, xUnit e NetArchTest. Os módulos têm `InternalsVisibleTo` só para o projeto de testes.

## Subir e parar

```bash
./subir.sh     # na primeira vez, constrói a imagem do .NET (precisa baixar as imagens e os pacotes); depois, ~15 s. Abre o painel.
./parar.sh     # para tudo e apaga os containers; o banco volta ao estado inicial na próxima subida
```

Pré-requisito: o Docker no ar (Docker Desktop no Mac e no Windows), com as portas **8080**, **8081** e **15672** livres. O Rango também atende pelo nginx em http://localhost:8081, para chamar à mão. **A primeira subida precisa de uma rede sem bloqueio:** ela baixa as imagens do .NET (`mcr.microsoft.com/dotnet/sdk:10.0` e `aspnet:10.0`) e os pacotes do NuGet.

**No Windows:** os scripts são bash. Use o **WSL 2** (Ubuntu), com o Docker Desktop integrado ao WSL, e clone o repositório dentro do WSL.

**Plano B, sem Docker:** `./local.sh` (só precisa do .NET 10 SDK) sobe o mesmo painel em http://localhost:8080, com tudo em memória. O que muda:
- o banco, o cache e a fila são estruturas em memória, com os mesmos tempos;
- a lentidão e a queda dos terceiros são ligadas dentro deles, não pela rede;
- as "2 instâncias" são um segundo conjunto de 6 vagas no mesmo processo.

Os números são praticamente os mesmos.

**Os testes:** `dotnet test` (nesta pasta) → 12 aprovados.

## O painel

- **Versão (v1 a v5):** liga as decisões até aquela versão do board. O v6 só muda o desenho, então não tem botão.
- **Carga:**
  - parada;
  - **jantar**: 40 cardápios, 4 pedidos e 20 posições por segundo;
  - **jantar 10×**: 400 cardápios por segundo.
- **Os problemas:** um grupo de botões para cada demonstração, na ordem dos slides.
  - Os botões **vermelhos** estragam algo (o pagamento lento, o restaurante fora).
  - Os **azuis** são as decisões, ligadas ou desligadas.
- **Gráficos:** o p95 (linha azul) e a % de erro (área vermelha) do cardápio e do pedido, nos últimos 60 s.
- **A cidade:** e, embaixo, cada instância com as vagas ocupadas ("app1: 6/6 vagas ocupadas") e o estado do circuit breaker.
- **Resultados:** o trace do último pedido, a corrida e o preço.
- **O que os apps contam:** o log do circuit breaker (ABERTO, MEIO-ABERTO, FECHADO).
- **Zerar tudo** volta ao v1, sem carga, com os terceiros normais.

## As demonstrações (medidas entre 24 e 26/11/2026, num MacBook com Docker Desktop)

Antes de cada demonstração, clique em **zerar tudo**. Os números variam com a máquina, mas o padrão (erro × normal) não. O primeiro pedido depois de subir leva ~150 ms a mais (o .NET compila na primeira chamada): faça um pedido de teste antes de medir.

### 1.6 · Um pedido (v1)

**Fazer um pedido** dá ✓ em **~525 ms**: preços (catálogo) ~1 ms, gravar ~1 ms, pagamento ~305 ms, restaurante ~155 ms, push ~63 ms. É um trace feito à mão.

### 2.2 · A cascata e o circuit breaker

Ligue **jantar** antes. Com o jantar normal: o cardápio dá 40 ok/s, com p95 ~36 ms, e o pedido ~520 ms.

| Clique | O que aparece (medido) |
|---|---|
| **Pagamento a 8 s** | Em ~3 s, **o cardápio dá 40 erros/s** e o app fica vermelho; as posições também caem. Os pedidos levam ~8,6 s. O app1 mostra **6/6 vagas ocupadas**. |
| **Timeout 3 s** | O pedido desiste em 3 s, mas **o cardápio continua com 40 erros/s** e o app1 com 6/6 vagas: chegam 4 pedidos/s, e cada um prende uma vaga por 3 s (4 × 3 = 12 vagas, e só há 6; a Lei de Little). Com 1 s (4 × 1 = 4), o cardápio voltaria sozinho, no limite: por isso o botão usa 3 s. |
| **Circuit breaker** | ABERTO em ~5 s (3 falhas de 3 s); o pedido falha em ~2 ms ("nem tentou"), e **o cardápio volta** em ~7 s (40 ok/s, p95 ~35 ms), com 1 ou 2 de 6 vagas. O log mostra ABERTO → MEIO-ABERTO → ABERTO a cada 10 s. Medido em 25/11/2026, no Docker e no plano B. |
| **Pagamento normal** | Em até 10 s: MEIO-ABERTO → **FECHADO**, e os pedidos voltam. |
| ✂ **Zerar**, jantar, **pagamento a 8 s** e **bulkhead no pagamento** | Sem timeout nenhum: o pagamento ganha um compartimento de **3 chamadas ao mesmo tempo**, e a quarta é recusada na hora. Embaixo do mapa, "pagamento 3/3" e 4 a 5 de 6 vagas; **o cardápio (40 ok/s, p95 ~35 ms) e as posições (20 ok/s) normais**; o pedido falha em ~2 ms. Isole a ameaça, não a vítima (o Hystrix da Netflix fazia um compartimento por dependência). Medido em 25/11/2026, no Docker e no plano B. |

### 3.2 · O aviso sai da cadeia

| Clique | O que aparece (medido) |
|---|---|
| **Restaurante a 3 s** + Fazer um pedido | ~3,5 s (restaurante ~3,15 s). Com o jantar ligado, o cardápio volta a dar erro: a mesma cascata, pelo restaurante. |
| **Restaurante fora** + Fazer um pedido | ✗ em ~305 ms: "O restaurante não respondeu: o pedido não entrou." |
| **Aviso na fila** + Fazer um pedido | ✓ em ~310 ms: "restaurante e push · na fila". Com o jantar, a fila cresce ~4 por segundo (~20 em 5 s, ~40 em 10 s), no painel e no RabbitMQ. |
| **Restaurante normal** | A fila esvazia em menos de 10 s. O número do painel vem da API do RabbitMQ, que atualiza a cada ~5 s. |

### 4.3 · Sexta, 20h

Ligue **jantar 10×**, em v1.

| Clique | O que aparece (medido) |
|---|---|
| (nada) | O cardápio **0 ok/s e ~400 erros/s**. O pedido fica lento junto (~2,5 s): as 6 vagas estão no cardápio. |
| **Cache** | **400 ok/s, p95 ~2 ms.** O pedido volta a ~520 ms. |
| **2 instâncias** (com o cache) | Continua normal. |
| Cache desligado, com as 2 instâncias | Melhora, mas não resolve: ~320 ok/s e ~15 erros/s, com **p95 ~2 s**; o pedido ~2,4 s. As instâncias dobram as vagas; o cache tira o banco do caminho. |
| **Mudar um preço** (com o cache ligado; pode parar a carga) | O cardápio mostra **o preço antigo por ~10 s** (10,1 s na medida: a validade do cache) e depois o novo. Sem o cache, mostra o novo na hora. |

### 5.4 · A corrida

| Clique | O que aparece (medido) |
|---|---|
| **50 entregadores aceitam** (sem a condição) | **6 vencedores**, um por vaga do app1 (12 com 2 instâncias), em 3 de 3 rodadas. O pedido fica com o último que gravou. |
| **Condição na gravação** + 50 entregadores | **1 vencedor**, 49 recusados ("já aceito por outro entregador"), em todas as rodadas. |

O aceite sem a condição lê, espera 50 ms e grava, para deixar a janela da corrida visível. Com a condição, é um único `UPDATE … WHERE entregador_id IS NULL` (`src/Rango.Pedidos/Dados.cs`).

### v5 · A localização sai

**v5** com jantar: as posições vão para o serviço de localização (Redis), e não para o PostgreSQL. No mapa, os entregadores ficam verdes. O pedido fica em ~305 ms (o aviso na fila). Serve para ver que o v5 roda.

### 6.5 · O núcleo em módulos (opcional, no terminal)

```bash
./mostrar-atalho.sh
```

1. Numa cópia temporária, o módulo Pedidos usa a classe de dados do Catálogo ("é só um SELECT, é mais rápido"). O `dotnet build` falha: **`error CS0122: "DadosDoCatalogoNoPostgres" é inacessível devido ao seu nível de proteção`**.
2. Com o Docker no ar, o usuário `pedidos` tenta `SELECT preco FROM catalogo.itens`: **`ERROR: permission denied for schema catalogo`**.

Leva ~2 s. Os arquivos da pasta não mudam.

## O que é simplificado

- A carga é a escala de um notebook: 40 cardápios/s, não 30 mil.
- **As 6 vagas são um limite explícito** (o `ConcurrencyLimiter` do .NET, em `src/Rango.Api/Vagas.cs`). No .NET, uma chamada assíncrona não prende uma thread enquanto espera; em produção, o que acaba costuma ser o thread pool (código síncrono esperando a rede), o pool de conexões, ou um limite como este. O limite deixa a demonstração previsível.
- O "log de eventos (Kafka)" do v5 e a "réplica de leitura" do v4 estão no board, mas **não** rodam aqui.
- O app descarta uma requisição que esperou mais de 2,5 s por uma vaga: o cliente já desistiu, e o servidor não gasta uma vaga com ela.
- Os terceiros são falsos; o que é real é a rede entre o app e eles (Toxiproxy).

## Se algo der errado

| Sintoma | O que fazer |
|---|---|
| `O Docker não está rodando` | Abra o Docker Desktop, ou use o plano B (`./local.sh`). |
| A primeira subida falha ao baixar as imagens ou os pacotes | A rede bloqueia o `mcr.microsoft.com` ou o NuGet: use outra rede, ou o plano B (que só precisa do SDK já instalado e dos pacotes já baixados). |
| A porta 8080 está ocupada | Outro painel no ar (o plano B, por exemplo): feche-o, ou rode `lsof -i :8080`. |
| O painel abre, mas nada responde | `docker compose logs app1 painel`. Os apps esperam o PostgreSQL e o RabbitMQ ficarem prontos (~10 s). |
| O cardápio continua com erro depois de desligar o problema | Espere ~10 s: os pedidos presos precisam terminar. Ou clique em zerar tudo. |
| Quero começar do zero | `./parar.sh` e `./subir.sh`. |
