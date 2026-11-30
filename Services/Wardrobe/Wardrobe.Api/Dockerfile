# Збірка з КОРЕНЯ репозиторію:
#   docker build -t wardrobe-api:v1 -f Services/Wardrobe/Wardrobe.Api/Dockerfile .
# Етап 1: SDK лише компілює. Спершу копіюються тільки .csproj і виконується restore:
# цей шар кешується, тому при зміні коду залежності не завантажуються заново.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY ["Services/Wardrobe/Wardrobe.Api/Wardrobe.Api.csproj", "Services/Wardrobe/Wardrobe.Api/"]
COPY ["Services/Wardrobe/Wardrobe.Bll/Wardrobe.Bll.csproj", "Services/Wardrobe/Wardrobe.Bll/"]
COPY ["Services/Wardrobe/Wardrobe.Dal/Wardrobe.Dal.csproj", "Services/Wardrobe/Wardrobe.Dal/"]
COPY ["Services/Wardrobe/Wardrobe.Domain/Wardrobe.Domain.csproj", "Services/Wardrobe/Wardrobe.Domain/"]
COPY ["Platform.ServiceDefaults/Platform.ServiceDefaults.csproj", "Platform.ServiceDefaults/"]
COPY ["Platform.EventBus/Platform.EventBus.csproj", "Platform.EventBus/"]
RUN dotnet restore "Services/Wardrobe/Wardrobe.Api/Wardrobe.Api.csproj"
COPY . .
WORKDIR "/src/Services/Wardrobe/Wardrobe.Api"
RUN dotnet build "Wardrobe.Api.csproj" -c Release -o /app/build --no-restore

# Етап 2: публікація
FROM build AS publish
RUN dotnet publish "Wardrobe.Api.csproj" -c Release -o /app/publish /p:UseAppHost=false --no-restore

# Етап 3: фінальний образ aspnet (без SDK), слухає порт 8080
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "Wardrobe.Api.dll"]
