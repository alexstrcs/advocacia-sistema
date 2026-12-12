# Imagem única do sistema. Cada escritório roda um container próprio, com a sua pasta (banco, arquivos, chaves, backups).
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/Advocacia.Api/Advocacia.Api.csproj src/Advocacia.Api/
RUN dotnet restore src/Advocacia.Api/Advocacia.Api.csproj
COPY src/Advocacia.Api/ src/Advocacia.Api/
RUN dotnet publish src/Advocacia.Api/Advocacia.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://+:8080 \
    Escritorio__Pasta=/escritorio
VOLUME /escritorio
EXPOSE 8080
USER app
ENTRYPOINT ["dotnet", "Advocacia.Api.dll"]
