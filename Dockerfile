FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY AetherHost.csproj ./
RUN dotnet restore
COPY *.cs ./
RUN dotnet publish AetherHost.csproj --no-restore -c Release -o /app
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
RUN mkdir -p /data && chown app:app /data
COPY --from=build /app/ ./
USER app
EXPOSE 10000
ENTRYPOINT ["dotnet", "AetherHost.dll"]
