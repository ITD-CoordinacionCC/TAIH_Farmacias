# CDU-19 · Semaforización y Gestión de Caducidades

| Campo | Valor |
|-------|-------|
| **ID** | CDU-19 |
| **Actor principal** | Sistema Automatizado |
| **Tipo de operación** | Lectura Analítica |
| **Módulos involucrados** | Almacén General |
| **Grupo funcional** | Inventario, red fría y abasto |
| **Microservicio** | `Farmacia.CatalogoInventario.Api` |
| **Rama de trabajo** | `feature/angelornelas16` |
| **Responsable** | @AngelOrnelas16 |

## Descripción y efecto

Clasifica el stock en Verde (>6 meses), Amarillo (3-6 meses) y Rojo (<3 meses) para forzar rotación prioritaria PEPS/FEFO o gestión de canje.

## Criterios de aceptación

- [ ] Clasifica el stock: Verde > 6 meses, Amarillo 3–6 meses, Rojo < 3 meses.
- [ ] La clasificación se ejecuta de forma automática y periódica.
- [ ] Produce un reporte de lotes en rojo para forzar rotación prioritaria PEPS/FEFO o gestión de canje con Almacén General.

## Flujo principal

1. _Por definir por el responsable del CDU._

## Flujos alternos / excepciones

- _Por definir._

## Definición de terminado

- [ ] Código en la rama del CDU con pruebas unitarias.
- [ ] Pull request hacia `develop` aprobado y con CI en verde.
- [ ] Documento del CDU actualizado (flujo principal y alternos).