# CDU-05 · Emisión de Vale de Medicamento por Desabasto

| Campo | Valor |
|-------|-------|
| **ID** | CDU-05 |
| **Actor principal** | Farmacéutico / Sistema |
| **Tipo de operación** | Escritura (Compensación) |
| **Módulos involucrados** | Consulta Externa, Almacén |
| **Grupo funcional** | Dispensación ambulatoria y vales |
| **Microservicio** | `Farmacia.Dispensacion.Api` (dominio: dispensación) |
| **Rama de trabajo** | `feature/bolstalex` |
| **Responsable** | @BolstAlex |

## Descripción y efecto

Genera vale con folio oficial y vigencia cuando una clave del cuadro básico carece de existencia física.

## Criterios de aceptación

- [x] Detecta cuando una clave prescrita no tiene existencia física.
- [x] Genera un vale con folio oficial, código de barras y fecha de vigencia.
- [x] Devuelve el folio del vale a Consulta Externa.

## Flujo principal

1. Al apartar una receta (CDU-04) o una entrega resurtible (CDU-03), la asignación PEPS de una clave termina con
   faltante: no hay existencia libre suficiente.
2. Por esa partida se genera un vale con folio oficial `FAR-VAL-…`, código de barras (el folio sin guiones), la
   cantidad pendiente, la fecha de emisión, vigencia de 15 días y estado `PENDIENTE`, ligado a la partida de la receta.
3. Lo que sí había queda apartado y la receta pasa a `PARCIAL_CON_VALE`.
4. Farmacia pide resurtido a Almacén por la clave (el doble del faltante, mínimo 50 piezas) con `IAlmacenClient`:
   simulado, o `POST /api/solicitudes-insumos` en modo `Http`.
5. La respuesta de `FAR-3` lleva los folios en `foliosVales`, así que Consulta Externa los recibe en la misma llamada.
   `FAR-4` (`GET /api/recetas/{folioReceta}`) también lista los vales de la receta.
6. El vale se consulta por folio o por código de barras con `GET /api/vales/{folioVale}`: clave, medicamento, cantidad
   pendiente, estado, emisión, vigencia y si ya venció. En la web se ve en **Recetas y ventanilla** y en **Vales por
   desabasto** (`/Dispensacion/Vales`).

## Flujos alternos / excepciones

- Existencia parcial: se aparta lo disponible y el vale cubre solo el faltante.
- Varias claves sin existencia: un vale por cada una.
- Almacén no disponible: el vale se genera igual y `observacionesClinicas` avisa que la solicitud de resurtido quedó
  pendiente.
- Vale con la vigencia vencida: la consulta lo muestra como `VENCIDO`.
- Folio o código inexistente: `404 VALE_NO_ENCONTRADO`.
- Una receta rechazada (sin derechos, médico no validado o vencida) no genera vales.

## Definición de terminado

- [x] Código en la rama del CDU con pruebas unitarias.
- [x] Pull request hacia `develop` aprobado y con CI en verde.
- [x] Documento del CDU actualizado (flujo principal y alternos).
