# CDU-25 · Gestión de Alternativa Terapéutica ante Desabasto en Almacén

| Campo | Valor |
|-------|-------|
| **ID** | CDU-25 |
| **Actor principal** | Farmacéutico / Médico Prescriptor |
| **Tipo de operación** | Lectura / Coordinación |
| **Módulos involucrados** | Almacén General, Consulta Externa, Urgencias, Piso Hospitalario |
| **Grupo funcional** | Seguridad clínica y farmacovigilancia |
| **Microservicio** | `Farmacia.ValidacionClinica.Api` |
| **Rama de trabajo** | `feature/bolstalex` |
| **Responsable** | @BolstAlex |

## Descripción y efecto

Cuando Almacén General notifica desabasto temporal del insumo, el sistema sugiere claves equivalentes disponibles del Cuadro Básico al médico tratante para autorizar sustitución.

## Criterios de aceptación

- [ ] Al recibir notificación de desabasto temporal desde Almacén General, identifica y sugiere claves terapéuticas equivalentes con existencia disponible en el Cuadro Básico.
- [ ] Envía la propuesta de sustitución al médico prescriptor (Consulta Externa, Urgencias o Piso Hospitalario) para su validación y autorización clínica.
- [ ] Al autorizarse la sustitución, actualiza la prescripción y habilita el surtimiento con la clave equivalente aprobada.

## Flujo principal

1. _Por definir por el responsable del CDU._

## Flujos alternos / excepciones

- _Por definir._

## Definición de terminado

- [ ] Código en la rama del CDU con pruebas unitarias.
- [ ] Pull request hacia `develop` aprobado y con CI en verde.
- [ ] Documento del CDU actualizado (flujo principal y alternos).

Documento: `docs/casos-de-uso/CDU-25-gestion-alternativa-terapeutica.md`