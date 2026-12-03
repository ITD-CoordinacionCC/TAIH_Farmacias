# CDU-29 · Auditoría e Inventario Físico Cíclico (Conciliación de Kardex)

| Campo | Valor |
|-------|-------|
| **ID** | CDU-29 |
| **Actor principal** | Supervisor de Farmacia |
| **Tipo de operación** | Lectura / Escritura (Auditoría) |
| **Módulos involucrados** | Seguridad Informática, Almacén General |
| **Grupo funcional** | Inventario, red fría y abasto |
| **Microservicio** | `Farmacia.CatalogoInventario.Api` |
| **Rama de trabajo** | `feature/angelornelas16` |
| **Responsable** | @AngelOrnelas16 |

## Descripción y efecto

Programa y ejecuta conteos físicos cíclicos comparando existencia real en anaquel o bóveda contra el kardex digital para registrar ajustes justificados de diferencias o mermas.

## Criterios de aceptación

- [ ] Genera hojas de conteo físico por ubicación (anaquel, red fría o bóveda) sin mostrar saldo teórico previo.
- [ ] Calcula automáticamente diferencias entre conteo físico y kardex digital.
- [ ] Registra ajustes justificados con pista de auditoría enviada a Seguridad Informática.

## Flujo principal

1. _Por definir por el responsable del CDU._

## Flujos alternos / excepciones

- _Por definir._

## Definición de terminado

- [ ] Código en la rama del CDU con pruebas unitarias.
- [ ] Pull request hacia `develop` aprobado y con CI en verde.
- [ ] Documento del CDU actualizado (flujo principal y alternos).

Documento: `docs/casos-de-uso/CDU-29-auditoria-inventario-fisico-ciclico.md`