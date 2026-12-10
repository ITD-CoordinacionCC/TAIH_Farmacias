# CDU-21 · Bitácora de Requerimientos Intermodulares (Qué Pedir)

| Campo | Valor |
|-------|-------|
| **ID** | CDU-21 |
| **Actor principal** | Sistema Automatizado / Encargado de Farmacia |
| **Tipo de operación** | Lectura / Escritura (Bitácora) |
| **Módulos involucrados** | Almacén General, Consulta Externa, Piso Hospitalario, Quirófano, Urgencias |
| **Grupo funcional** | Inventario, red fría y abasto |
| **Microservicio** | `Farmacia.CatalogoInventario.Api` |
| **Rama de trabajo** | `feature/angelornelas16` |
| **Responsable** | @AngelOrnelas16 |

## Descripción y efecto

Consolida en una bitácora operativa qué insumos, reposiciones por baja técnica, lotes o datos clínicos debe pedir Farmacia a Almacén General y demás módulos hospitalarios.

## Criterios de aceptación

- [ ] Consolida automáticamente los requerimientos pendientes generados por bajas técnicas, stock mínimo crítico, vales sin surtir y datos clínicos faltantes.
- [ ] Clasifica cada requerimiento por módulo destino (Almacén General, Consulta Externa, Piso, Quirófano o Urgencias), prioridad y estado de atención.
- [ ] Permite auditar y actualizar el estatus de cada requerimiento hasta su cumplimiento.

## Flujo principal

1. _Por definir por el responsable del CDU._

## Flujos alternos / excepciones

- _Por definir._

## Definición de terminado

- [ ] Código en la rama del CDU con pruebas unitarias.
- [ ] Pull request hacia `develop` aprobado y con CI en verde.
- [ ] Documento del CDU actualizado (flujo principal y alternos).

Documento: `docs/casos-de-uso/CDU-21-bitacora-requerimientos-intermodulares.md`