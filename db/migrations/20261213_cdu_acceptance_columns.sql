-- Additive schema changes for CDU-01, CDU-03, CDU-04, CDU-07 and CDU-08.
-- Safe to apply to an existing PostgreSQL database; all columns are additive.
ALTER TABLE dispensacion.validaciones_derecho
    ADD COLUMN IF NOT EXISTS usuario_referencia varchar(100);

ALTER TABLE dispensacion.recetas
    ADD COLUMN IF NOT EXISTS intervalo_resurtido_dias integer NOT NULL DEFAULT 30,
    ADD COLUMN IF NOT EXISTS fecha_siguiente_resurtido date;

UPDATE dispensacion.recetas r
SET fecha_siguiente_resurtido = COALESCE(
    (SELECT MAX(d.fecha_entrega)::date
     FROM dispensacion.dispensaciones d
     WHERE d.receta_id = r.receta_id AND d.fecha_entrega IS NOT NULL),
    CURRENT_DATE
) + r.intervalo_resurtido_dias
WHERE r.es_resurtible
  AND r.numero_resurtidos < r.maximo_resurtidos
  AND r.fecha_siguiente_resurtido IS NULL;

ALTER TABLE inventario.existencias
    ADD COLUMN IF NOT EXISTS row_version bigint NOT NULL DEFAULT 0;

CREATE OR REPLACE FUNCTION inventario.incrementar_row_version_existencias()
RETURNS trigger
LANGUAGE plpgsql
AS $$
BEGIN
    NEW.row_version := OLD.row_version + 1;
    RETURN NEW;
END;
$$;

DROP TRIGGER IF EXISTS trg_existencias_row_version ON inventario.existencias;
CREATE TRIGGER trg_existencias_row_version
BEFORE UPDATE ON inventario.existencias
FOR EACH ROW
EXECUTE FUNCTION inventario.incrementar_row_version_existencias();

ALTER TABLE dispensacion.solicitudes_urgentes
    ADD COLUMN IF NOT EXISTS precinto_id varchar(80),
    ADD COLUMN IF NOT EXISTS fecha_apertura_precinto timestamptz,
    ADD COLUMN IF NOT EXISTS estado_conciliacion varchar(20) NOT NULL DEFAULT 'PENDIENTE',
    ADD COLUMN IF NOT EXISTS fecha_conciliacion timestamptz,
    ADD COLUMN IF NOT EXISTS conciliado_por varchar(100);

ALTER TABLE dispensacion.despachos
    ADD COLUMN IF NOT EXISTS ventana_inicio_utc timestamptz,
    ADD COLUMN IF NOT EXISTS ventana_fin_utc timestamptz,
    ADD COLUMN IF NOT EXISTS version_ordenes varchar(100),
    ADD COLUMN IF NOT EXISTS tipo_intervencion varchar(100),
    ADD COLUMN IF NOT EXISTS anestesiologo_uuid varchar(100),
    ADD COLUMN IF NOT EXISTS consumo_real_json text,
    ADD COLUMN IF NOT EXISTS hoja_consumo_referencia varchar(100),
    ADD COLUMN IF NOT EXISTS estado_conciliacion_kit varchar(20) NOT NULL DEFAULT 'PENDIENTE',
    ADD COLUMN IF NOT EXISTS fecha_conciliacion_kit timestamptz,
    ADD COLUMN IF NOT EXISTS conciliado_por_kit varchar(100);
