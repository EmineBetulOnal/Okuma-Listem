# Derleme bağlamı depo kök dizinidir: docker build -f src/Tools/OkumaListem.Migrator/Dockerfile .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/Tools/ src/Tools/
COPY db/migrations/ db/migrations/
RUN dotnet publish src/Tools/OkumaListem.Migrator/OkumaListem.Migrator.csproj -c Release -o /app

FROM mcr.microsoft.com/dotnet/runtime:10.0
WORKDIR /app
COPY --from=build /app .
USER app
ENTRYPOINT ["dotnet", "OkumaListem.Migrator.dll"]
