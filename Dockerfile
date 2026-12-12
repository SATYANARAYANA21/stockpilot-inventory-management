FROM node:22-bookworm-slim AS frontend
WORKDIR /src/web
COPY web/package*.json ./
RUN npm ci
COPY web/ ./
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY api/StockPilot.Api.csproj api/
RUN dotnet restore api/StockPilot.Api.csproj
COPY api/ api/
RUN dotnet publish api/StockPilot.Api.csproj -c Release --no-restore -o /out -p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
ENV ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_HTTP_PORTS=8080 \
    Database__Provider=PostgreSQL
EXPOSE 8080
COPY --from=build /out/ ./
COPY --from=frontend /src/web/dist/ ./wwwroot/
COPY --chmod=755 scripts/render-start.sh /app/render-start.sh
USER $APP_UID
ENTRYPOINT ["/app/render-start.sh"]
