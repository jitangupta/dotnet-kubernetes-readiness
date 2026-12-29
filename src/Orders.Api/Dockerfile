FROM mcr.microsoft.com/dotnet/sdk:10.0
WORKDIR /source
COPY . .
RUN dotnet publish Orders.Api/Orders.Api.csproj -c Release -o /app
WORKDIR /app
ENV ASPNETCORE_URLS=http://+:8080
ENTRYPOINT ["dotnet", "Orders.Api.dll"]
