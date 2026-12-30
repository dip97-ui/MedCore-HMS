# One image, one URL: the Angular client is built first and published into the
# API's wwwroot, so a single process serves both the app and the API.
#
# The hosted demo runs on SQLite (Database__Provider=Sqlite) because no free
# hosting tier gives SQL Server the memory it needs. SQL Server stays the
# production target and is selected by configuration.

FROM node:22-slim AS web
WORKDIR /src/web
RUN corepack enable
COPY web/package.json web/pnpm-lock.yaml web/pnpm-workspace.yaml ./
RUN pnpm install --frozen-lockfile
COPY web/ ./
RUN pnpm build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS api
WORKDIR /src
COPY src/MedCore.Domain/MedCore.Domain.csproj src/MedCore.Domain/
COPY src/MedCore.Application/MedCore.Application.csproj src/MedCore.Application/
COPY src/MedCore.Infrastructure/MedCore.Infrastructure.csproj src/MedCore.Infrastructure/
COPY src/MedCore.Api/MedCore.Api.csproj src/MedCore.Api/
RUN dotnet restore src/MedCore.Api/MedCore.Api.csproj
COPY src/ src/
RUN dotnet publish src/MedCore.Api/MedCore.Api.csproj -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=api /app/publish ./
COPY --from=web /src/web/dist/medcore-web/browser/ ./wwwroot/
RUN mkdir -p /app/data /app/var/uploads /app/var/outbox

ENV ASPNETCORE_ENVIRONMENT=Production \
    Database__Provider=Sqlite \
    ConnectionStrings__Default="Data Source=/app/data/medcore.db" \
    Seed__Enabled=true \
    Storage__UploadPath=/app/var/uploads \
    Storage__OutboxPath=/app/var/outbox

EXPOSE 8080
ENTRYPOINT ["sh", "-c", "ASPNETCORE_URLS=http://+:${PORT:-8080} exec dotnet MedCore.Api.dll"]
