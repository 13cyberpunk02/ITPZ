# Образ API ИТПЗ.  docker build -t itpz-api .
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src

# Сначала только проекты - слой восстановления пакетов кэшируется.
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/Itpz.Domain/Itpz.Domain.csproj src/Itpz.Domain/
COPY src/Itpz.Application/Itpz.Application.csproj src/Itpz.Application/
COPY src/Itpz.Infrastructure/Itpz.Infrastructure.csproj src/Itpz.Infrastructure/
COPY src/Itpz.Api/Itpz.Api.csproj src/Itpz.Api/
RUN dotnet restore src/Itpz.Api/Itpz.Api.csproj

COPY src/ src/
RUN dotnet publish src/Itpz.Api/Itpz.Api.csproj -c Release -o /app --no-restore -p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS runtime
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080 \
    ASPNETCORE_ENVIRONMENT=Production
COPY --from=build /app .
# Логи Serilog пишутся в /app/logs - вынесены в том; каталог доступен пользователю приложения.
RUN mkdir -p /app/logs && chown $APP_UID /app/logs
VOLUME /app/logs
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "Itpz.Api.dll"]
