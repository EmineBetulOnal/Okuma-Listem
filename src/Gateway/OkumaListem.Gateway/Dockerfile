# Derleme bağlamı depo kök dizinidir: docker build -f src/Gateway/OkumaListem.Gateway/Dockerfile .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/Shared/ src/Shared/
COPY src/Gateway/ src/Gateway/
RUN dotnet publish src/Gateway/OkumaListem.Gateway/OkumaListem.Gateway.csproj -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER app
ENTRYPOINT ["dotnet", "OkumaListem.Gateway.dll"]
