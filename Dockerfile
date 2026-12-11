# Imagen de la API. Las migraciones van embebidas en el binario y se
# aplican solas al arrancar.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/Turnos.Api/Turnos.Api.csproj src/Turnos.Api/
RUN dotnet restore src/Turnos.Api/Turnos.Api.csproj
COPY src/ src/
COPY db/migraciones/ db/migraciones/
RUN dotnet publish src/Turnos.Api/Turnos.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "Turnos.Api.dll"]
