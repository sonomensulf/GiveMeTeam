
# Этап сборки
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build

WORKDIR /src

# Копируем проекты
COPY GiveMeTeam.slnx ./
COPY Api/Api.csproj Api/
COPY Data/Data.csproj Data/
COPY Domain/Domain.csproj Domain/

# Восстанавливаем зависимости
RUN dotnet restore Api/Api.csproj

# Копируем исходный код
COPY Api/ Api/
COPY Data/ Data/
COPY Domain/ Domain/

# Публикуем API
RUN dotnet publish Api/Api.csproj \
    -c Release \
    -o /app/publish

# Этап запуска
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime

WORKDIR /app

COPY --from=build /app/publish .

ENV ASPNETCORE_URLS=http://+:8080

EXPOSE 8080

ENTRYPOINT ["dotnet", "Api.dll"]
