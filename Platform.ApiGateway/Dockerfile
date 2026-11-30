# Збірка з КОРЕНЯ репозиторію:
#   docker build -t gateway:v1 -f Platform.ApiGateway/Dockerfile .
# Етап 1: SDK лише компілює. Спершу копіюються тільки .csproj і виконується restore:
# цей шар кешується, тому при зміні коду залежності не завантажуються заново.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY ["Platform.ApiGateway/Platform.ApiGateway.csproj", "Platform.ApiGateway/"]
COPY ["Platform.ServiceDefaults/Platform.ServiceDefaults.csproj", "Platform.ServiceDefaults/"]
RUN dotnet restore "Platform.ApiGateway/Platform.ApiGateway.csproj"
COPY . .
WORKDIR "/src/Platform.ApiGateway"
RUN dotnet build "Platform.ApiGateway.csproj" -c Release -o /app/build --no-restore

# Етап 2: публікація
FROM build AS publish
RUN dotnet publish "Platform.ApiGateway.csproj" -c Release -o /app/publish /p:UseAppHost=false --no-restore

# Етап 3: фінальний образ aspnet (без SDK), слухає порт 8080
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "Platform.ApiGateway.dll"]
