FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /source
# Project files first, so packages are only restored again when a project file changes.
COPY Shop.Defaults/Shop.Defaults.csproj Shop.Defaults/
COPY Payments.Api/Payments.Api.csproj Payments.Api/
RUN dotnet restore Payments.Api/Payments.Api.csproj
COPY Shop.Defaults/ Shop.Defaults/
COPY Payments.Api/ Payments.Api/
RUN dotnet publish Payments.Api/Payments.Api.csproj -c Release -o /app --no-restore

# Chiseled: no shell and no package manager. "extra" adds ICU, which SqlClient needs.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled-extra
WORKDIR /app
COPY --from=build /app .
# A number and not a name, so Kubernetes can check runAsNonRoot.
USER 1654
# 8080 is for requests. 8081 is for metrics and the deep health check, so never publish it.
ENV ASPNETCORE_HTTP_PORTS=8080;8081
ENTRYPOINT ["dotnet", "Payments.Api.dll"]
