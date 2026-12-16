# CDU-17 · Monitoreo y Registro de Cadena de Frío

| Campo | Valor |
|-------|-------|
| **ID** | CDU-17 |
| **Actor principal** | Sensores IoT / Personal Farmacia |
| **Tipo de operación** | Escritura Periódica |
| **Módulos involucrados** | Almacenamiento Físico |
| **Grupo funcional** | Inventario, red fría y abasto |
| **Microservicio** | `Farmacia.Dispensacion.Api` (dominio: catálogo e inventario) |
| **Rama de trabajo** | `feature/22041153ems` |
| **Responsable** | @22041153ems |

## Descripción y efecto

Registra lecturas bihorarias de temperatura (2°C a 8°C) en refrigeradores de biológicos e insulinas y dispara alarmas automáticas ante excursiones térmicas.

## Criterios de aceptación

- [x] Registra las lecturas bihorarias de temperatura (2°C a 8°C) en refrigeradores de biológicos e insulinas.
- [x] Dispara una alarma automática cuando ocurre una excursión térmica fuera del rango de 2°C a 8°C.
- [x] Conserva un historial auditable de lecturas y alertas térmicas.

## Flujo principal

1. El sensor IoT (token `SERVICIO`) o el personal de Farmacia envía la lectura a `POST /api/cadena-frio/lecturas` con el almacén, el sensor (`origenSensor`), la temperatura y, opcionalmente, la humedad y la hora de la lectura.
2. Farmacia guarda la lectura en `inventario.condiciones_almacenamiento`.
3. Si la temperatura está entre 2 °C y 8 °C responde `EN_RANGO`.
4. Si está fuera del rango responde `EXCURSION_TERMICA`, marca la lectura con `[ALERTA:EXCURSION_TERMICA]`, registra la alarma `ALERTA_CADENA_FRIO` en `inventario.bitacora_intermodular` (sin acuse hasta que se atienda) y devuelve los lotes de red fría en riesgo de ese refrigerador.
5. `GET /api/cadena-frio/lecturas?almacen=&desde=&hasta=&soloAlertas=` muestra el historial auditable de lecturas y alertas.

Las lecturas solo están en la API interna: los sensores son de Farmacia y mandan sus lecturas desde la red de
Farmacia. La API externa (puerto 5109) no publica estas rutas.

## Flujos alternos / excepciones

- Almacén inexistente: `404 ALMACEN_NO_ENCONTRADO`.
- Temperatura fuera de -80 a 80 °C, humedad fuera de 0 a 100 o lectura con fecha futura: `400 DATOS_INVALIDOS`.
- Si el sensor no coincide con la ubicación física de ningún lote, se reportan todos los lotes de red fría del almacén.

## Definición de terminado

- [x] Código en la rama del CDU con pruebas unitarias.
- [x] Pull request hacia `develop` aprobado y con CI en verde.
- [x] Documento del CDU actualizado (flujo principal y alternos).
