# CDU-26 · Recepción Técnica de Lotes desde Almacén

| Campo | Valor |
|-------|-------|
| **ID** | CDU-26 |
| **Actor principal** | Encargado de Farmacia |
| **Tipo de operación** | Escritura (Ingreso) |
| **Módulos involucrados** | Almacén General |
| **Grupo funcional** | Inventario, red fría y abasto |
| **Microservicio** | `Farmacia.CatalogoInventario.Api` |
| **Rama de trabajo** | `feature/angelornelas16` |
| **Responsable** | @AngelOrnelas16 |

## Descripción y efecto

Verifica físicamente contra la remisión de Almacén: número de lote, caducidad, empaque íntegro, registro sanitario y temperatura de arribo antes de sumar al inventario activo.

## Criterios de aceptación

- [ ] Verifica lote, caducidad, empaque, registro sanitario y temperatura contra la remisión.
- [ ] Un rechazo genera un acta de rechazo técnico.
- [ ] Los lotes aceptados entran al inventario activo.

## Flujo principal

1. _Por definir por el responsable del CDU._

## Flujos alternos / excepciones

- _Por definir._

## Definición de terminado

- [ ] Código en la rama del CDU con pruebas unitarias.
- [ ] Pull request hacia `develop` aprobado y con CI en verde.
- [ ] Documento del CDU actualizado (flujo principal y alternos).

Documento: `docs/casos-de-uso/CDU-26-recepcion-tecnica-lotes.md`