# CDU-22 · Registro en Bitácora de Envíos y Despachos Intermodulares (Qué Enviar)

| Campo | Valor |
|-------|-------|
| **ID** | CDU-22 |
| **Actor principal** | Encargado de Farmacia / Sistema |
| **Tipo de operación** | Escritura / Auditoría |
| **Módulos involucrados** | Urgencias, Piso, Quirófano, Consulta, Almacén, Imagenología, Banco de Sangre |
| **Grupo funcional** | Inventario, red fría y abasto |
| **Microservicio** | `Farmacia.CatalogoInventario.Api` |
| **Rama de trabajo** | `feature/angelornelas16` |
| **Responsable** | @AngelOrnelas16 |

## Descripción y efecto

Registra y da seguimiento en bitácora a todas las entregas programadas, kits, despachos urgentes o devoluciones físicas que Farmacia debe enviar a los otros módulos, con acuse de recibo.

## Criterios de aceptación

- [ ] Registra automáticamente en bitácora cada entrega programada, kit quirúrgico, despacho urgente o devolución física que debe enviarse desde Farmacia hacia los módulos destino.
- [ ] Permite rastrear el estado de cada envío (`Pendiente`, `En Tránsito`, `Entregado`) e incorpora el acuse de recibo electrónico con usuario, fecha y hora de recepción en el área clínica o almacén.
- [ ] Conserva un historial auditable de despachos y devoluciones intermodulares para conciliación operativa.

## Flujo principal

1. _Por definir por el responsable del CDU._

## Flujos alternos / excepciones

- _Por definir._

## Definición de terminado

- [ ] Código en la rama del CDU con pruebas unitarias.
- [ ] Pull request hacia `develop` aprobado y con CI en verde.
- [ ] Documento del CDU actualizado (flujo principal y alternos).

Documento: `docs/casos-de-uso/CDU-22-registro-bitacora-envios-despachos.md`