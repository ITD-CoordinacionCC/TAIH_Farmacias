# CDU-18 · Control de Condiciones Ambientales (Humedad, Iluminación y Resguardo Físico)

| Campo | Valor |
|-------|-------|
| **ID** | CDU-18 |
| **Actor principal** | Personal Farmacia / Sensores |
| **Tipo de operación** | Escritura Periódica / Gestión |
| **Módulos involucrados** | Almacenamiento Físico, Seguridad Informática |
| **Grupo funcional** | Inventario, red fría y abasto |
| **Microservicio** | `Farmacia.CatalogoInventario.Api` |
| **Rama de trabajo** | `feature/angelornelas16` |
| **Responsable** | @AngelOrnelas16 |

## Descripción y efecto

Monitorea humedad relativa, temperatura ambiente controlada, protección lumínica para medicamentos fotosensibles y asignación segura en anaquel o bóveda.

## Criterios de aceptación

- [ ] Registra periódicamente las lecturas de humedad relativa y temperatura ambiente controlada, alertando ante desviaciones fuera de norma.
- [ ] Verifica y documenta la protección lumínica para medicamentos fotosensibles.
- [ ] Gestiona la asignación segura en anaquel o bóveda (notificando eventos de auditoría de resguardo hacia Seguridad Informática).

## Flujo principal

1. _Por definir por el responsable del CDU._

## Flujos alternos / excepciones

- _Por definir._

## Definición de terminado

- [ ] Código en la rama del CDU con pruebas unitarias.
- [ ] Pull request hacia `develop` aprobado y con CI en verde.
- [ ] Documento del CDU actualizado (flujo principal y alternos).

Documento: `docs/casos-de-uso/CDU-18-control-condiciones-ambientales.md`