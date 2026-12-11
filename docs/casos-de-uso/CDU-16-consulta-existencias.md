# CDU-16 · Consulta Masiva de Existencias y Catálogo

| Campo | Valor |
|-------|-------|
| **ID** | CDU-16 |
| **Actor principal** | Médicos / Servicios Clínicos |
| **Tipo de operación** | Lectura Masiva (High QPS) |
| **Módulos involucrados** | Consulta Externa, Urgencias, Piso, Quirófano |
| **Grupo funcional** | Inventario, red fría y abasto |
| **Microservicio** | `Farmacia.Dispensacion.Api` (dominio: catálogo e inventario) |
| **Rama de trabajo** | `feature/22041153ems` |
| **Responsable** | @22041153ems |

## Descripción y efecto

Consulta concurrente de existencias y disponibilidad por clave institucional (o sustitutos) optimizada en memoria/Redis para soportar 80,000 usuarios simultáneos.

## Criterios de aceptación

- [ ] Consulta disponibilidad por clave institucional (y claves sustitutas equivalentes) usando caché L1 (memoria) y L2 (Redis) para soportar 80,000 usuarios simultáneos.
  - Parcial: la caché es solo en memoria (L1, 15 segundos; ver en el flujo qué operaciones la borran antes). No hay
    Redis (L2) ni prueba de carga de 80,000 usuarios. Las claves sustitutas sí se devuelven en `alternativas`.
- [x] Las lecturas resueltas en caché no llegan a la base de datos relacional.
- [x] La caché se invalida o actualiza automáticamente cuando cambia el stock disponible.

## Flujo principal

1. Un módulo clínico (`CE`, `URG`, `HOS`, `QX`, `TS`, con token `SERVICIO`) o un usuario de Farmacia con cualquier rol
   `FAR_*` consulta el catálogo en `GET /api/medicamentos` (`FAR-1`). Filtros opcionales: `claveMedicamento`,
   `busqueda` (o `q`; busca en la clave, la denominación genérica y el grupo terapéutico), `soloAltoRiesgo` y
   `soloRedFria`. Solo se listan medicamentos activos, ordenados por denominación genérica.
2. Para saber cuánto hay de una clave consulta `GET /api/existencias?claveMedicamento={clave}` (`FAR-2`). La clave se
   acepta con o sin puntos o guiones y se responde sin ellos.
3. Si la respuesta de esa clave está en la caché en memoria, se devuelve sin consultar la base.
4. Si no, se lee de la réplica de lectura (`IReadDbContext`): se suma `cantidad_existente - cantidad_reservada` de los
   lotes `ACTIVO` no caducados. `disponible` es `true` si la suma es mayor que cero.
5. En `alternativas` van las equivalencias activas de la clave en el catálogo de alternativas terapéuticas (el que
   administra CDU-25) que tienen existencia, con su `cantidadDisponible`.
6. La respuesta se guarda en caché 15 segundos y se responde `200` con `type` `existencia`.
7. Estas operaciones borran de la caché la entrada de la clave que mueven, así que la siguiente consulta lee la
   cantidad nueva: recepción de lotes, receta, entrega en ventanilla, canje de vale, resurtible, despachos, solicitud
   urgente, devolución, baja técnica y bloqueo de lote. El ajuste por conteo de auditoría física y el consumo de carro
   rojo no la borran: se reflejan cuando la entrada vence, a más tardar en 15 segundos.
8. En la web, la pantalla **Catálogo y existencias** (`/Inventario/Catalogo`, todos los roles) busca con los mismos
   filtros y, al elegir una clave, muestra su existencia y sus alternativas con existencia.

## Flujos alternos / excepciones

- Sin `claveMedicamento`, o con una clave que no tiene de 12 a 14 dígitos: `400 DATOS_INVALIDOS`.
- Clave que no existe o está inactiva: `404 MEDICAMENTO_NO_ENCONTRADO`.
- Clave sin existencia: `200` con `disponible: false`, `cantidadDisponible: 0` y las alternativas que sí tengan.
- Sin equivalencias configuradas, o ninguna con existencia: `alternativas: []`.
- `FAR-1` sin coincidencias: `200` con lista vacía.
- Sin token: `401 NO_AUTENTICADO`.
- La existencia de una alternativa, o una equivalencia recién agregada o desactivada, puede tardar hasta 15 segundos
  en reflejarse: la caché se borra por la clave consultada, no por sus alternativas.

## Definición de terminado

- [x] Código en la rama del CDU con pruebas unitarias.
- [x] Pull request hacia `develop` aprobado y con CI en verde.
- [x] Documento del CDU actualizado (flujo principal y alternos).
