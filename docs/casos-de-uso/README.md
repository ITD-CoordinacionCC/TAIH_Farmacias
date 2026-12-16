# Casos de Uso - Servicio de Farmacias (Hospitalin TAI)

Catálogo v3.0. La numeración es la del título de cada issue, que es la que usa el workflow **Seguimiento de CDU**
para mover las etiquetas `estado:*`. La lógica vive en `Farmacia.Dispensacion.Api` y sus capas, y las pantallas en
`Farmacia.Web` (ver [arquitectura](../arquitectura.md)).

| CDU | Caso de uso | Responsable | Issue | API | Interfaz web |
|-----|-------------|-------------|-------|-----|--------------|
| [CDU-01](CDU-01-validar-vigencia-derechos.md) | Validar Vigencia de Derechos y Cédula (IMSS / Trabajo Social) | @BolstAlex | #1 | En main | En main |
| [CDU-02](CDU-02-validar-receta.md) | Validar Autenticidad y Estado de Receta | @BolstAlex | #2 | En main | En main |
| [CDU-03](CDU-03-receta-resurtible.md) | Procesar y Monitorear Receta Resurtible (Crónicos) | @BolstAlex | #3 | En main | En main |
| [CDU-04](CDU-04-dispensacion-completa.md) | Dispensación Automatizada y Entrega en Ventanilla (Solo Recoger) | @BolstAlex | #4 | En main | En main |
| [CDU-05](CDU-05-vale-desabasto.md) | Emisión de Vale de Medicamento por Desabasto | @BolstAlex | #5 | En main | En main |
| [CDU-06](CDU-06-canje-vale.md) | Canje y Surtimiento de Vale Pendiente | @BolstAlex | #6 | En main | En main |
| [CDU-07](CDU-07-carro-de-paro.md) | Suministro Urgente a Carro de Paro / Shock | @BolstAlex | #7 | En main | En main |
| [CDU-08](CDU-08-dosis-unitaria.md) | Preparación y Despacho Unificado de Dosis Unitaria (SDU) y Kits Quirúrgicos | @BolstAlex | #8 | En main | En main |
| [CDU-09](CDU-09-devolucion-medicacion.md) | Conciliación y Devolución de Medicación | @BolstAlex | #10 | En main | En main |
| [CDU-10](CDU-10-interacciones-duplicidades.md) | Detección de Interacciones y Duplicidades | @BolstAlex | #11 | En main | En main |
| [CDU-11](CDU-11-validacion-dosis.md) | Validación de Dosis, Presentación, Vía de Administración y Alerta LASA | @22041153ems | #32 | En main | En main |
| [CDU-12](CDU-12-ajuste-posologico.md) | Ajuste Posológico por Falla Renal/Hepática | @22041153ems | #13 | En main | En main |
| [CDU-13](CDU-13-libro-narcoticos.md) | Asiento en Libro Oficial de Narcóticos | @22041153ems | #15 | En main | En main |
| [CDU-14](CDU-14-registro-sram.md) | Registro de Sospecha de Reacción Adversa (SRAM) | @22041153ems | #17 | En main | En main |
| [CDU-15](CDU-15-bloqueo-lote.md) | Validación, Bloqueo y Retiro de Lote por Alerta Sanitaria | @22041153ems | #19 | En main | En main |
| [CDU-16](CDU-16-consulta-existencias.md) | Consulta Masiva de Existencias y Catálogo | @22041153ems | #20 | En main | En main |
| [CDU-17](CDU-17-cadena-frio.md) | Monitoreo y Registro de Cadena de Frío | @22041153ems | #21 | En main | En main |
| [CDU-18](CDU-18-control-condiciones.md) | Control de Condiciones Ambientales (Humedad, Iluminación y Resguardo Físico) | @22041153ems | #33 | En main | En main |
| [CDU-19](CDU-19-semaforo-caducidades.md) | Semaforización y Gestión de Caducidades | @22041153ems | #22 | En main | En main |
| [CDU-20](CDU-20-baja-farmaco.md) | Baja Técnica por Caducidad o Pérdida de Frío | @22041153ems | #34 | En main | En main |
| [CDU-21](CDU-21-bitacora-pedir.md) | Bitácora de Requerimientos Intermodulares (Qué Pedir) | @22041153ems | #35 | En main | En main |
| [CDU-22](CDU-22-bitacora-envios.md) | Registro en Bitácora de Envíos y Despachos Intermodulares (Qué Enviar) | @AngelOrnelas16 | #36 | En main | En main |
| [CDU-23](CDU-23-soli-resurtido.md) | Detección de Desabasto y Solicitud de Resurtido a Almacén General | @AngelOrnelas16 | #23 | En main | En main |
| [CDU-24](CDU-24-seguimiento-solicitud.md) | Seguimiento de Solicitud de Resurtido y Activación de Canje | @AngelOrnelas16 | #24 | En main | En main |
| [CDU-25](CDU-25-gestion-alternativa.md) | Gestión de Alternativa Terapéutica ante Desabasto en Almacén | @AngelOrnelas16 | #25 | En main | En main |
| [CDU-26](CDU-26-recepcion-lotes.md) | Recepción Técnica de Lotes desde Almacén | @AngelOrnelas16 | #26 | En main | En main |
| [CDU-27](CDU-27-despacho-medios-contraste-hemoderivados.md) | Despacho Especializado de Medios de Contraste y Hemoderivados | @AngelOrnelas16 | #27 | En main | En main |
| [CDU-28](CDU-28-administracion-catalogo-medicamentos.md) | Administración del Catálogo Institucional de Medicamentos | @AngelOrnelas16 | #28 | En main | En main |
| [CDU-29](CDU-29-auditoria-inventario-fisico-ciclico.md) | Auditoría e Inventario Físico Cíclico (Conciliación de Kardex) | @AngelOrnelas16 | #29 | En main | En main |
| [CDU-30](CDU-30-administracion-reglas-interacciones-dosis.md) | Administración de Reglas de Interacciones Medicamentosas y Dosis Máximas | @AngelOrnelas16 | #30 | En main | En main |
| [CDU-31](CDU-31-reposicion-carros-rojos-traspasos.md) | Reposición Periódica de Carros Rojos, Botiquines y Traspasos Internos | @AngelOrnelas16 | #31 | En main | En main |

**En main** significa que ya se promovió a `main`, la rama de entrega.

Notas:

- CDU-26 lo implementó @22041153ems (PR #41) y CDU-27 lo implementó @BolstAlex (PR #39), aunque los issues están asignados a @AngelOrnelas16.
- CDU-16 está asignado a @22041153ems y lo cubrió el trabajo de @BolstAlex (PR #39 y #43).
- CDU-22 a CDU-25 y CDU-28 a CDU-31 los implementó @AngelOrnelas16 (PR #50).
- Interfaz web: CDU-01 a CDU-10 las hizo @BolstAlex (PR #54); el resto, @22041153ems (PR #53 y el PR de las pantallas de CDU-16,
  CDU-22 a CDU-25 y CDU-27 a CDU-31). CDU-23 y CDU-24 se trabajan desde la pantalla de requerimientos.
- Las rutas que llaman otros módulos (los `FAR-*` y las de CDU-01, CDU-08, CDU-22, CDU-25 y CDU-28) están en la API
  externa, puerto 5109; las demás solo en la API interna ([guía de integración](../integracion.md#rutas-que-publica-la-api-externa)).
  Lo que depende de otros módulos y todavía no se cumple está en el [reporte de dependencias](../dependencias.md).

## Histórico

Casos de uso del catálogo anterior que se fusionaron con otros en la v3.0. Sus issues están cerrados.

| Documento | Issue | Dónde quedó |
|-----------|-------|-------------|
| [Despacho de Kits Quirúrgicos y Anestesia](historico/CDU-09-kits-quirurgicos.md) | #9 | Dentro de CDU-08 (dosis unitaria y kits quirúrgicos) |
| [Validación Cruzada de Alergias del Paciente](historico/CDU-12-validacion-alergias.md) | #12 | Dentro de CDU-02 (`alergiasValidadasExpediente` en `FAR-3`) |
| [Validación de Receta Especial de Controlados](historico/CDU-14-receta-especial-controlados.md) | #14 | Parcial: CDU-02 exige la cédula del médico y CDU-13 exige receta y médico en cada salida; no hay una validación aparte de receta especial |
