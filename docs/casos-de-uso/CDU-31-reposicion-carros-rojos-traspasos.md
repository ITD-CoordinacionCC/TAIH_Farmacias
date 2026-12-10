# CDU-31 · Reposición Periódica de Carros Rojos, Botiquines y Traspasos Internos

| Campo | Valor |
|-------|-------|
| **ID** | CDU-31 |
| **Actor principal** | Auxiliar / Farmacéutico |
| **Tipo de operación** | Escritura (Movimiento Interno) |
| **Módulos involucrados** | Urgencias, Piso Hospitalario, Quirófano |
| **Grupo funcional** | Inventario, red fría y abasto |
| **Microservicio** | `Farmacia.CatalogoInventario.Api` |
| **Rama de trabajo** | `feature/bolstalex` |
| **Responsable** | @BolstAlex |

## Descripción y efecto

Realiza traspasos de inventario entre Farmacia Central y sub-almacenes, repone automáticamente carros rojos y botiquines de quirófano según consumos registrados y audita sus caducidades locales.

## Criterios de aceptación

- [ ] Permite transferir lotes entre Farmacia Central y sub-almacenes descontando y sumando inventario de forma atómica.
- [ ] Genera órdenes de reposición de carros rojos y botiquines tras registrar aperturas o consumos.
- [ ] Alerta sobre medicamentos próximos a caducar dentro de carros rojos y botiquines.

## Flujo principal

1. _Por definir por el responsable del CDU._

## Flujos alternos / excepciones

- _Por definir._

## Definición de terminado

- [ ] Código en la rama del CDU con pruebas unitarias.
- [ ] Pull request hacia `develop` aprobado y con CI en verde.
- [ ] Documento del CDU actualizado (flujo principal y alternos).

Documento: `docs/casos-de-uso/CDU-31-reposicion-carros-rojos-traspasos.md`gh issue edit NUMERO_ISSUE `
  --repo ITD-CoordinacionCC/TAIH_Farmacias `
  --title "CDU-26 · Recepción Técnica de Lotes desde Almacén" `
  --body-file "docs/casos-de-uso/CDU-26-recepcion-tecnica-lotes.md" `
  --add-label "caso-de-uso,grupo:inventario-red-frio-abasto,ms:catalogo-inventario" `
  --milestone "Farmacia.CatalogoInventario.Api"