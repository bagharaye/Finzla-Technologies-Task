FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY src/TransactionIngestion.Api/TransactionIngestion.Api.csproj ./TransactionIngestion.Api/
RUN dotnet restore ./TransactionIngestion.Api/TransactionIngestion.Api.csproj

COPY src/TransactionIngestion.Api/ ./TransactionIngestion.Api/
RUN dotnet publish ./TransactionIngestion.Api/TransactionIngestion.Api.csproj \
    -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "TransactionIngestion.Api.dll"]
