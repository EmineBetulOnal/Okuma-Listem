# Derleme bağlamı depo kök dizinidir: docker build -f src/Workers/OkumaListem.Worker/Dockerfile .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/Shared/ src/Shared/
COPY src/Workers/ src/Workers/
RUN dotnet publish src/Workers/OkumaListem.Worker/OkumaListem.Worker.csproj -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
USER app
ENTRYPOINT ["dotnet", "OkumaListem.Worker.dll"]
