# CDU-23 · Detección de Desabasto y Solicitud de Resurtido a Almacén General

| Campo | Valor |
|-------|-------|
| **ID** | CDU-23 |
| **Actor principal** | Sistema Automatizado / Encargado de Farmacia |
| **Tipo de operación** | Lectura / Escritura (Solicitud) |
| **Módulos involucrados** | Almacén General, Consulta Externa |
| **Grupo funcional** | Inventario, red fría y abasto |
| **Microservicio** | `Farmacia.CatalogoInventario.Api` |
| **Rama de trabajo** | `feature/angelornelas16` |
| **Responsable** | @AngelOrnelas16 |

## Descripción y efecto

Al detectar existencia en cero, stock mínimo crítico o imposibilidad de surtir recetas, envía automáticamente una solicitud formal de resurtido a Almacén General con cantidad, urgencia y vales vinculados.

## Criterios de aceptación

- [ ] Detecta automáticamente existencia en cero, stock por debajo del mínimo crítico o recetas sin surtir por desabasto.
- [ ] Genera y envía una solicitud formal de resurtido a Almacén General especificando clave institucional, cantidad requerida, nivel de urgencia y folios de vales vinculados.
- [ ] Registra la solicitud en la bitácora de requerimientos intermodulares para seguimiento.

## Flujo principal

1. _Por definir por el responsable del CDU._

## Flujos alternos / excepciones

- _Por definir._

## Definición de terminado

- [ ] Código en la rama del CDU con pruebas unitarias.
- [ ] Pull request hacia `develop` aprobado y con CI en verde.
- [ ] Documento del CDU actualizado (flujo principal y alternos).

Documento: `docs/casos-de-uso/CDU-23-deteccion-desabasto-resurtido.md`