# Збірка з КОРЕНЯ репозиторію:
#   docker build -t auth-api:v1 -f Services/Auth/Auth.Api/Dockerfile .
# Етап 1: SDK лише компілює. Спершу копіюються тільки .csproj і виконується restore:
# цей шар кешується, тому при зміні коду залежності не завантажуються заново.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY ["Services/Auth/Auth.Api/Auth.Api.csproj", "Services/Auth/Auth.Api/"]
COPY ["Platform.ServiceDefaults/Platform.ServiceDefaults.csproj", "Platform.ServiceDefaults/"]
RUN dotnet restore "Services/Auth/Auth.Api/Auth.Api.csproj"
COPY . .
WORKDIR "/src/Services/Auth/Auth.Api"
RUN dotnet build "Auth.Api.csproj" -c Release -o /app/build --no-restore

# Етап 2: публікація
FROM build AS publish
RUN dotnet publish "Auth.Api.csproj" -c Release -o /app/publish /p:UseAppHost=false --no-restore

# Етап 3: фінальний образ aspnet (без SDK), слухає порт 8080
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "Auth.Api.dll"]
