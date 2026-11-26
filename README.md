# Design de Sistemas & Infraestrutura · FIAP · as demonstrações

O código das demonstrações feitas ao vivo nas aulas, para você subir na sua máquina e refazer cada uma: ligar a carga, estragar uma peça, ligar a decisão e ver o efeito no painel. Uma pasta por aula.

| Pasta | Aula | O que é |
|---|---|---|
| [`rango/`](rango/README.md) | 1 · Arquitetura distribuída na prática | o Rango, app de delivery em C# (.NET 10): um monólito modular com nginx, PostgreSQL, Redis, RabbitMQ e Toxiproxy, e um painel no navegador |

Todos os dados são fictícios.

## Começando

**1. Clone** este repositório (ou baixe o ZIP).

**2. O que instalar:**

| Ferramenta | Para quê | Conferir |
|---|---|---|
| **Docker** (Docker Desktop no Mac e no Windows) | subir as demonstrações com as peças de verdade | `docker info` |
| **.NET 10 SDK**, opcional | rodar os testes e o modo sem Docker (`./local.sh`) | `dotnet --version` (10.x) |
| um terminal **bash** | os scripts (`.sh`) | `bash --version` |

- **Mac e Linux:** o terminal de sempre.
- **Windows:** use o **WSL 2** (Ubuntu), com o Docker Desktop integrado ao WSL (*Settings → Resources → WSL integration*), e clone o repositório **dentro** do WSL.
- **A primeira subida** baixa as imagens do .NET e os pacotes do NuGet: use uma rede sem bloqueio.

**3. Suba a demonstração da aula** e siga o README da pasta. Por exemplo, a da aula 1:

```bash
cd rango
./subir.sh      # abre o painel em http://localhost:8080
./parar.sh      # quando terminar
```

Sem Docker, `./local.sh` sobe o mesmo painel com tudo em memória (precisa do .NET 10 SDK).
