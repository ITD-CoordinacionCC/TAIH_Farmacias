# CDU-02 · Validar Autenticidad y Estado de Receta

| Campo | Valor |
|-------|-------|
| **ID** | CDU-02 |
| **Actor principal** | Farmacéutico / Sistema |
| **Tipo de operación** | Lectura / Validación |
| **Módulos involucrados** | Consulta Externa, Urgencias |
| **Grupo funcional** | Derechohabiencia y receta |
| **Microservicio** | `Farmacia.Dispensacion.Api` (dominio: dispensación) |
| **Rama de trabajo** | `feature/bolstalex` |
| **Responsable** | @BolstAlex |

## Descripción y efecto

Verifica folio único, fecha de prescripción, estatus no surtido y cédula profesional del médico.

## Criterios de aceptación

- [x] Una repetición del mismo origen y folio devuelve el resultado previo sin crear otra receta ni duplicar reservas; una receta ya surtida no se vuelve a entregar.
- [x] Valida que la fecha de prescripción esté dentro de la vigencia de la receta.
- [x] Valida que la cédula profesional corresponda al médico identificado por su UUID en Trabajo Social.
- [x] Todo rechazo devuelve un motivo claro a Consulta Externa / Urgencias.

## Flujo principal

1. Consulta Externa, Urgencias u Hospitalización (token `SERVICIO`), o el auxiliar desde **Recetas y ventanilla**
   (`/Dispensacion/Ventanilla`), manda la receta a `POST /api/recetas` (`FAR-3`).
2. Se validan los datos: `moduloOrigen` válido, `folioReferencia`, `pacienteUuid` y `medicoPersonalUuid`
   obligatorios, `tipoReceta` `ORDINARIA` o `RESURTIBLE` (la resurtible con `entregasAutorizadas` de 2 a 6) y al menos
   una partida con clave de 12 a 14 dígitos, dosis, vía y cantidad mayor que cero.
3. **Folio único.** Si ya existe una receta con el mismo `moduloOrigen` + `folioReferencia`, responde `200` con su
   folio, estado, vales y motivo de rechazo, sin crear otra ni reservar de nuevo.
4. **Derechos.** Valida la vigencia del paciente con Trabajo Social y deja el registro de auditoría (CDU-01).
5. Comprueba que cada clave exista y esté activa en el catálogo.
6. **Cédula del médico.** Consulta `GET /api/personal/{medicoPersonalUuid}` en Trabajo Social. Si llega
   `cedulaMedico`, debe coincidir con la registrada; la receta guarda la cédula que confirma Trabajo Social.
7. **Vigencia.** Con `fechaEmision` (hora local): una ordinaria vence a las 72 horas y una resurtible a los 90 días.
8. Con todo en regla, sigue el alistamiento y la reserva de lotes (CDU-04) y responde `201` con `folioReceta`
   (`FAR-REC-…`), `estado`, `foliosVales`, `observacionesClinicas` y `motivoRechazo: null`.

## Flujos alternos / excepciones

- Paciente sin vigencia o Trabajo Social no disponible: `201` con la receta `RECHAZADA` y el motivo en
  `motivoRechazo`. No se reserva inventario.
- Receta vencida: `201` con la receta `RECHAZADA` y el motivo («La receta ordinaria superó las 72 horas de vigencia.»
  o «La receta resurtible superó los 90 días de vigencia.»).
- Trabajo Social no confirma la cédula del médico: `503 MEDICO_NO_VALIDADO`. La cédula no coincide:
  `400 CEDULA_MEDICO_NO_COINCIDE`. En modo `Simulado`, Trabajo Social devuelve una cédula de ejemplo y no se compara.
- Clave inexistente o inactiva: `404 MEDICAMENTO_NO_ENCONTRADO`.
- `intervaloResurtidoDias` fuera de 1 a 180: `400 INTERVALO_RESURTIDO_INVALIDO`.
- Datos incompletos (sin `medicoPersonalUuid`, sin partidas, tipo de receta desconocido…): `400 DATOS_INVALIDOS`, un
  error por campo.
- Una receta ya entregada no se vuelve a surtir: repetir la entrega responde `200` con la entrega original (CDU-04).

## Definición de terminado

- [x] Código en la rama del CDU con pruebas unitarias.
- [x] Pull request hacia `develop` aprobado y con CI en verde.
- [x] Documento del CDU actualizado (flujo principal y alternos).
