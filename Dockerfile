# Multi-stage build for the RushHour API (.NET 8)
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY src/RushHour.Api/RushHour.Api.csproj src/RushHour.Api/
RUN dotnet restore src/RushHour.Api/RushHour.Api.csproj

COPY src/ src/
RUN dotnet publish src/RushHour.Api/RushHour.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
COPY --from=build /app .
EXPOSE 8080
ENTRYPOINT ["dotnet", "RushHour.Api.dll"]
