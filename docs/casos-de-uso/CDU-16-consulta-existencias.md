# CDU-16 · Consulta Masiva de Existencias y Catálogo

| Campo | Valor |
|-------|-------|
| **ID** | CDU-16 |
| **Actor principal** | Médicos / Servicios Clínicos |
| **Tipo de operación** | Lectura Masiva (High QPS) |
| **Módulos involucrados** | Consulta Externa, Urgencias, Piso, Quirófano |
| **Grupo funcional** | Inventario, red fría y abasto |
| **Microservicio** | `Farmacia.Dispensacion.Api` (dominio: catálogo e inventario) |
| **Rama de trabajo** | `feature/22041153ems` |
| **Responsable** | @22041153ems |

## Descripción y efecto

Consulta concurrente de existencias y disponibilidad por clave institucional (o sustitutos) optimizada en memoria/Redis para soportar 80,000 usuarios simultáneos.

## Criterios de aceptación

- [ ] Consulta disponibilidad por clave institucional (y claves sustitutas equivalentes) usando caché L1 (memoria) y L2 (Redis) para soportar 80,000 usuarios simultáneos.
  - Parcial: la caché es solo en memoria (L1, 15 segundos, se invalida al mover stock). No hay Redis (L2) ni prueba de carga de 80,000 usuarios.
- [x] Las lecturas resueltas en caché no llegan a la base de datos relacional.
- [x] La caché se invalida o actualiza automáticamente cuando cambia el stock disponible.

## Flujo principal

1. _Por definir por el responsable del CDU._

## Flujos alternos / excepciones

- _Por definir._

## Definición de terminado

- [x] Código en la rama del CDU con pruebas unitarias.
- [x] Pull request hacia `develop` aprobado y con CI en verde.
- [x] Documento del CDU actualizado (flujo principal y alternos).
