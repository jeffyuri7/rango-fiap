# O Rango em .NET 10: uma imagem só, com os quatro executáveis (o app, os terceiros, a localização e o painel).
# O docker-compose.yml escolhe qual roda em cada container.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Directory.Build.props Rango.slnx ./
COPY src/ src/
RUN dotnet publish src/Rango.Api -c Release -o /app/api \
 && dotnet publish src/Rango.Terceiros -c Release -o /app/terceiros \
 && dotnet publish src/Rango.Localizacao -c Release -o /app/localizacao \
 && dotnet publish src/Rango.Painel -c Release -o /app/painel

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app /app
ENV DOTNET_gcServer=0
