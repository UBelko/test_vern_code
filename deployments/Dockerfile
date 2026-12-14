FROM mcr.microsoft.com/dotnet/sdk:9.0-alpine AS build
WORKDIR /src
COPY global.json Directory.Build.props ./
COPY Common/Common.csproj Common/packages.lock.json Common/
COPY DataAccessLayer/DataAccessLayer.csproj DataAccessLayer/packages.lock.json DataAccessLayer/
COPY WebApi/WebApi.csproj WebApi/packages.lock.json WebApi/
RUN dotnet restore WebApi/WebApi.csproj --locked-mode
COPY Common/ Common/
COPY DataAccessLayer/ DataAccessLayer/
COPY WebApi/ WebApi/
COPY docs/openapi.json docs/
RUN dotnet publish WebApi/WebApi.csproj -c Release --no-restore -o /publish -p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:9.0-alpine
WORKDIR /app
COPY --from=build /publish/ ./
USER app
EXPOSE 8080
ENTRYPOINT ["dotnet", "WebApi.dll"]
