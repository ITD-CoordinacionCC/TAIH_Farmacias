# CDU-28 · Administración del Catálogo Institucional de Medicamentos

| Campo | Valor |
|-------|-------|
| **ID** | CDU-28 |
| **Actor principal** | Farmacéutico |
| **Tipo de operación** | Escritura / Evento |
| **Módulos involucrados** | Consulta Externa, Urgencias, Piso, Quirófano, Imagenología |
| **Grupo funcional** | Inventario, red fría y abasto |
| **Microservicio** | `Farmacia.CatalogoInventario.Api` |
| **Rama de trabajo** | `feature/bolstalex` |
| **Responsable** | @BolstAlex |

## Descripción y efecto

Gestiona altas y actualizaciones de claves del Cuadro Básico (12 a 14 dígitos), denominación genérica, concentración, presentación, vías, grupo terapéutico, fracción controlada, red fría y alto riesgo; publica cambios por evento.

## Criterios de aceptación

- [ ] Permite dar de alta y actualizar claves institucionales con sus atributos clínicos y regulatorios.
- [ ] Marca correctamente medicamentos de red fría, fracción controlada (Grupos I-III) y alto riesgo (LASA).
- [ ] Publica evento de actualización de catálogo hacia los módulos consumidores.

## Flujo principal

1. _Por definir por el responsable del CDU._

## Flujos alternos / excepciones

- _Por definir._

## Definición de terminado

- [ ] Código en la rama del CDU con pruebas unitarias.
- [ ] Pull request hacia `develop` aprobado y con CI en verde.
- [ ] Documento del CDU actualizado (flujo principal y alternos).

Documento: `docs/casos-de-uso/CDU-28-administracion-catalogo-medicamentos.md`