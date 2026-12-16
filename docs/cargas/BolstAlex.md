# Carga de trabajo: @BolstAlex

Rama: `feature/bolstalex`

La numeración sigue el título de los issues (catálogo v3.0), que es la que usa el workflow **Seguimiento de CDU**.

| CDU | Caso de uso | Issue | PR |
|-----|-------------|-------|----|
| CDU-01 | Validar Vigencia de Derechos y Cédula (IMSS / Trabajo Social) | #1 | #39 |
| CDU-02 | Validar Autenticidad y Estado de Receta | #2 | #39 |
| CDU-03 | Procesar y Monitorear Receta Resurtible (Crónicos) | #3 | #39 |
| CDU-04 | Dispensación Automatizada y Entrega en Ventanilla (Solo Recoger) | #4 | #39 |
| CDU-05 | Emisión de Vale de Medicamento por Desabasto | #5 | #39 |
| CDU-06 | Canje y Surtimiento de Vale Pendiente | #6 | #39 |
| CDU-07 | Suministro Urgente a Carro de Paro / Shock | #7 | #39 |
| CDU-08 | Preparación y Despacho Unificado de Dosis Unitaria (SDU) y Kits Quirúrgicos | #8 | #39 |
| CDU-09 | Conciliación y Devolución de Medicación | #10 | #39 |
| CDU-10 | Detección de Interacciones y Duplicidades | #11 | #43 |

También aportó:

- La base de la solución: .NET 10, CQRS con MediatR, contextos de escritura y lectura, y los contratos `FAR-1` a `FAR-10` (PR #39).
- CDU-16 (consulta de existencias y catálogo, `FAR-1` y `FAR-2`) y CDU-27 (despacho de medios de contraste y hemoderivados, `FAR-8` y `FAR-9`).
- La conexión real con Trabajo Social (puerto 5080) y el catálogo de casos de uso v3.0 (PR #37).
- Los criterios de aceptación pendientes de CDU-01 a CDU-09 y CDU-27, con la migración aditiva
  `db/migrations/20261213_cdu_acceptance_columns.sql` y su reflejo en `Hospitalin.sql` (PR #90).
- Las dos APIs (interna y externa) con la misma imagen, la base transaccional con su réplica de solo lectura por
  streaming y el Docker Compose de seis servicios y dos redes (PR #97).
- El cierre de la auditoría de Docker: el hub de eventos ya no se publica en la API externa, el menú distingue las
  dos pantallas de CDU-18 y los scripts de replicación quedan con fin de línea `LF` (PR #100).

## Avance

- [x] CDU-01 · Validar Vigencia de Derechos y Cédula
- [x] CDU-02 · Validar Autenticidad y Estado de Receta
- [x] CDU-03 · Procesar y Monitorear Receta Resurtible
- [x] CDU-04 · Dispensación Automatizada y Entrega en Ventanilla
- [x] CDU-05 · Emisión de Vale de Medicamento por Desabasto
- [x] CDU-06 · Canje y Surtimiento de Vale Pendiente
- [x] CDU-07 · Suministro Urgente a Carro de Paro / Shock
- [x] CDU-08 · Dosis Unitaria (SDU) y Kits Quirúrgicos
- [x] CDU-09 · Conciliación y Devolución de Medicación
- [x] CDU-10 · Detección de Interacciones y Duplicidades
- [x] Pantallas de sus CDU en `src/Farmacia.Web` (PR #54)

Ver el flujo de trabajo en [docs/flujo-de-ramas.md](../flujo-de-ramas.md).
