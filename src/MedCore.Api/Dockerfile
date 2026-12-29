# Build
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY ["src/MedCore.Domain/MedCore.Domain.csproj", "src/MedCore.Domain/"]
COPY ["src/MedCore.Application/MedCore.Application.csproj", "src/MedCore.Application/"]
COPY ["src/MedCore.Infrastructure/MedCore.Infrastructure.csproj", "src/MedCore.Infrastructure/"]
COPY ["src/MedCore.Api/MedCore.Api.csproj", "src/MedCore.Api/"]
RUN dotnet restore "src/MedCore.Api/MedCore.Api.csproj"

COPY . .
RUN dotnet publish "src/MedCore.Api/MedCore.Api.csproj" -c Release -o /app/publish /p:UseAppHost=false

# Runtime
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
ENV ASPNETCORE_URLS=http://+:8080
ENV ASPNETCORE_ENVIRONMENT=Production
EXPOSE 8080
COPY --from=build /app/publish .
RUN mkdir -p /app/var/uploads /app/var/outbox
ENTRYPOINT ["dotnet", "MedCore.Api.dll"]
