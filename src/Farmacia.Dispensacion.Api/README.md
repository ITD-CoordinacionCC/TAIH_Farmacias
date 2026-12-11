# Farmacia.Dispensacion.Api

API REST del Servicio de Farmacias (.NET 10, puerto 5109). Cómo levantarla y llamarla desde otro módulo está en el
[README principal](../../README.md).

| Proyecto | Qué tiene |
|----------|-----------|
| `Farmacia.Dispensacion.Api` | Controladores, autenticación, manejo de errores y procesos en segundo plano |
| `Farmacia.Dispensacion.Application` | Commands y queries (MediatR) y sus validadores, en `Features/` |
| `Farmacia.Dispensacion.Domain` | Entidades, enumeraciones y excepciones |
| `Farmacia.Dispensacion.Infrastructure` | Persistencia (escritura y réplica de lectura) y clientes de otros módulos (`ExternalClients/`) |

En modo Development, Swagger (`/swagger`) muestra todos los endpoints.

Más detalle en la [arquitectura](../../docs/arquitectura.md) y en los [casos de uso](../../docs/casos-de-uso/README.md).
