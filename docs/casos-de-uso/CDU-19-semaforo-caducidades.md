# CDU-19 · Semaforización y Gestión de Caducidades

| Campo | Valor |
|-------|-------|
| **ID** | CDU-19 |
| **Actor principal** | Sistema Automatizado |
| **Tipo de operación** | Lectura Analítica |
| **Módulos involucrados** | Almacén General |
| **Grupo funcional** | Inventario, red fría y abasto |
| **Microservicio** | `Farmacia.Dispensacion.Api` (dominio: catálogo e inventario) |
| **Rama de trabajo** | `feature/22041153ems` |
| **Responsable** | @22041153ems |

## Descripción y efecto

Clasifica el stock en Verde (>6 meses), Amarillo (3-6 meses) y Rojo (<3 meses) para forzar rotación prioritaria PEPS/FEFO o gestión de canje.

## Criterios de aceptación

- [x] Clasifica el stock: Verde > 6 meses, Amarillo 3–6 meses, Rojo < 3 meses.
- [x] La clasificación se ejecuta de forma automática y periódica.
- [x] Produce un reporte de lotes en rojo para forzar rotación prioritaria PEPS/FEFO o gestión de canje con Almacén General.

## Flujo principal

1. `GET /api/caducidades/semaforo?color=&claveMedicamento=` clasifica cada existencia de lotes `ACTIVO`: `VERDE` (más de 6 meses), `AMARILLO` (3 a 6 meses), `ROJO` (menos de 3 meses) o `CADUCADO`, ordenado por caducidad (PEPS/FEFO).
2. El proceso automático `SemaforoCaducidadesWorker` corre cada `Caducidades:IntervaloHoras` (24 h por defecto) y deja un reporte diario en `inventario.bitacora_intermodular` dirigido a Almacén, con los lotes en rojo y caducados para gestionar su canje.
3. Los lotes caducados se dan de baja con la baja técnica (`POST /api/bajas-tecnicas`).

## Flujos alternos / excepciones

- Solo se genera un reporte por día; las corridas siguientes del mismo día no lo duplican.
- Color inválido: `400 DATOS_INVALIDOS`. El proceso se apaga con `Caducidades:EvaluacionAutomatica=false`.

## Definición de terminado

- [x] Código en la rama del CDU con pruebas unitarias.
- [x] Pull request hacia `develop` aprobado y con CI en verde.
- [x] Documento del CDU actualizado (flujo principal y alternos).
