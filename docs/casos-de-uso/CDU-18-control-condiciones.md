# CDU-18 · Control de Condiciones Ambientales (Humedad, Iluminación y Resguardo Físico)

| Campo | Valor |
|-------|-------|
| **ID** | CDU-18 |
| **Actor principal** | Personal Farmacia / Sensores |
| **Tipo de operación** | Escritura Periódica / Gestión |
| **Módulos involucrados** | Almacenamiento Físico, Seguridad Informática |
| **Grupo funcional** | Inventario, red fría y abasto |
| **Microservicio** | `Farmacia.Dispensacion.Api` (dominio: catálogo e inventario) |
| **Rama de trabajo** | `feature/22041153ems` |
| **Responsable** | @22041153ems |

## Descripción y efecto

Monitorea humedad relativa, temperatura ambiente controlada, protección lumínica para medicamentos fotosensibles y asignación segura en anaquel o bóveda.

## Criterios de aceptación

- [x] Registra periódicamente las lecturas de humedad relativa y temperatura ambiente controlada, alertando ante desviaciones fuera de norma.
- [x] Verifica y documenta la protección lumínica para medicamentos fotosensibles.
- [ ] Gestiona la asignación segura en anaquel o bóveda (notificando eventos de auditoría de resguardo hacia Seguridad Informática).
  - Parcial: el resguardo en anaquel o bóveda funciona y el evento de auditoría queda en la bitácora intermodular; Seguridad ya publicó `SEG-1` (`POST /api/bitacora/actividades`) y Farmacia lo enviará cuando tenga su token de servicio ([dependencias](../dependencias.md)).

## Flujo principal

1. **Lecturas ambientales.** El sensor (token `SERVICIO`) o el personal registra en `POST /api/condiciones-ambientales/lecturas` la temperatura ambiente, la humedad relativa y, opcionalmente, la iluminación de un almacén.
   - Se guardan en `inventario.condiciones_almacenamiento` con la marca `[TIPO:AMBIENTE]`, para no mezclarlas con la cadena de frío.
   - Fuera de la norma (15 a 25 °C y 35 a 65 % HR) responde `DESVIACION` con sus alertas (`TEMPERATURA_FUERA_NORMA`, `HUMEDAD_FUERA_NORMA`) y deja la alerta en la bitácora intermodular.
   - `GET /api/condiciones-ambientales/lecturas?almacen=&desde=&hasta=&soloAlertas=` muestra el historial.
   - Igual que en la cadena de frío, estas rutas solo están en la API interna; la API externa no las publica.
2. **Protección lumínica.** `POST /api/condiciones-ambientales/fotoproteccion` documenta, para un lote fotosensible, si está protegido de la luz.
   - Responde `CONFORME` o `NO_CONFORME`, con folio `FAR-FOT-*`, responsable y la iluminación medida (en lux), que también se guarda como lectura.
3. **Custodia de bóveda.** El responsable sanitario asigna al custodio de un almacén en `POST /api/custodias` (`controlados.custodias`); la custodia anterior se cierra con su fecha de fin.
   - `GET /api/custodias?almacen=` muestra el historial.
4. **Resguardo.** `POST /api/resguardos` asigna la ubicación física de un lote en `ANAQUEL`, `BOVEDA` o `REFRIGERADOR`.
   - Los controlados solo van a bóveda y requieren custodio activo; los de red fría solo van a refrigerador.
5. Cada cambio de custodio y cada resguardo deja un evento de auditoría hacia Seguridad Informática en la bitácora intermodular, pendiente de enviarse por `SEG-1`.

## Pantallas en `Farmacia.Web`

Este caso de uso se divide en dos pantallas según el perfil operativo y la segregación de funciones:

1. **Condiciones ambientales y fotoprotección (`/Inventario/CondicionesAmbientales` · `CDU-18 (Ambiente)`):** lecturas de temperatura/humedad/iluminación y verificación de fotoprotección (`RolesWeb.CondicionesAmbientales`: todos los roles).
2. **Custodias y resguardos (`/Controlados/Resguardos` · `CDU-18 (Resguardo)`):** asignación de custodio de bóveda y resguardo físico de lotes en `ANAQUEL`, `BOVEDA` o `REFRIGERADOR` (`RolesWeb.Resguardos`: solo `ResponsableSanitario` y `Supervisor`).

## Flujos alternos / excepciones

- Almacén inexistente: `404 ALMACEN_NO_ENCONTRADO`. Lote sin existencias en ese almacén: `404 EXISTENCIA_NO_ENCONTRADA`.
- Controlado fuera de bóveda: `409 CONTROLADO_REQUIERE_BOVEDA`. Bóveda sin custodio activo: `409 SIN_CUSTODIA_ACTIVA`.
- Red fría fuera de refrigerador: `409 RED_FRIA_REQUIERE_REFRIGERADOR`.
- Asignar de nuevo al custodio vigente responde `200` sin cambios.
- El catálogo no tiene un campo de "fotosensible": la verificación de protección lumínica es la que lo documenta por lote.

## Definición de terminado

- [x] Código en la rama del CDU con pruebas unitarias.
- [x] Pull request hacia `develop` aprobado y con CI en verde.
- [x] Documento del CDU actualizado (flujo principal y alternos).
