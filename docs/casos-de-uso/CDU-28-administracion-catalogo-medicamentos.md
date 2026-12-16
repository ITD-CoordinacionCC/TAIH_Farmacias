# CDU-28 · Administración del Catálogo Institucional de Medicamentos

| Campo | Valor |
|-------|-------|
| **ID** | CDU-28 |
| **Actor principal** | Farmacéutico |
| **Tipo de operación** | Escritura / Evento |
| **Módulos involucrados** | Consulta Externa, Urgencias, Piso, Quirófano, Imagenología |
| **Grupo funcional** | Inventario, red fría y abasto |
| **Microservicio** | `Farmacia.Dispensacion.Api` (dominio: catálogo e inventario) |
| **Rama de trabajo** | `feature/angelornelas16` |
| **Responsable** | @AngelOrnelas16 |

## Descripción y efecto

Gestiona altas y actualizaciones de claves del Cuadro Básico (12 a 14 dígitos), denominación genérica, concentración, presentación, vías, grupo terapéutico, fracción controlada, red fría y alto riesgo; publica cambios por evento.

**Implementación:** Permite administrar claves institucionales, datos clínicos y regulatorios, y propagar los cambios para que los módulos consumidores los consulten mediante el contrato GET.

## Criterios de aceptación

- [x] Permite dar de alta y actualizar claves institucionales con sus atributos clínicos y regulatorios.
- [x] Marca correctamente medicamentos de red fría, fracción controlada (Grupos I-III) y alto riesgo (LASA).
- [x] Publica evento de actualización de catálogo hacia los módulos consumidores.

## Flujo principal

1. El usuario autorizado registra el medicamento con `POST /api/medicamentos` o modifica una ficha con `PUT /api/medicamentos/{id}`.
2. La validación revisa clave institucional, denominación, concentración, presentación, vías de administración, grupo terapéutico, fracción controlada, red fría y alto riesgo.
3. La operación guarda la ficha y una entrada auditable de cambio de catálogo.
4. Los módulos consumidores consultan el catálogo con `GET /api/medicamentos` y sondean `GET /api/medicamentos/cambios?desde={fecha}` para recuperar las actualizaciones. Las dos rutas están en la API externa (puerto 5109); la de cambios se publicó ahí el 15 de diciembre (PR #101).

## Flujos alternos / excepciones

- Una clave duplicada o con formato inválido se rechaza sin guardar el cambio.
- La desactivación se conserva como actualización del catálogo para que los consumidores dejen de ofrecer el medicamento.
- No se publica una notificación push; los consumidores consultan los cambios según el contrato.

## Definición de terminado

- [x] Alta y actualización de los atributos institucionales implementadas.
- [x] Consulta de cambios de catálogo con prueba unitaria.
- [x] Flujo y excepciones documentados.
- [x] Pull request hacia `develop` aprobado y CI en verde.
