# Farmacia.Dispensacion.Api

API REST del Servicio de Farmacias (.NET 10, puerto 5109). Cómo levantarla y llamarla desde otro módulo está en el
[README principal](../../README.md).

| Proyecto | Qué tiene |
|----------|-----------|
| `Farmacia.Dispensacion.Api` | Controladores, autenticación, manejo de errores, procesos en segundo plano y el hub de eventos (`Hubs/`) |
| `Farmacia.Dispensacion.Application` | Commands y queries (MediatR) y sus validadores, en `Features/` |
| `Farmacia.Dispensacion.Domain` | Entidades, enumeraciones y excepciones |
| `Farmacia.Dispensacion.Infrastructure` | Persistencia (escritura y réplica de lectura) y clientes de otros módulos (`ExternalClients/`) |

En modo Development, Swagger (`/swagger`) muestra todos los endpoints.

Además de REST:

- `GET /salud`: la API está arriba y alcanza la base (lo usa Docker).
- `/hubs/eventos` (SignalR): avisa en vivo cada registro nuevo de la bitácora intermodular. Requiere token del
  hospital (por encabezado, o `?access_token=` al abrir el WebSocket). El cliente escucha el mensaje `evento`:
  `{ bitacoraId, tipoOperacion, moduloOrigen, moduloDestino, referenciaId, fecha }`.

Más detalle en la [arquitectura](../../docs/arquitectura.md) y en los [casos de uso](../../docs/casos-de-uso/README.md).
