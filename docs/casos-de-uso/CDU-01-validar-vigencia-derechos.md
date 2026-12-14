# CDU-01 · Validar Vigencia de Derechos y Cédula (IMSS / Trabajo Social)

| Campo | Valor |
|-------|-------|
| **ID** | CDU-01 |
| **Actor principal** | Auxiliar de Farmacia / Trabajo Social / Sistema |
| **Tipo de operación** | Lectura / Validación (Externa) |
| **Módulos involucrados** | Trabajo Social, Consulta Externa |
| **Grupo funcional** | Derechohabiencia y receta |
| **Microservicio** | `Farmacia.Dispensacion.Api` (dominio: dispensación) |
| **Rama de trabajo** | `feature/bolstalex` |
| **Responsable** | @BolstAlex |

## Descripción y efecto

El Auxiliar de Farmacia en ventanilla (o el sistema vía integración) valida que el paciente cuente con cobertura activa mediante el número de cédula proporcionado por Trabajo Social (y NSS/CURP) antes de autorizar el surtido.

## Criterios de aceptación

- [x] Consulta el número de cédula proporcionado por Trabajo Social (y NSS o CURP) contra el servicio de vigencia de derechos.
- [x] Si el paciente no tiene vigencia activa, Trabajo Social no está disponible o la cédula es inválida, se bloquea el surtido y se devuelve el motivo.
- [x] Cada consulta queda registrada con usuario autenticado, fecha, cédula/NSS-CURP y resultado.

## Flujo principal

1. El auxiliar (pantalla **Vigencia de derechos**, `/Dispensacion/Derechos`), otro usuario de Farmacia o un módulo con
   token `SERVICIO` manda `POST /api/derechos/validar` con `pacienteUuid` y el número de cédula de Trabajo Social
   (`numeroCedulaTrabajoSocial`) o el NSS/CURP (`nssCurp`).
2. Farmacia consulta la derechohabiencia con `ITrabajoSocialClient`:
   - en modo `Simulado` responde vigente con cobertura `DERECHOHABIENTE_IMSS`;
   - en modo `Http` llama `GET /api/trabajo-social/pacientes/{id}/derechohabiencia` (configurable en
     `Modulos:TrabajoSocial:RutaConsulta`) con el token de servicio de Seguridad. Usa el `pacienteUuid` o, si no
     viene, la cédula o el NSS/CURP. Toma la vigencia de `vigente` o `estado`, y la da por vencida si
     `fechaVencimiento` ya pasó.
3. El resultado es `AUTORIZADO` si hay vigencia, `RECHAZADO` si no, o `PENDIENTE` si Trabajo Social no respondió.
4. Cada consulta queda en `dispensacion.validaciones_derecho` con el paciente, la cédula, el NSS/CURP (o
   `NO_PROPORCIONADO`), el resultado, las observaciones, la fecha y el usuario: la persona del claim `personalUuid`
   del token o, si no lo trae, el sujeto (`sub`).
5. Responde `200` con `vigente`, `resultado`, `tipoCobertura`, `fechaVencimiento` y `fechaValidacion`.
6. La misma validación corre al recibir cada receta (CDU-02), antes de reservar inventario.

## Flujos alternos / excepciones

- Paciente sin cobertura: `RECHAZADO` con cobertura `SIN_COBERTURA` (en `Simulado`, con la cédula `INVALIDA`).
- Estudio socioeconómico provisional vencido: `RECHAZADO` con el motivo en las observaciones (en `Simulado`, una cédula
  que contiene `VENCID`). Uno vigente (`PROV`) se autoriza con su `fechaVencimiento` a 72 horas.
- Trabajo Social caído, con error o sin respuesta a tiempo: `PENDIENTE`, `vigente: false` y cobertura
  `NO_DISPONIBLE`. Si responde `401`, Farmacia renueva el token de servicio y reintenta una vez.
- En una receta, cualquier resultado distinto de `AUTORIZADO` la deja `RECHAZADA` con el motivo y sin reservar
  inventario.
- Sin `pacienteUuid`: `400 DATOS_INVALIDOS`. Sin token: `401 NO_AUTENTICADO`.

## Definición de terminado

- [x] Código en la rama del CDU con pruebas unitarias.
- [x] Pull request hacia `develop` aprobado y con CI en verde.
- [x] Documento del CDU actualizado (flujo principal y alternos).
