# Carga de trabajo: @AngelOrnelas16

Rama: `feature/angelornelas16`

La numeración sigue el título de los issues (catálogo v3.0), que es la que usa el workflow **Seguimiento de CDU**.

| CDU | Caso de uso | Issue | PR |
|-----|-------------|-------|----|
| CDU-22 | Registro en Bitácora de Envíos y Despachos Intermodulares (Qué Enviar) | #36 | #50 |
| CDU-23 | Detección de Desabasto y Solicitud de Resurtido a Almacén General | #23 | #50 |
| CDU-24 | Seguimiento de Solicitud de Resurtido y Activación de Canje | #24 | #50 |
| CDU-25 | Gestión de Alternativa Terapéutica ante Desabasto en Almacén | #25 | #50 |
| CDU-26 | Recepción Técnica de Lotes desde Almacén (implementó @22041153ems) | #26 | #41 |
| CDU-27 | Despacho Especializado de Medios de Contraste y Hemoderivados (implementó @BolstAlex) | #27 | #39 |
| CDU-28 | Administración del Catálogo Institucional de Medicamentos | #28 | #50 |
| CDU-29 | Auditoría e Inventario Físico Cíclico (Conciliación de Kardex) | #29 | #50 |
| CDU-30 | Administración de Reglas de Interacciones Medicamentosas y Dosis Máximas | #30 | #50 |
| CDU-31 | Reposición Periódica de Carros Rojos, Botiquines y Traspasos Internos | #31 | #50 |

También aportó:

- La estructura de la base de datos PostgreSQL (`Hospitalin.sql`, PR #38 y #50).
- El inicio de sesión único con Seguridad en la web y el token para Trabajo Social (PR #66).
- El botón **Ejemplos** filtrado por rol: cada perfil solo ve los ejemplos de lo que puede hacer (PR #99).
- La revisión de código y pruebas del equipo.

## Avance

- [x] CDU-22 · Bitácora de Envíos y Despachos Intermodulares
- [x] CDU-23 · Detección de Desabasto y Solicitud de Resurtido
- [x] CDU-24 · Seguimiento de Solicitud de Resurtido y Activación de Canje
- [x] CDU-25 · Gestión de Alternativa Terapéutica
- [x] CDU-26 · Recepción Técnica de Lotes desde Almacén
- [x] CDU-27 · Despacho Especializado de Medios de Contraste y Hemoderivados
- [x] CDU-28 · Administración del Catálogo Institucional de Medicamentos
- [x] CDU-29 · Auditoría e Inventario Físico Cíclico
- [x] CDU-30 · Administración de Reglas de Interacciones y Dosis Máximas
- [x] CDU-31 · Reposición de Carros Rojos, Botiquines y Traspasos
- [x] Pantallas de sus CDU en `src/Farmacia.Web` (las hizo @22041153ems)

Ver el flujo de trabajo en [docs/flujo-de-ramas.md](../flujo-de-ramas.md).
