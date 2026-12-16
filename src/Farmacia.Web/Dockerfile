# Imagen de Farmacia.Web. Se construye desde la raíz del repositorio:
#   docker build -f src/Farmacia.Web/Dockerfile .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY src/Farmacia.Dispensacion.Domain/Farmacia.Dispensacion.Domain.csproj src/Farmacia.Dispensacion.Domain/
COPY src/Farmacia.Web/Farmacia.Web.csproj src/Farmacia.Web/
RUN dotnet restore src/Farmacia.Web/Farmacia.Web.csproj

COPY src/Farmacia.Dispensacion.Domain/ src/Farmacia.Dispensacion.Domain/
COPY src/Farmacia.Web/ src/Farmacia.Web/
# El reporte de dependencias va incrustado en la web (Sistema › Estado de servicios).
COPY docs/dependencias.md docs/
RUN dotnet publish src/Farmacia.Web/Farmacia.Web.csproj \
    -c Release -o /app --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0
# Carpeta de las llaves que cifran la cookie de sesión; compose la monta en un volumen para que las sesiones
# sobrevivan a reconstruir la imagen. Se crea aquí para que el volumen nazca con dueño "app".
RUN mkdir -p /home/app/.aspnet/DataProtection-Keys && chown -R app:app /home/app/.aspnet
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://+:5209 \
    ASPNETCORE_HTTP_PORTS=
EXPOSE 5209
USER app
HEALTHCHECK --interval=10s --timeout=5s --start-period=15s --retries=6 \
    CMD ["bash", "-c", "exec 3<>/dev/tcp/127.0.0.1/5209 && printf 'GET /salud HTTP/1.0\\r\\nHost: localhost\\r\\n\\r\\n' >&3 && grep -q Healthy <&3"]
ENTRYPOINT ["dotnet", "Farmacia.Web.dll"]
