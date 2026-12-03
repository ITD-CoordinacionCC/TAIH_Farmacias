# CDU-17 · Monitoreo y Registro de Cadena de Frío

| Campo | Valor |
|-------|-------|
| **ID** | CDU-17 |
| **Actor principal** | Sensores IoT / Personal Farmacia |
| **Tipo de operación** | Escritura Periódica |
| **Módulos involucrados** | Almacenamiento Físico |
| **Grupo funcional** | Inventario, red fría y abasto |
| **Microservicio** | `Farmacia.CatalogoInventario.Api` |
| **Rama de trabajo** | `feature/angelornelas16` |
| **Responsable** | @AngelOrnelas16 |

## Descripción y efecto

Registra lecturas bihorarias de temperatura (2°C a 8°C) en refrigeradores de biológicos e insulinas y dispara alarmas automáticas ante excursiones térmicas.

## Criterios de aceptación

- [ ] Registra las lecturas bihorarias de temperatura (2°C a 8°C) en refrigeradores de biológicos e insulinas.
- [ ] Dispara una alarma automática cuando ocurre una excursión térmica fuera del rango de 2°C a 8°C.
- [ ] Conserva un historial auditable de lecturas y alertas térmicas.

## Flujo principal

1. _Por definir por el responsable del CDU._

## Flujos alternos / excepciones

- _Por definir._

## Definición de terminado

- [ ] Código en la rama del CDU con pruebas unitarias.
- [ ] Pull request hacia `develop` aprobado y con CI en verde.
- [ ] Documento del CDU actualizado (flujo principal y alternos).