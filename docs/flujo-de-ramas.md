# Flujo de ramas

```
feature/<integrante>  --PR-->  develop  --PR-->  staging  --PR-->  main
                                                    ^                ^
hotfix/*  ------------------------------------------+----------------+
```

| Rama | Uso | Recibe PR desde |
|------|-----|-----------------|
| `main` | Producción | `staging`, `hotfix/*` |
| `staging` | Pruebas / QA | `develop`, `hotfix/*` |
| `develop` | Integración | `feature/<integrante>`, `fix/*`, `chore/*`, `docs/*`, `hotfix/*` |
| `feature/<integrante>` | Trabajo de cada integrante sobre sus CDU | - |

Cada integrante tiene su rama y su carga de trabajo en `docs/cargas/<integrante>.md`.

Reglas que valida el workflow **Validar flujo de ramas**:

- Un PR solo puede ir al destino permitido en la tabla.
- El título de un PR desde `feature/<integrante>` debe incluir los CDU que entrega (`CDU-XX`).
- Las ramas `fix/<tema>`, `chore/<tema>` y `docs/<tema>` son para correcciones, mejoras que tocan varios casos de uso
  y documentación. Su título no lleva `CDU-XX` (por ejemplo, los PR #101, #102 y #103).

El workflow **Seguimiento de CDU** actualiza el estado del issue de cada CDU mencionado en el título,
la descripción o los commits del PR:
`estado:en-desarrollo` -> `estado:integrado-develop` -> `estado:en-staging` -> `estado:liberado` (se cierra).

- El issue solo se cierra cuando el PR llega a `main`.
- Menciona **solo** los CDU que entregas: cualquier otro `CDU-XX` en el título, la descripción o el título de un
  commit le cambia la etiqueta a ese issue. En PRs de documentación o de workflows no escribas ningún `CDU-XX`.
- Escribe cada CDU completo (`CDU-03, CDU-04`), no como rango (`CDU-03..CDU-05`): el workflow no expande rangos.

## Protección de las ramas principales

`develop`, `staging` y `main` solo cambian por pull request, y para fusionar hacen falta:

- **1 aprobación** de otro integrante.
- Los checks **Validar flujo de ramas** y **Compilar y probar** en verde. Si el workflow falla, no se puede fusionar.

Las reglas también aplican a los administradores del repositorio: nadie cambia las ramas principales sin la
autorización del equipo. `develop` es la rama por defecto; `main` nunca lo es.

## Workflows

| Archivo | Cuándo corre | Qué hace |
|---------|--------------|----------|
| `actions.yml` | Push a `develop`, `staging`, `main`, `feature/**`, `fix/**` o `hotfix/**`, y PR hacia `develop`, `staging` o `main` (las ramas `chore/` y `docs/` solo se prueban en su PR) | Restaura, compila y corre las pruebas; construye las imágenes de Docker; sube los resultados |
| `actionsvariables.yml` | Push a `develop`, `staging` o `main`, o a mano | Publica la API y la Web y sube el artefacto `farmacia-<rama>-<commit>` para el despliegue |
| `validar-flujo-ramas.yml` | Cada PR | Revisa que el PR vaya al destino permitido |
| `seguimiento-cdu.yml` | Al abrir y fusionar PRs | Mueve las etiquetas `estado:*` de los issues |

La rama `workflows` sirve para probar cambios a los workflows antes de llevarlos a `develop`.

## Cómo trabajar

```bash
git fetch origin
git switch feature/<tu-usuario>
git pull origin develop          # traer lo último de develop
# ... cambios ...
git commit -m "CDU-04: asignación PEPS de lotes" -m "Asigna los lotes por fecha de caducidad (primero en caducar, primero en salir) y agrega sus pruebas."
git push origin feature/<tu-usuario>
gh pr create --base develop --title "CDU-04: asignación PEPS de lotes"
```

- **Cada commit lleva título y descripción** (`-m "título" -m "descripción"`): el título dice qué cambió y la
  descripción explica por qué y cómo se probó.
- Indica siempre la rama al hacer `push`, aunque ya estés en ella.
- Trabaja desde la terminal, no editando archivos en la página de GitHub, para no alterar el historial.

Entrega por PR cada CDU (o un grupo pequeño de CDU) en cuanto esté listo, sin esperar a terminar toda la carga.

## Clonar con SSH

```bash
ssh-keygen -t ed25519 -C "<tu-correo-institucional>"
cat ~/.ssh/id_ed25519.pub        # copiar la llave pública
```

1. En GitHub, **Settings → SSH and GPG keys → New SSH key** y pegar la llave pública.
2. Clonar con la URL SSH del repositorio:

```bash
git clone git@github.com:ITD-CoordinacionCC/TAIH_Farmacias.git
```

Para desplegar desde un servidor se usa una **deploy key** propia del repositorio
(**Settings → Deploy keys**), no la llave personal.
