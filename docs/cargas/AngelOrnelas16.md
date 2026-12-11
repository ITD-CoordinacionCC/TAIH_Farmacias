# Carga de trabajo: @AngelOrnelas16

Rama: `feature/angelornelas16`

La numeración sigue el título de los issues (catálogo v3.0), que es la que usa el workflow **Seguimiento de CDU**.

## Pendientes

| CDU | Caso de uso | Issue | Qué se puede reutilizar |
|-----|-------------|-------|-------------------------|
| CDU-22 | Registro en Bitácora de Envíos y Despachos Intermodulares (Qué Enviar) | #36 | `inventario.bitacora_intermodular` y `BitacoraHelper` |
| CDU-23 | Detección de Desabasto y Solicitud de Resurtido a Almacén General | #23 | `AlmacenClient` (`POST /api/solicitudes-insumos`) y la consolidación de requerimientos (CDU-21) |
| CDU-24 | Seguimiento de Solicitud de Resurtido y Activación de Canje | #24 | `AlmacenClient` (seguimiento y comprobantes) y los vales (CDU-05, CDU-06) |
| CDU-25 | Gestión de Alternativa Terapéutica ante Desabasto en Almacén | #25 | Tabla `validacion_clinica.alternativas_terapeuticas` (ya está en `Hospitalin.sql`) |
| CDU-28 | Administración del Catálogo Institucional de Medicamentos | #28 | Entidades y consulta de `FAR-1` |
| CDU-29 | Auditoría e Inventario Físico Cíclico (Conciliación de Kardex) | #29 | Tablas `controlados.auditorias_controlados` y `detalles_auditoria` |
| CDU-30 | Administración de Reglas de Interacciones Medicamentosas y Dosis Máximas | #30 | Reglas que ya usan CDU-10 y CDU-11 (`reglas_interacciones`, `reglas_dosis_maximas`, `alertas_lasa`) |
| CDU-31 | Reposición Periódica de Carros Rojos, Botiquines y Traspasos Internos | #31 | Solicitudes urgentes de CDU-07 (`FAR-5`) |

## Terminados

| CDU | Caso de uso | Issue | Implementó |
|-----|-------------|-------|------------|
| CDU-26 | Recepción Técnica de Lotes desde Almacén | #26 | @22041153ems (PR #41) |
| CDU-27 | Despacho Especializado de Medios de Contraste y Hemoderivados | #27 | @BolstAlex (PR #39) |

También aportó la estructura de la base de datos PostgreSQL (`Hospitalin.sql`, PR #38).

## Avance

- [ ] CDU-22 · Bitácora de Envíos y Despachos Intermodulares
- [ ] CDU-23 · Detección de Desabasto y Solicitud de Resurtido
- [ ] CDU-24 · Seguimiento de Solicitud de Resurtido y Activación de Canje
- [ ] CDU-25 · Gestión de Alternativa Terapéutica
- [x] CDU-26 · Recepción Técnica de Lotes desde Almacén
- [x] CDU-27 · Despacho Especializado de Medios de Contraste y Hemoderivados
- [ ] CDU-28 · Administración del Catálogo Institucional de Medicamentos
- [ ] CDU-29 · Auditoría e Inventario Físico Cíclico
- [ ] CDU-30 · Administración de Reglas de Interacciones y Dosis Máximas
- [ ] CDU-31 · Reposición de Carros Rojos, Botiquines y Traspasos

Ver el flujo de trabajo en [docs/flujo-de-ramas.md](../flujo-de-ramas.md).
