# CDU-20 · Baja Técnica por Caducidad o Pérdida de Frío

| Campo | Valor |
|-------|-------|
| **ID** | CDU-20 |
| **Actor principal** | Supervisor de Farmacia / Sistema |
| **Tipo de operación** | Escritura (ACID / Eventos) |
| **Módulos involucrados** | Almacén General, Almacenamiento Físico |
| **Grupo funcional** | Inventario, red fría y abasto |
| **Microservicio** | `Farmacia.CatalogoInventario.Api` |
| **Rama de trabajo** | `feature/angelornelas16` |
| **Responsable** | @AngelOrnelas16 |

## Descripción y efecto

Descuenta del inventario disponible los lotes vencidos o dañados por excursiones térmicas en cadena de frío, genera el acta de merma correspondiente y alimenta automáticamente la Bitácora Intermodular para solicitar su reposición.

## Criterios de aceptación

- [ ] Descuenta transaccionalmente (ACID) del inventario disponible los lotes con caducidad vencida o afectados por pérdida de cadena de frío.
- [ ] Genera el folio y acta de baja técnica / merma registrando clave, lote, cantidad, motivo y responsable que autoriza.
- [ ] Publica el evento hacia la Bitácora de Requerimientos Intermodulares (`CDU-21`) para detonar la solicitud de reposición a Almacén General.

## Flujo principal

1. _Por definir por el responsable del CDU._

## Flujos alternos / excepciones

- _Por definir._

## Definición de terminado

- [ ] Código en la rama del CDU con pruebas unitarias.
- [ ] Pull request hacia `develop` aprobado y con CI en verde.
- [ ] Documento del CDU actualizado (flujo principal y alternos).

Documento: `docs/casos-de-uso/CDU-20-baja-tecnica-caducidad-frio.md`