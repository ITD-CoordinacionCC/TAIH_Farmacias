# Imagen de Farmacia.Dispensacion.Api. Se construye desde la raíz del repositorio:
#   docker build -f src/Farmacia.Dispensacion.Api/Dockerfile .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Primero solo los .csproj, para que la restauración quede en caché mientras no cambien las dependencias.
COPY src/Farmacia.Dispensacion.Domain/Farmacia.Dispensacion.Domain.csproj src/Farmacia.Dispensacion.Domain/
COPY src/Farmacia.Dispensacion.Application/Farmacia.Dispensacion.Application.csproj src/Farmacia.Dispensacion.Application/
COPY src/Farmacia.Dispensacion.Infrastructure/Farmacia.Dispensacion.Infrastructure.csproj src/Farmacia.Dispensacion.Infrastructure/
COPY src/Farmacia.Dispensacion.Api/Farmacia.Dispensacion.Api.csproj src/Farmacia.Dispensacion.Api/
RUN dotnet restore src/Farmacia.Dispensacion.Api/Farmacia.Dispensacion.Api.csproj

COPY src/Farmacia.Dispensacion.Domain/ src/Farmacia.Dispensacion.Domain/
COPY src/Farmacia.Dispensacion.Application/ src/Farmacia.Dispensacion.Application/
COPY src/Farmacia.Dispensacion.Infrastructure/ src/Farmacia.Dispensacion.Infrastructure/
COPY src/Farmacia.Dispensacion.Api/ src/Farmacia.Dispensacion.Api/
RUN dotnet publish src/Farmacia.Dispensacion.Api/Farmacia.Dispensacion.Api.csproj \
    -c Release -o /app --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0
# Npgsql busca la biblioteca de Kerberos al conectar; sin ella escribe un "Error:" inofensivo en el log.
RUN apt-get update \
    && apt-get install -y --no-install-recommends libgssapi-krb5-2 \
    && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build /app .
# Puerto asignado a Farmacia en el contrato del hospital (sección 5). HTTP_PORTS se vacía para que no compita.
ENV ASPNETCORE_URLS=http://+:5109 \
    ASPNETCORE_HTTP_PORTS=
EXPOSE 5109
USER app
# La imagen no trae curl; bash abre el socket y busca "Healthy" en la respuesta de /salud.
HEALTHCHECK --interval=10s --timeout=5s --start-period=20s --retries=6 \
    CMD ["bash", "-c", "exec 3<>/dev/tcp/127.0.0.1/5109 && printf 'GET /salud HTTP/1.0\\r\\nHost: localhost\\r\\n\\r\\n' >&3 && grep -q Healthy <&3"]
ENTRYPOINT ["dotnet", "Farmacia.Dispensacion.Api.dll"]
