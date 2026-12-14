# CDU-27 · Despacho Especializado de Medios de Contraste y Hemoderivados

| Campo | Valor |
|-------|-------|
| **ID** | CDU-27 |
| **Actor principal** | Farmacéutico Clínico / Técnico |
| **Tipo de operación** | Escritura / Validación |
| **Módulos involucrados** | Imagenología, Banco de Sangre, Expediente Clínico |
| **Grupo funcional** | Dispensación hospitalaria y unidosis |
| **Microservicio** | `Farmacia.Dispensacion.Api` (dominio: dispensación) |
| **Rama de trabajo** | `feature/angelornelas16` |
| **Responsable** | @AngelOrnelas16 |

## Descripción y efecto

Gestiona el surtido con trazabilidad de lote para medios de contraste solicitados por Imagenología (validando función renal) y hemoderivados industriales coordinados con Banco de Sangre.

## Criterios de aceptación

- [x] Valida función renal previa en Expediente Clínico antes de autorizar medios de contraste.
- [x] Registra trazabilidad exacta de lote y caducidad por estudio o paciente.
- [x] Genera el registro correspondiente en la bitácora intermodular de envíos.

## Flujo principal

1. Imagenología o Banco de Sangre solicita un insumo especializado indicando paciente, estudio/referencia, clave y cantidad.
2. Para medios de contraste, Farmacia consulta el TFG del paciente en Expediente Clínico; no toma como evidencia el booleano de validación enviado en la petición.
3. Si Expediente no está disponible, no encuentra al paciente o no entrega TFG, la solicitud queda `PENDIENTE_VALIDACION_RENAL` y puede reintentarse con la misma referencia cuando haya datos.
4. Si el TFG es menor de 30 mL/min/1.73 m², Farmacia bloquea el surtido (`BLOQUEADO_NEFROTOXICIDAD`). Con TFG igual o superior a 30, continúa el flujo PEPS.
5. Farmacia reserva existencias y registra cada partida con clave, lote, caducidad y cantidad; conserva la referencia del estudio y el UUID del paciente.
6. Al crear el despacho, genera el evento inicial en la bitácora intermodular. Al confirmar la salida, registra el movimiento de inventario y cambia el envío a tránsito.
7. La consulta por folio devuelve estado, estudio, paciente, evidencia renal disponible y todas las partidas trazables.

## Flujos alternos / excepciones

- Sin datos renales o con Expediente no disponible: se mantiene pendiente y no se reservan existencias.
- TFG menor de 30: el despacho queda bloqueado; requiere la evaluación clínica/protocolo correspondiente fuera de este flujo.
- Existencias insuficientes: el despacho queda pendiente y se solicita resurtido al Almacén General.
- Una solicitud repetida para el mismo módulo y estudio devuelve el despacho existente. Las pendientes por falta de TFG vuelven a consultar Expediente sin duplicar el despacho ni la bitácora inicial.

## Consideraciones de integración

La integración HTTP de Expediente debe publicar el TFG en el resumen clínico (o en la ruta configurada para `Modulos:Expediente:RutaConsulta`). El modo simulado responde con datos de demostración y no sustituye la integración clínica real. El umbral de bloqueo de 30 mL/min/1.73 m² sigue la regla de contraste documentada en CDU-12; este módulo no autoriza excepciones clínicas.

## Definición de terminado

- [x] Código en la rama del CDU con pruebas unitarias.
- [x] Pull request hacia `develop` aprobado y con CI en verde.
- [x] Documento del CDU actualizado (flujo principal y alternos).
