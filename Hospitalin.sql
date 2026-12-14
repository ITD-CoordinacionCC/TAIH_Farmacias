--
-- PostgreSQL database dump
--

\restrict xltSpq7y8pf9AT9obmnZdc3bmrgEoulgoGnBR1QcFscubGC09kCQslsQPll86rS

-- Dumped from database version 18.6
-- Dumped by pg_dump version 18.6

-- Started on 2026-12-08 23:35:31

SET statement_timeout = 0;
SET lock_timeout = 0;
SET idle_in_transaction_session_timeout = 0;
SET transaction_timeout = 0;
SET client_encoding = 'UTF8';
SET standard_conforming_strings = on;
SELECT pg_catalog.set_config('search_path', '', false);
SET check_function_bodies = false;
SET xmloption = content;
SET client_min_messages = warning;
SET row_security = off;

--
-- TOC entry 8 (class 2615 OID 24809)
-- Name: controlados; Type: SCHEMA; Schema: -; Owner: postgres
--

CREATE SCHEMA controlados;


ALTER SCHEMA controlados OWNER TO postgres;

--
-- TOC entry 6 (class 2615 OID 24807)
-- Name: dispensacion; Type: SCHEMA; Schema: -; Owner: postgres
--

CREATE SCHEMA dispensacion;


ALTER SCHEMA dispensacion OWNER TO postgres;

--
-- TOC entry 9 (class 2615 OID 24810)
-- Name: inventario; Type: SCHEMA; Schema: -; Owner: postgres
--

CREATE SCHEMA inventario;


ALTER SCHEMA inventario OWNER TO postgres;

--
-- TOC entry 7 (class 2615 OID 24808)
-- Name: validacion_clinica; Type: SCHEMA; Schema: -; Owner: postgres
--

CREATE SCHEMA validacion_clinica;


ALTER SCHEMA validacion_clinica OWNER TO postgres;

SET default_tablespace = '';

SET default_table_access_method = heap;

--
-- TOC entry 276 (class 1259 OID 25521)
-- Name: auditorias_controlados; Type: TABLE; Schema: controlados; Owner: postgres
--

CREATE TABLE controlados.auditorias_controlados (
    auditoria_id bigint NOT NULL,
    almacen_id bigint NOT NULL,
    auditor_referencia character varying(100) NOT NULL,
    fecha_auditoria timestamp with time zone DEFAULT CURRENT_TIMESTAMP NOT NULL,
    tipo_auditoria character varying(30) NOT NULL,
    resultado character varying(30) NOT NULL,
    observaciones text,
    acciones_correctivas text,
    CONSTRAINT chk_resultado_auditoria CHECK (((resultado)::text = ANY ((ARRAY['SATISFACTORIO'::character varying, 'CON_OBSERVACIONES'::character varying, 'NO_SATISFACTORIO'::character varying])::text[]))),
    CONSTRAINT chk_tipo_auditoria CHECK (((tipo_auditoria)::text = ANY ((ARRAY['ORDINARIA'::character varying, 'EXTRAORDINARIA'::character varying, 'INVENTARIO'::character varying])::text[])))
);


ALTER TABLE controlados.auditorias_controlados OWNER TO postgres;

--
-- TOC entry 275 (class 1259 OID 25520)
-- Name: auditorias_controlados_auditoria_id_seq; Type: SEQUENCE; Schema: controlados; Owner: postgres
--

ALTER TABLE controlados.auditorias_controlados ALTER COLUMN auditoria_id ADD GENERATED ALWAYS AS IDENTITY (
    SEQUENCE NAME controlados.auditorias_controlados_auditoria_id_seq
    START WITH 1
    INCREMENT BY 1
    NO MINVALUE
    NO MAXVALUE
    CACHE 1
);


--
-- TOC entry 270 (class 1259 OID 25437)
-- Name: custodias; Type: TABLE; Schema: controlados; Owner: postgres
--

CREATE TABLE controlados.custodias (
    custodia_id bigint NOT NULL,
    responsable_referencia character varying(100) NOT NULL,
    cargo character varying(100) NOT NULL,
    almacen_id bigint NOT NULL,
    fecha_inicio timestamp with time zone DEFAULT CURRENT_TIMESTAMP NOT NULL,
    fecha_fin timestamp with time zone,
    activa boolean DEFAULT true NOT NULL,
    observaciones text,
    CONSTRAINT chk_fechas_custodia CHECK (((fecha_fin IS NULL) OR (fecha_fin >= fecha_inicio)))
);


ALTER TABLE controlados.custodias OWNER TO postgres;

--
-- TOC entry 269 (class 1259 OID 25436)
-- Name: custodias_custodia_id_seq; Type: SEQUENCE; Schema: controlados; Owner: postgres
--

ALTER TABLE controlados.custodias ALTER COLUMN custodia_id ADD GENERATED ALWAYS AS IDENTITY (
    SEQUENCE NAME controlados.custodias_custodia_id_seq
    START WITH 1
    INCREMENT BY 1
    NO MINVALUE
    NO MAXVALUE
    CACHE 1
);


--
-- TOC entry 278 (class 1259 OID 25543)
-- Name: detalles_auditoria; Type: TABLE; Schema: controlados; Owner: postgres
--

CREATE TABLE controlados.detalles_auditoria (
    detalle_auditoria_id bigint NOT NULL,
    auditoria_id bigint NOT NULL,
    medicamento_id bigint NOT NULL,
    lote_id bigint NOT NULL,
    cantidad_registrada integer NOT NULL,
    cantidad_contada integer NOT NULL,
    diferencia integer GENERATED ALWAYS AS ((cantidad_contada - cantidad_registrada)) STORED,
    observaciones text,
    CONSTRAINT chk_cantidad_contada CHECK ((cantidad_contada >= 0)),
    CONSTRAINT chk_cantidad_registrada CHECK ((cantidad_registrada >= 0))
);


ALTER TABLE controlados.detalles_auditoria OWNER TO postgres;

--
-- TOC entry 277 (class 1259 OID 25542)
-- Name: detalles_auditoria_detalle_auditoria_id_seq; Type: SEQUENCE; Schema: controlados; Owner: postgres
--

ALTER TABLE controlados.detalles_auditoria ALTER COLUMN detalle_auditoria_id ADD GENERATED ALWAYS AS IDENTITY (
    SEQUENCE NAME controlados.detalles_auditoria_detalle_auditoria_id_seq
    START WITH 1
    INCREMENT BY 1
    NO MINVALUE
    NO MAXVALUE
    CACHE 1
);


--
-- TOC entry 272 (class 1259 OID 25459)
-- Name: libro_control; Type: TABLE; Schema: controlados; Owner: postgres
--

CREATE TABLE controlados.libro_control (
    registro_id bigint NOT NULL,
    medicamento_id bigint NOT NULL,
    lote_id bigint NOT NULL,
    almacen_id bigint NOT NULL,
    tipo_registro character varying(20) NOT NULL,
    cantidad integer NOT NULL,
    saldo_resultante integer NOT NULL,
    documento_referencia character varying(100),
    responsable_referencia character varying(100) NOT NULL,
    fecha_registro timestamp with time zone DEFAULT CURRENT_TIMESTAMP NOT NULL,
    observaciones text,
    CONSTRAINT chk_cantidad_control CHECK ((cantidad > 0)),
    CONSTRAINT chk_saldo_control CHECK ((saldo_resultante >= 0)),
    CONSTRAINT chk_tipo_registro_control CHECK (((tipo_registro)::text = ANY ((ARRAY['ENTRADA'::character varying, 'SALIDA'::character varying, 'AJUSTE'::character varying, 'DEVOLUCION'::character varying])::text[])))
);


ALTER TABLE controlados.libro_control OWNER TO postgres;

--
-- TOC entry 271 (class 1259 OID 25458)
-- Name: libro_control_registro_id_seq; Type: SEQUENCE; Schema: controlados; Owner: postgres
--

ALTER TABLE controlados.libro_control ALTER COLUMN registro_id ADD GENERATED ALWAYS AS IDENTITY (
    SEQUENCE NAME controlados.libro_control_registro_id_seq
    START WITH 1
    INCREMENT BY 1
    NO MINVALUE
    NO MAXVALUE
    CACHE 1
);


--
-- TOC entry 274 (class 1259 OID 25495)
-- Name: movimientos_controlados; Type: TABLE; Schema: controlados; Owner: postgres
--

CREATE TABLE controlados.movimientos_controlados (
    movimiento_controlado_id bigint NOT NULL,
    registro_id bigint NOT NULL,
    custodia_id bigint NOT NULL,
    tipo_movimiento character varying(20) NOT NULL,
    motivo character varying(200) NOT NULL,
    documento_referencia character varying(100),
    fecha_movimiento timestamp with time zone DEFAULT CURRENT_TIMESTAMP NOT NULL,
    observaciones text,
    CONSTRAINT chk_tipo_movimiento_controlado CHECK (((tipo_movimiento)::text = ANY ((ARRAY['ENTRADA'::character varying, 'SALIDA'::character varying, 'AJUSTE'::character varying, 'DEVOLUCION'::character varying])::text[])))
);


ALTER TABLE controlados.movimientos_controlados OWNER TO postgres;

--
-- TOC entry 273 (class 1259 OID 25494)
-- Name: movimientos_controlados_movimiento_controlado_id_seq; Type: SEQUENCE; Schema: controlados; Owner: postgres
--

ALTER TABLE controlados.movimientos_controlados ALTER COLUMN movimiento_controlado_id ADD GENERATED ALWAYS AS IDENTITY (
    SEQUENCE NAME controlados.movimientos_controlados_movimiento_controlado_id_seq
    START WITH 1
    INCREMENT BY 1
    NO MINVALUE
    NO MAXVALUE
    CACHE 1
);


--
-- TOC entry 246 (class 1259 OID 25100)
-- Name: canjes_vales; Type: TABLE; Schema: dispensacion; Owner: postgres
--

CREATE TABLE dispensacion.canjes_vales (
    canje_id bigint NOT NULL,
    vale_id bigint NOT NULL,
    dispensacion_id bigint NOT NULL,
    cantidad_entregada integer NOT NULL,
    personal_referencia character varying(100),
    fecha_canje timestamp with time zone DEFAULT CURRENT_TIMESTAMP NOT NULL,
    CONSTRAINT chk_cantidad_canje CHECK ((cantidad_entregada > 0))
);


ALTER TABLE dispensacion.canjes_vales OWNER TO postgres;

--
-- TOC entry 245 (class 1259 OID 25099)
-- Name: canjes_vales_canje_id_seq; Type: SEQUENCE; Schema: dispensacion; Owner: postgres
--

ALTER TABLE dispensacion.canjes_vales ALTER COLUMN canje_id ADD GENERATED ALWAYS AS IDENTITY (
    SEQUENCE NAME dispensacion.canjes_vales_canje_id_seq
    START WITH 1
    INCREMENT BY 1
    NO MINVALUE
    NO MAXVALUE
    CACHE 1
);


--
-- TOC entry 250 (class 1259 OID 25149)
-- Name: despachos; Type: TABLE; Schema: dispensacion; Owner: postgres
--

CREATE TABLE dispensacion.despachos (
    despacho_id bigint NOT NULL,
    tipo_despacho character varying(30) NOT NULL,
    destino character varying(100) NOT NULL,
    referencia_externa character varying(100),
    solicitado_por character varying(100),
    estado character varying(25) DEFAULT 'SOLICITADO'::character varying NOT NULL,
    fecha_solicitud timestamp with time zone DEFAULT CURRENT_TIMESTAMP NOT NULL,
    fecha_entrega timestamp with time zone,
    recibido_por character varying(100),
    observaciones text,
    ventana_inicio_utc timestamp with time zone,
    ventana_fin_utc timestamp with time zone,
    version_ordenes character varying(100),
    tipo_intervencion character varying(100),
    anestesiologo_uuid character varying(100),
    consumo_real_json text,
    hoja_consumo_referencia character varying(100),
    estado_conciliacion_kit character varying(20) DEFAULT 'PENDIENTE' NOT NULL,
    fecha_conciliacion_kit timestamp with time zone,
    conciliado_por_kit character varying(100),
    CONSTRAINT chk_estado_despacho CHECK (((estado)::text = ANY ((ARRAY['SOLICITADO'::character varying, 'EN_PREPARACION'::character varying, 'DESPACHADO'::character varying, 'RECIBIDO'::character varying, 'CANCELADO'::character varying])::text[]))),
    CONSTRAINT chk_tipo_despacho CHECK (((tipo_despacho)::text = ANY ((ARRAY['SDU'::character varying, 'KIT_QUIRURGICO'::character varying, 'CARRO_ROJO'::character varying, 'BOTIQUIN'::character varying, 'IMAGENOLOGIA'::character varying, 'BANCO_SANGRE'::character varying, 'URGENTE'::character varying])::text[])))
);


ALTER TABLE dispensacion.despachos OWNER TO postgres;

--
-- TOC entry 249 (class 1259 OID 25148)
-- Name: despachos_despacho_id_seq; Type: SEQUENCE; Schema: dispensacion; Owner: postgres
--

ALTER TABLE dispensacion.despachos ALTER COLUMN despacho_id ADD GENERATED ALWAYS AS IDENTITY (
    SEQUENCE NAME dispensacion.despachos_despacho_id_seq
    START WITH 1
    INCREMENT BY 1
    NO MINVALUE
    NO MAXVALUE
    CACHE 1
);


--
-- TOC entry 252 (class 1259 OID 25166)
-- Name: detalles_despacho; Type: TABLE; Schema: dispensacion; Owner: postgres
--

CREATE TABLE dispensacion.detalles_despacho (
    detalle_despacho_id bigint NOT NULL,
    despacho_id bigint NOT NULL,
    medicamento_id bigint NOT NULL,
    lote_id bigint NOT NULL,
    almacen_id bigint NOT NULL,
    cantidad integer NOT NULL,
    observaciones text,
    CONSTRAINT chk_cantidad_despacho CHECK ((cantidad > 0))
);


ALTER TABLE dispensacion.detalles_despacho OWNER TO postgres;

--
-- TOC entry 251 (class 1259 OID 25165)
-- Name: detalles_despacho_detalle_despacho_id_seq; Type: SEQUENCE; Schema: dispensacion; Owner: postgres
--

ALTER TABLE dispensacion.detalles_despacho ALTER COLUMN detalle_despacho_id ADD GENERATED ALWAYS AS IDENTITY (
    SEQUENCE NAME dispensacion.detalles_despacho_detalle_despacho_id_seq
    START WITH 1
    INCREMENT BY 1
    NO MINVALUE
    NO MAXVALUE
    CACHE 1
);


--
-- TOC entry 256 (class 1259 OID 25221)
-- Name: detalles_devolucion; Type: TABLE; Schema: dispensacion; Owner: postgres
--

CREATE TABLE dispensacion.detalles_devolucion (
    detalle_devolucion_id bigint NOT NULL,
    devolucion_id bigint NOT NULL,
    lote_id bigint NOT NULL,
    cantidad integer NOT NULL,
    condicion character varying(30) NOT NULL,
    reincorporar_inventario boolean DEFAULT false NOT NULL,
    observaciones text,
    CONSTRAINT chk_cantidad_devolucion CHECK ((cantidad > 0)),
    CONSTRAINT chk_condicion_devolucion CHECK (((condicion)::text = ANY ((ARRAY['INTEGRO'::character varying, 'DANADO'::character varying, 'CADUCADO'::character varying, 'NO_APTO'::character varying])::text[])))
);


ALTER TABLE dispensacion.detalles_devolucion OWNER TO postgres;

--
-- TOC entry 255 (class 1259 OID 25220)
-- Name: detalles_devolucion_detalle_devolucion_id_seq; Type: SEQUENCE; Schema: dispensacion; Owner: postgres
--

ALTER TABLE dispensacion.detalles_devolucion ALTER COLUMN detalle_devolucion_id ADD GENERATED ALWAYS AS IDENTITY (
    SEQUENCE NAME dispensacion.detalles_devolucion_detalle_devolucion_id_seq
    START WITH 1
    INCREMENT BY 1
    NO MINVALUE
    NO MAXVALUE
    CACHE 1
);


--
-- TOC entry 242 (class 1259 OID 25036)
-- Name: detalles_dispensacion; Type: TABLE; Schema: dispensacion; Owner: postgres
--

CREATE TABLE dispensacion.detalles_dispensacion (
    detalle_dispensacion_id bigint NOT NULL,
    dispensacion_id bigint NOT NULL,
    detalle_receta_id bigint NOT NULL,
    lote_id bigint NOT NULL,
    almacen_id bigint NOT NULL,
    cantidad integer NOT NULL,
    fecha_registro timestamp with time zone DEFAULT CURRENT_TIMESTAMP NOT NULL,
    CONSTRAINT chk_cantidad_dispensada_detalle CHECK ((cantidad > 0))
);


ALTER TABLE dispensacion.detalles_dispensacion OWNER TO postgres;

--
-- TOC entry 241 (class 1259 OID 25035)
-- Name: detalles_dispensacion_detalle_dispensacion_id_seq; Type: SEQUENCE; Schema: dispensacion; Owner: postgres
--

ALTER TABLE dispensacion.detalles_dispensacion ALTER COLUMN detalle_dispensacion_id ADD GENERATED ALWAYS AS IDENTITY (
    SEQUENCE NAME dispensacion.detalles_dispensacion_detalle_dispensacion_id_seq
    START WITH 1
    INCREMENT BY 1
    NO MINVALUE
    NO MAXVALUE
    CACHE 1
);


--
-- TOC entry 238 (class 1259 OID 24987)
-- Name: detalles_receta; Type: TABLE; Schema: dispensacion; Owner: postgres
--

CREATE TABLE dispensacion.detalles_receta (
    detalle_receta_id bigint NOT NULL,
    receta_id bigint NOT NULL,
    medicamento_id bigint NOT NULL,
    dosis character varying(100) NOT NULL,
    via_administracion character varying(80) NOT NULL,
    frecuencia character varying(100),
    duracion_dias integer,
    cantidad_prescrita integer NOT NULL,
    cantidad_dispensada integer DEFAULT 0 NOT NULL,
    indicaciones text,
    CONSTRAINT chk_cantidad_dispensada CHECK (((cantidad_dispensada >= 0) AND (cantidad_dispensada <= cantidad_prescrita))),
    CONSTRAINT chk_cantidad_prescrita CHECK ((cantidad_prescrita > 0)),
    CONSTRAINT chk_duracion_dias CHECK (((duracion_dias IS NULL) OR (duracion_dias > 0)))
);


ALTER TABLE dispensacion.detalles_receta OWNER TO postgres;

--
-- TOC entry 237 (class 1259 OID 24986)
-- Name: detalles_receta_detalle_receta_id_seq; Type: SEQUENCE; Schema: dispensacion; Owner: postgres
--

ALTER TABLE dispensacion.detalles_receta ALTER COLUMN detalle_receta_id ADD GENERATED ALWAYS AS IDENTITY (
    SEQUENCE NAME dispensacion.detalles_receta_detalle_receta_id_seq
    START WITH 1
    INCREMENT BY 1
    NO MINVALUE
    NO MAXVALUE
    CACHE 1
);


--
-- TOC entry 254 (class 1259 OID 25201)
-- Name: devoluciones; Type: TABLE; Schema: dispensacion; Owner: postgres
--

CREATE TABLE dispensacion.devoluciones (
    devolucion_id bigint NOT NULL,
    dispensacion_id bigint,
    referencia_externa character varying(100),
    motivo character varying(200) NOT NULL,
    estado character varying(20) DEFAULT 'REGISTRADA'::character varying NOT NULL,
    registrado_por character varying(100),
    fecha_devolucion timestamp with time zone DEFAULT CURRENT_TIMESTAMP NOT NULL,
    observaciones text,
    CONSTRAINT chk_estado_devolucion CHECK (((estado)::text = ANY ((ARRAY['REGISTRADA'::character varying, 'EN_REVISION'::character varying, 'ACEPTADA'::character varying, 'RECHAZADA'::character varying, 'CONCILIADA'::character varying])::text[])))
);


ALTER TABLE dispensacion.devoluciones OWNER TO postgres;

--
-- TOC entry 253 (class 1259 OID 25200)
-- Name: devoluciones_devolucion_id_seq; Type: SEQUENCE; Schema: dispensacion; Owner: postgres
--

ALTER TABLE dispensacion.devoluciones ALTER COLUMN devolucion_id ADD GENERATED ALWAYS AS IDENTITY (
    SEQUENCE NAME dispensacion.devoluciones_devolucion_id_seq
    START WITH 1
    INCREMENT BY 1
    NO MINVALUE
    NO MAXVALUE
    CACHE 1
);


--
-- TOC entry 240 (class 1259 OID 25016)
-- Name: dispensaciones; Type: TABLE; Schema: dispensacion; Owner: postgres
--

CREATE TABLE dispensacion.dispensaciones (
    dispensacion_id bigint NOT NULL,
    receta_id bigint NOT NULL,
    estado character varying(30) DEFAULT 'EN_PROCESO'::character varying NOT NULL,
    auxiliar_referencia character varying(100),
    fecha_alistamiento timestamp with time zone,
    fecha_entrega timestamp with time zone,
    observaciones text,
    fecha_registro timestamp with time zone DEFAULT CURRENT_TIMESTAMP NOT NULL,
    CONSTRAINT chk_estado_dispensacion CHECK (((estado)::text = ANY ((ARRAY['EN_PROCESO'::character varying, 'LISTA_PARA_RECOGER'::character varying, 'PARCIAL_CON_VALE'::character varying, 'ENTREGADA'::character varying, 'RECHAZADA'::character varying, 'CANCELADA'::character varying])::text[])))
);


ALTER TABLE dispensacion.dispensaciones OWNER TO postgres;

--
-- TOC entry 239 (class 1259 OID 25015)
-- Name: dispensaciones_dispensacion_id_seq; Type: SEQUENCE; Schema: dispensacion; Owner: postgres
--

ALTER TABLE dispensacion.dispensaciones ALTER COLUMN dispensacion_id ADD GENERATED ALWAYS AS IDENTITY (
    SEQUENCE NAME dispensacion.dispensaciones_dispensacion_id_seq
    START WITH 1
    INCREMENT BY 1
    NO MINVALUE
    NO MAXVALUE
    CACHE 1
);


--
-- TOC entry 236 (class 1259 OID 24956)
-- Name: recetas; Type: TABLE; Schema: dispensacion; Owner: postgres
--

CREATE TABLE dispensacion.recetas (
    receta_id bigint NOT NULL,
    folio character varying(80) NOT NULL,
    paciente_referencia character varying(100) NOT NULL,
    medico_cedula character varying(50) NOT NULL,
    fecha_prescripcion timestamp with time zone NOT NULL,
    fecha_vigencia date NOT NULL,
    origen character varying(50) DEFAULT 'CONSULTA_EXTERNA'::character varying NOT NULL,
    estado character varying(30) DEFAULT 'RECIBIDA'::character varying NOT NULL,
    es_resurtible boolean DEFAULT false NOT NULL,
    numero_resurtidos integer DEFAULT 0 NOT NULL,
    maximo_resurtidos integer DEFAULT 0 NOT NULL,
    intervalo_resurtido_dias integer DEFAULT 30 NOT NULL,
    fecha_siguiente_resurtido date,
    observaciones text,
    fecha_registro timestamp with time zone DEFAULT CURRENT_TIMESTAMP NOT NULL,
    CONSTRAINT chk_estado_receta CHECK (((estado)::text = ANY ((ARRAY['RECIBIDA'::character varying, 'EN_VALIDACION'::character varying, 'LISTA_PARA_RECOGER'::character varying, 'PARCIAL_CON_VALE'::character varying, 'RECHAZADA'::character varying, 'ENTREGADA'::character varying, 'CANCELADA'::character varying, 'VENCIDA'::character varying])::text[]))),
    CONSTRAINT chk_origen_receta CHECK (((origen)::text = ANY ((ARRAY['CONSULTA_EXTERNA'::character varying, 'URGENCIAS'::character varying, 'HOSPITALIZACION'::character varying, 'OTRO'::character varying])::text[]))),
    CONSTRAINT chk_resurtidos CHECK (((numero_resurtidos >= 0) AND (maximo_resurtidos >= 0) AND (numero_resurtidos <= maximo_resurtidos)))
);


ALTER TABLE dispensacion.recetas OWNER TO postgres;

--
-- TOC entry 235 (class 1259 OID 24955)
-- Name: recetas_receta_id_seq; Type: SEQUENCE; Schema: dispensacion; Owner: postgres
--

ALTER TABLE dispensacion.recetas ALTER COLUMN receta_id ADD GENERATED ALWAYS AS IDENTITY (
    SEQUENCE NAME dispensacion.recetas_receta_id_seq
    START WITH 1
    INCREMENT BY 1
    NO MINVALUE
    NO MAXVALUE
    CACHE 1
);


--
-- TOC entry 248 (class 1259 OID 25123)
-- Name: solicitudes_urgentes; Type: TABLE; Schema: dispensacion; Owner: postgres
--

CREATE TABLE dispensacion.solicitudes_urgentes (
    solicitud_urgente_id bigint NOT NULL,
    referencia_urgencia character varying(100) NOT NULL,
    medicamento_id bigint NOT NULL,
    cantidad_solicitada integer NOT NULL,
    prioridad character varying(20) DEFAULT 'STAT'::character varying NOT NULL,
    estado character varying(25) DEFAULT 'SOLICITADA'::character varying NOT NULL,
    solicitante_referencia character varying(100),
    fecha_solicitud timestamp with time zone DEFAULT CURRENT_TIMESTAMP NOT NULL,
    fecha_atencion timestamp with time zone,
    observaciones text,
    precinto_id character varying(80),
    fecha_apertura_precinto timestamp with time zone,
    estado_conciliacion character varying(20) DEFAULT 'PENDIENTE' NOT NULL,
    fecha_conciliacion timestamp with time zone,
    conciliado_por character varying(100),
    CONSTRAINT chk_cantidad_urgente CHECK ((cantidad_solicitada > 0)),
    CONSTRAINT chk_estado_urgente CHECK (((estado)::text = ANY ((ARRAY['SOLICITADA'::character varying, 'EN_PROCESO'::character varying, 'DESPACHADA'::character varying, 'RECHAZADA'::character varying, 'CANCELADA'::character varying])::text[]))),
    CONSTRAINT chk_prioridad_urgente CHECK (((prioridad)::text = ANY ((ARRAY['STAT'::character varying, 'ALTA'::character varying, 'NORMAL'::character varying])::text[])))
);


ALTER TABLE dispensacion.solicitudes_urgentes OWNER TO postgres;

--
-- TOC entry 247 (class 1259 OID 25122)
-- Name: solicitudes_urgentes_solicitud_urgente_id_seq; Type: SEQUENCE; Schema: dispensacion; Owner: postgres
--

ALTER TABLE dispensacion.solicitudes_urgentes ALTER COLUMN solicitud_urgente_id ADD GENERATED ALWAYS AS IDENTITY (
    SEQUENCE NAME dispensacion.solicitudes_urgentes_solicitud_urgente_id_seq
    START WITH 1
    INCREMENT BY 1
    NO MINVALUE
    NO MAXVALUE
    CACHE 1
);


--
-- TOC entry 244 (class 1259 OID 25071)
-- Name: vales; Type: TABLE; Schema: dispensacion; Owner: postgres
--

CREATE TABLE dispensacion.vales (
    vale_id bigint NOT NULL,
    folio character varying(80) NOT NULL,
    codigo_barras character varying(150) NOT NULL,
    detalle_receta_id bigint NOT NULL,
    cantidad_pendiente integer NOT NULL,
    fecha_emision timestamp with time zone DEFAULT CURRENT_TIMESTAMP NOT NULL,
    fecha_vigencia date NOT NULL,
    estado character varying(20) DEFAULT 'PENDIENTE'::character varying NOT NULL,
    observaciones text,
    CONSTRAINT chk_cantidad_vale CHECK ((cantidad_pendiente > 0)),
    CONSTRAINT chk_estado_vale CHECK (((estado)::text = ANY ((ARRAY['PENDIENTE'::character varying, 'CANJEADO'::character varying, 'VENCIDO'::character varying, 'CANCELADO'::character varying])::text[])))
);


ALTER TABLE dispensacion.vales OWNER TO postgres;

--
-- TOC entry 243 (class 1259 OID 25070)
-- Name: vales_vale_id_seq; Type: SEQUENCE; Schema: dispensacion; Owner: postgres
--

ALTER TABLE dispensacion.vales ALTER COLUMN vale_id ADD GENERATED ALWAYS AS IDENTITY (
    SEQUENCE NAME dispensacion.vales_vale_id_seq
    START WITH 1
    INCREMENT BY 1
    NO MINVALUE
    NO MAXVALUE
    CACHE 1
);


--
-- TOC entry 234 (class 1259 OID 24940)
-- Name: validaciones_derecho; Type: TABLE; Schema: dispensacion; Owner: postgres
--

CREATE TABLE dispensacion.validaciones_derecho (
    validacion_id bigint NOT NULL,
    paciente_referencia character varying(100) NOT NULL,
    nss_curp character varying(30) NOT NULL,
    cedula_trabajo_social character varying(50),
    derecho_vigente boolean NOT NULL,
    resultado character varying(20) NOT NULL,
    observaciones text,
    fecha_validacion timestamp with time zone DEFAULT CURRENT_TIMESTAMP NOT NULL,
    usuario_referencia character varying(100),
    CONSTRAINT chk_resultado_derecho CHECK (((resultado)::text = ANY ((ARRAY['AUTORIZADO'::character varying, 'RECHAZADO'::character varying, 'PENDIENTE'::character varying])::text[])))
);


ALTER TABLE dispensacion.validaciones_derecho OWNER TO postgres;

--
-- TOC entry 233 (class 1259 OID 24939)
-- Name: validaciones_derecho_validacion_id_seq; Type: SEQUENCE; Schema: dispensacion; Owner: postgres
--

ALTER TABLE dispensacion.validaciones_derecho ALTER COLUMN validacion_id ADD GENERATED ALWAYS AS IDENTITY (
    SEQUENCE NAME dispensacion.validaciones_derecho_validacion_id_seq
    START WITH 1
    INCREMENT BY 1
    NO MINVALUE
    NO MAXVALUE
    CACHE 1
);


--
-- TOC entry 228 (class 1259 OID 24861)
-- Name: almacenes; Type: TABLE; Schema: inventario; Owner: postgres
--

CREATE TABLE inventario.almacenes (
    almacen_id bigint NOT NULL,
    nombre character varying(100) NOT NULL,
    tipo character varying(20) NOT NULL,
    ubicacion character varying(150) NOT NULL,
    descripcion text,
    activo boolean DEFAULT true NOT NULL,
    fecha_registro timestamp with time zone DEFAULT CURRENT_TIMESTAMP NOT NULL,
    CONSTRAINT chk_tipo_almacen CHECK (((tipo)::text = ANY ((ARRAY['CENTRAL'::character varying, 'SUBALMACEN'::character varying])::text[])))
);


ALTER TABLE inventario.almacenes OWNER TO postgres;

--
-- TOC entry 227 (class 1259 OID 24860)
-- Name: almacenes_almacen_id_seq; Type: SEQUENCE; Schema: inventario; Owner: postgres
--

ALTER TABLE inventario.almacenes ALTER COLUMN almacen_id ADD GENERATED ALWAYS AS IDENTITY (
    SEQUENCE NAME inventario.almacenes_almacen_id_seq
    START WITH 1
    INCREMENT BY 1
    NO MINVALUE
    NO MAXVALUE
    CACHE 1
);


--
-- TOC entry 284 (class 1259 OID 25626)
-- Name: bitacora_intermodular; Type: TABLE; Schema: inventario; Owner: postgres
--

CREATE TABLE inventario.bitacora_intermodular (
    bitacora_id bigint NOT NULL,
    modulo_origen character varying(100) NOT NULL,
    modulo_destino character varying(100) NOT NULL,
    tipo_operacion character varying(100) NOT NULL,
    referencia_id character varying(100),
    detalle text,
    fecha timestamp with time zone DEFAULT CURRENT_TIMESTAMP NOT NULL,
    acuse boolean DEFAULT false NOT NULL,
    fecha_acuse timestamp with time zone,
    acuse_por character varying(100),
    estado_envio character varying(20),
    fecha_transito timestamp with time zone,
    observaciones text
);


ALTER TABLE inventario.bitacora_intermodular OWNER TO postgres;

--
-- TOC entry 283 (class 1259 OID 25625)
-- Name: bitacora_intermodular_bitacora_id_seq; Type: SEQUENCE; Schema: inventario; Owner: postgres
--

ALTER TABLE inventario.bitacora_intermodular ALTER COLUMN bitacora_id ADD GENERATED ALWAYS AS IDENTITY (
    SEQUENCE NAME inventario.bitacora_intermodular_bitacora_id_seq
    START WITH 1
    INCREMENT BY 1
    NO MINVALUE
    NO MAXVALUE
    CACHE 1
);


--
-- TOC entry 280 (class 1259 OID 25581)
-- Name: condiciones_almacenamiento; Type: TABLE; Schema: inventario; Owner: postgres
--

CREATE TABLE inventario.condiciones_almacenamiento (
    lectura_id bigint NOT NULL,
    almacen_id bigint NOT NULL,
    temperatura numeric(5,2),
    humedad numeric(5,2),
    iluminacion numeric(8,2),
    fecha_hora timestamp with time zone DEFAULT CURRENT_TIMESTAMP NOT NULL,
    origen_sensor character varying(100),
    observaciones text,
    CONSTRAINT chk_humedad CHECK (((humedad IS NULL) OR ((humedad >= (0)::numeric) AND (humedad <= (100)::numeric)))),
    CONSTRAINT chk_iluminacion CHECK (((iluminacion IS NULL) OR (iluminacion >= (0)::numeric)))
);


ALTER TABLE inventario.condiciones_almacenamiento OWNER TO postgres;

--
-- TOC entry 279 (class 1259 OID 25580)
-- Name: condiciones_almacenamiento_lectura_id_seq; Type: SEQUENCE; Schema: inventario; Owner: postgres
--

ALTER TABLE inventario.condiciones_almacenamiento ALTER COLUMN lectura_id ADD GENERATED ALWAYS AS IDENTITY (
    SEQUENCE NAME inventario.condiciones_almacenamiento_lectura_id_seq
    START WITH 1
    INCREMENT BY 1
    NO MINVALUE
    NO MAXVALUE
    CACHE 1
);


--
-- TOC entry 230 (class 1259 OID 24880)
-- Name: existencias; Type: TABLE; Schema: inventario; Owner: postgres
--

CREATE TABLE inventario.existencias (
    existencia_id bigint NOT NULL,
    lote_id bigint NOT NULL,
    almacen_id bigint NOT NULL,
    cantidad_existente integer DEFAULT 0 NOT NULL,
    cantidad_reservada integer DEFAULT 0 NOT NULL,
    cantidad_minima integer DEFAULT 0 NOT NULL,
    row_version bigint DEFAULT 0 NOT NULL,
    ubicacion_fisica character varying(100),
    fecha_actualizacion timestamp with time zone DEFAULT CURRENT_TIMESTAMP NOT NULL,
    CONSTRAINT chk_cantidad_existente CHECK ((cantidad_existente >= 0)),
    CONSTRAINT chk_cantidad_minima CHECK ((cantidad_minima >= 0)),
    CONSTRAINT chk_cantidad_reservada CHECK (((cantidad_reservada >= 0) AND (cantidad_reservada <= cantidad_existente)))
);


ALTER TABLE inventario.existencias OWNER TO postgres;

CREATE OR REPLACE FUNCTION inventario.incrementar_row_version_existencias()
RETURNS trigger
LANGUAGE plpgsql
AS $$
BEGIN
    NEW.row_version := OLD.row_version + 1;
    RETURN NEW;
END;
$$;

CREATE TRIGGER trg_existencias_row_version
BEFORE UPDATE ON inventario.existencias
FOR EACH ROW
EXECUTE FUNCTION inventario.incrementar_row_version_existencias();

--
-- TOC entry 229 (class 1259 OID 24879)
-- Name: existencias_existencia_id_seq; Type: SEQUENCE; Schema: inventario; Owner: postgres
--

ALTER TABLE inventario.existencias ALTER COLUMN existencia_id ADD GENERATED ALWAYS AS IDENTITY (
    SEQUENCE NAME inventario.existencias_existencia_id_seq
    START WITH 1
    INCREMENT BY 1
    NO MINVALUE
    NO MAXVALUE
    CACHE 1
);


--
-- TOC entry 226 (class 1259 OID 24838)
-- Name: lotes; Type: TABLE; Schema: inventario; Owner: postgres
--

CREATE TABLE inventario.lotes (
    lote_id bigint NOT NULL,
    medicamento_id bigint NOT NULL,
    numero_lote character varying(80) NOT NULL,
    fecha_fabricacion date,
    fecha_caducidad date NOT NULL,
    estado character varying(20) DEFAULT 'ACTIVO'::character varying NOT NULL,
    temperatura_arribo_c numeric(5,2),
    fecha_registro timestamp with time zone DEFAULT CURRENT_TIMESTAMP NOT NULL,
    CONSTRAINT chk_estado_lote CHECK (((estado)::text = ANY ((ARRAY['ACTIVO'::character varying, 'BLOQUEADO'::character varying, 'AGOTADO'::character varying, 'RETIRADO'::character varying])::text[]))),
    CONSTRAINT chk_fechas_lote CHECK (((fecha_fabricacion IS NULL) OR (fecha_fabricacion <= fecha_caducidad)))
);


ALTER TABLE inventario.lotes OWNER TO postgres;

--
-- TOC entry 225 (class 1259 OID 24837)
-- Name: lotes_lote_id_seq; Type: SEQUENCE; Schema: inventario; Owner: postgres
--

ALTER TABLE inventario.lotes ALTER COLUMN lote_id ADD GENERATED ALWAYS AS IDENTITY (
    SEQUENCE NAME inventario.lotes_lote_id_seq
    START WITH 1
    INCREMENT BY 1
    NO MINVALUE
    NO MAXVALUE
    CACHE 1
);


--
-- TOC entry 224 (class 1259 OID 24812)
-- Name: medicamentos; Type: TABLE; Schema: inventario; Owner: postgres
--

CREATE TABLE inventario.medicamentos (
    medicamento_id bigint NOT NULL,
    clave_institucional character varying(14) NOT NULL,
    denominacion_generica character varying(150) NOT NULL,
    concentracion character varying(100) NOT NULL,
    presentacion character varying(100) NOT NULL,
    vias_administracion text[] NOT NULL,
    grupo_terapeutico character varying(100),
    fraccion_controlada character varying(10),
    requiere_red_fria boolean DEFAULT false NOT NULL,
    alto_riesgo boolean DEFAULT false NOT NULL,
    activo boolean DEFAULT true NOT NULL,
    fecha_registro timestamp with time zone DEFAULT CURRENT_TIMESTAMP NOT NULL,
    CONSTRAINT chk_clave_institucional CHECK (((clave_institucional)::text ~ '^[0-9]{12,14}$'::text)),
    CONSTRAINT chk_fraccion_controlada CHECK (((fraccion_controlada IS NULL) OR ((fraccion_controlada)::text = ANY ((ARRAY['I'::character varying, 'II'::character varying, 'III'::character varying])::text[]))))
);


ALTER TABLE inventario.medicamentos OWNER TO postgres;

--
-- TOC entry 223 (class 1259 OID 24811)
-- Name: medicamentos_medicamento_id_seq; Type: SEQUENCE; Schema: inventario; Owner: postgres
--

ALTER TABLE inventario.medicamentos ALTER COLUMN medicamento_id ADD GENERATED ALWAYS AS IDENTITY (
    SEQUENCE NAME inventario.medicamentos_medicamento_id_seq
    START WITH 1
    INCREMENT BY 1
    NO MINVALUE
    NO MAXVALUE
    CACHE 1
);


--
-- TOC entry 232 (class 1259 OID 24912)
-- Name: movimientos_inventario; Type: TABLE; Schema: inventario; Owner: postgres
--

CREATE TABLE inventario.movimientos_inventario (
    movimiento_id bigint NOT NULL,
    lote_id bigint NOT NULL,
    almacen_id bigint NOT NULL,
    tipo_movimiento character varying(20) NOT NULL,
    cantidad integer NOT NULL,
    motivo character varying(200) NOT NULL,
    referencia character varying(100),
    observaciones text,
    fecha_movimiento timestamp with time zone DEFAULT CURRENT_TIMESTAMP NOT NULL,
    CONSTRAINT chk_cantidad_movimiento CHECK ((cantidad > 0)),
    CONSTRAINT chk_tipo_movimiento CHECK (((tipo_movimiento)::text = ANY ((ARRAY['ENTRADA'::character varying, 'SALIDA'::character varying, 'AJUSTE'::character varying, 'DEVOLUCION'::character varying, 'TRANSFERENCIA'::character varying])::text[])))
);


ALTER TABLE inventario.movimientos_inventario OWNER TO postgres;

--
-- TOC entry 231 (class 1259 OID 24911)
-- Name: movimientos_inventario_movimiento_id_seq; Type: SEQUENCE; Schema: inventario; Owner: postgres
--

ALTER TABLE inventario.movimientos_inventario ALTER COLUMN movimiento_id ADD GENERATED ALWAYS AS IDENTITY (
    SEQUENCE NAME inventario.movimientos_inventario_movimiento_id_seq
    START WITH 1
    INCREMENT BY 1
    NO MINVALUE
    NO MAXVALUE
    CACHE 1
);


--
-- TOC entry 282 (class 1259 OID 25600)
-- Name: solicitudes_resurtido; Type: TABLE; Schema: inventario; Owner: postgres
--

CREATE TABLE inventario.solicitudes_resurtido (
    solicitud_id bigint NOT NULL,
    medicamento_id bigint NOT NULL,
    cantidad integer NOT NULL,
    prioridad character varying(20) DEFAULT 'NORMAL'::character varying NOT NULL,
    motivo character varying(250) NOT NULL,
    estado character varying(25) DEFAULT 'PENDIENTE'::character varying NOT NULL,
    fecha_solicitud timestamp with time zone DEFAULT CURRENT_TIMESTAMP NOT NULL,
    fecha_atencion timestamp with time zone,
    usuario_solicitante character varying(100),
    observaciones text,
    CONSTRAINT chk_resurtido_cantidad CHECK ((cantidad > 0)),
    CONSTRAINT chk_resurtido_estado CHECK (((estado)::text = ANY ((ARRAY['PENDIENTE'::character varying, 'EN_PROCESO'::character varying, 'ATENDIDA'::character varying, 'RECHAZADA'::character varying, 'CANCELADA'::character varying])::text[]))),
    CONSTRAINT chk_resurtido_prioridad CHECK (((prioridad)::text = ANY ((ARRAY['BAJA'::character varying, 'NORMAL'::character varying, 'ALTA'::character varying, 'URGENTE'::character varying])::text[])))
);


ALTER TABLE inventario.solicitudes_resurtido OWNER TO postgres;

--
-- TOC entry 281 (class 1259 OID 25599)
-- Name: solicitudes_resurtido_solicitud_id_seq; Type: SEQUENCE; Schema: inventario; Owner: postgres
--

ALTER TABLE inventario.solicitudes_resurtido ALTER COLUMN solicitud_id ADD GENERATED ALWAYS AS IDENTITY (
    SEQUENCE NAME inventario.solicitudes_resurtido_solicitud_id_seq
    START WITH 1
    INCREMENT BY 1
    NO MINVALUE
    NO MAXVALUE
    CACHE 1
);


--
-- TOC entry 264 (class 1259 OID 25341)
-- Name: alertas_lasa; Type: TABLE; Schema: validacion_clinica; Owner: postgres
--

CREATE TABLE validacion_clinica.alertas_lasa (
    alerta_lasa_id bigint NOT NULL,
    medicamento_id bigint NOT NULL,
    medicamento_similar_id bigint NOT NULL,
    tipo_similitud character varying(30) NOT NULL,
    descripcion text NOT NULL,
    medida_prevencion text,
    activa boolean DEFAULT true NOT NULL,
    fecha_registro timestamp with time zone DEFAULT CURRENT_TIMESTAMP NOT NULL,
    CONSTRAINT chk_lasa_medicamentos_diferentes CHECK ((medicamento_id <> medicamento_similar_id)),
    CONSTRAINT chk_tipo_similitud CHECK (((tipo_similitud)::text = ANY ((ARRAY['NOMBRE'::character varying, 'APARIENCIA'::character varying, 'FONETICA'::character varying, 'MIXTA'::character varying])::text[])))
);


ALTER TABLE validacion_clinica.alertas_lasa OWNER TO postgres;

--
-- TOC entry 263 (class 1259 OID 25340)
-- Name: alertas_lasa_alerta_lasa_id_seq; Type: SEQUENCE; Schema: validacion_clinica; Owner: postgres
--

ALTER TABLE validacion_clinica.alertas_lasa ALTER COLUMN alerta_lasa_id ADD GENERATED ALWAYS AS IDENTITY (
    SEQUENCE NAME validacion_clinica.alertas_lasa_alerta_lasa_id_seq
    START WITH 1
    INCREMENT BY 1
    NO MINVALUE
    NO MAXVALUE
    CACHE 1
);


--
-- TOC entry 266 (class 1259 OID 25370)
-- Name: alternativas_terapeuticas; Type: TABLE; Schema: validacion_clinica; Owner: postgres
--

CREATE TABLE validacion_clinica.alternativas_terapeuticas (
    alternativa_id bigint NOT NULL,
    medicamento_origen_id bigint NOT NULL,
    medicamento_alternativo_id bigint NOT NULL,
    justificacion text NOT NULL,
    requiere_autorizacion_medica boolean DEFAULT true NOT NULL,
    activa boolean DEFAULT true NOT NULL,
    fecha_registro timestamp with time zone DEFAULT CURRENT_TIMESTAMP NOT NULL,
    CONSTRAINT chk_alternativas_diferentes CHECK ((medicamento_origen_id <> medicamento_alternativo_id))
);


ALTER TABLE validacion_clinica.alternativas_terapeuticas OWNER TO postgres;

--
-- TOC entry 265 (class 1259 OID 25369)
-- Name: alternativas_terapeuticas_alternativa_id_seq; Type: SEQUENCE; Schema: validacion_clinica; Owner: postgres
--

ALTER TABLE validacion_clinica.alternativas_terapeuticas ALTER COLUMN alternativa_id ADD GENERATED ALWAYS AS IDENTITY (
    SEQUENCE NAME validacion_clinica.alternativas_terapeuticas_alternativa_id_seq
    START WITH 1
    INCREMENT BY 1
    NO MINVALUE
    NO MAXVALUE
    CACHE 1
);


--
-- TOC entry 262 (class 1259 OID 25310)
-- Name: evaluaciones_clinicas; Type: TABLE; Schema: validacion_clinica; Owner: postgres
--

CREATE TABLE validacion_clinica.evaluaciones_clinicas (
    evaluacion_id bigint NOT NULL,
    receta_id bigint NOT NULL,
    paciente_referencia character varying(100) NOT NULL,
    resultado character varying(25) DEFAULT 'PENDIENTE'::character varying NOT NULL,
    interacciones_detectadas boolean DEFAULT false NOT NULL,
    duplicidades_detectadas boolean DEFAULT false NOT NULL,
    alertas_lasa_detectadas boolean DEFAULT false NOT NULL,
    dosis_validada boolean DEFAULT false NOT NULL,
    via_validada boolean DEFAULT false NOT NULL,
    observaciones text,
    evaluado_por character varying(100),
    fecha_evaluacion timestamp with time zone DEFAULT CURRENT_TIMESTAMP NOT NULL,
    CONSTRAINT chk_resultado_evaluacion CHECK (((resultado)::text = ANY ((ARRAY['PENDIENTE'::character varying, 'APROBADA'::character varying, 'REQUIERE_REVISION'::character varying, 'RECHAZADA'::character varying])::text[])))
);


ALTER TABLE validacion_clinica.evaluaciones_clinicas OWNER TO postgres;

--
-- TOC entry 261 (class 1259 OID 25309)
-- Name: evaluaciones_clinicas_evaluacion_id_seq; Type: SEQUENCE; Schema: validacion_clinica; Owner: postgres
--

ALTER TABLE validacion_clinica.evaluaciones_clinicas ALTER COLUMN evaluacion_id ADD GENERATED ALWAYS AS IDENTITY (
    SEQUENCE NAME validacion_clinica.evaluaciones_clinicas_evaluacion_id_seq
    START WITH 1
    INCREMENT BY 1
    NO MINVALUE
    NO MAXVALUE
    CACHE 1
);


--
-- TOC entry 268 (class 1259 OID 25399)
-- Name: reacciones_adversas; Type: TABLE; Schema: validacion_clinica; Owner: postgres
--

CREATE TABLE validacion_clinica.reacciones_adversas (
    reaccion_id bigint NOT NULL,
    paciente_referencia character varying(100) NOT NULL,
    medicamento_id bigint NOT NULL,
    lote_id bigint,
    receta_id bigint,
    descripcion_reaccion text NOT NULL,
    gravedad character varying(20) NOT NULL,
    causalidad character varying(30),
    desenlace character varying(50),
    estado character varying(20) DEFAULT 'SOSPECHA'::character varying NOT NULL,
    reportado_por character varying(100),
    confirmado_por character varying(100),
    fecha_reporte timestamp with time zone DEFAULT CURRENT_TIMESTAMP NOT NULL,
    fecha_confirmacion timestamp with time zone,
    observaciones text,
    CONSTRAINT chk_estado_reaccion CHECK (((estado)::text = ANY ((ARRAY['SOSPECHA'::character varying, 'EN_REVISION'::character varying, 'CONFIRMADA'::character varying, 'DESCARTADA'::character varying])::text[]))),
    CONSTRAINT chk_gravedad_reaccion CHECK (((gravedad)::text = ANY ((ARRAY['LEVE'::character varying, 'MODERADA'::character varying, 'GRAVE'::character varying, 'SERIA'::character varying])::text[])))
);


ALTER TABLE validacion_clinica.reacciones_adversas OWNER TO postgres;

--
-- TOC entry 267 (class 1259 OID 25398)
-- Name: reacciones_adversas_reaccion_id_seq; Type: SEQUENCE; Schema: validacion_clinica; Owner: postgres
--

ALTER TABLE validacion_clinica.reacciones_adversas ALTER COLUMN reaccion_id ADD GENERATED ALWAYS AS IDENTITY (
    SEQUENCE NAME validacion_clinica.reacciones_adversas_reaccion_id_seq
    START WITH 1
    INCREMENT BY 1
    NO MINVALUE
    NO MAXVALUE
    CACHE 1
);


--
-- TOC entry 260 (class 1259 OID 25287)
-- Name: reglas_dosis_maximas; Type: TABLE; Schema: validacion_clinica; Owner: postgres
--

CREATE TABLE validacion_clinica.reglas_dosis_maximas (
    regla_dosis_id bigint NOT NULL,
    medicamento_id bigint NOT NULL,
    grupo_etario character varying(50) NOT NULL,
    dosis_maxima numeric(12,4) NOT NULL,
    unidad_medida character varying(30) NOT NULL,
    periodo_referencia character varying(50),
    observaciones text,
    activa boolean DEFAULT true NOT NULL,
    fecha_registro timestamp with time zone DEFAULT CURRENT_TIMESTAMP NOT NULL,
    CONSTRAINT chk_dosis_maxima CHECK ((dosis_maxima > (0)::numeric))
);


ALTER TABLE validacion_clinica.reglas_dosis_maximas OWNER TO postgres;

--
-- TOC entry 259 (class 1259 OID 25286)
-- Name: reglas_dosis_maximas_regla_dosis_id_seq; Type: SEQUENCE; Schema: validacion_clinica; Owner: postgres
--

ALTER TABLE validacion_clinica.reglas_dosis_maximas ALTER COLUMN regla_dosis_id ADD GENERATED ALWAYS AS IDENTITY (
    SEQUENCE NAME validacion_clinica.reglas_dosis_maximas_regla_dosis_id_seq
    START WITH 1
    INCREMENT BY 1
    NO MINVALUE
    NO MAXVALUE
    CACHE 1
);


--
-- TOC entry 258 (class 1259 OID 25258)
-- Name: reglas_interacciones; Type: TABLE; Schema: validacion_clinica; Owner: postgres
--

CREATE TABLE validacion_clinica.reglas_interacciones (
    regla_interaccion_id bigint NOT NULL,
    medicamento_id bigint NOT NULL,
    medicamento_interactuante_id bigint NOT NULL,
    nivel_severidad character varying(20) NOT NULL,
    descripcion text NOT NULL,
    recomendacion text,
    activa boolean DEFAULT true NOT NULL,
    fecha_registro timestamp with time zone DEFAULT CURRENT_TIMESTAMP NOT NULL,
    CONSTRAINT chk_medicamentos_diferentes CHECK ((medicamento_id <> medicamento_interactuante_id)),
    CONSTRAINT chk_severidad_interaccion CHECK (((nivel_severidad)::text = ANY ((ARRAY['LEVE'::character varying, 'MODERADA'::character varying, 'GRAVE'::character varying, 'CONTRAINDICADA'::character varying])::text[])))
);


ALTER TABLE validacion_clinica.reglas_interacciones OWNER TO postgres;

--
-- TOC entry 257 (class 1259 OID 25257)
-- Name: reglas_interacciones_regla_interaccion_id_seq; Type: SEQUENCE; Schema: validacion_clinica; Owner: postgres
--

ALTER TABLE validacion_clinica.reglas_interacciones ALTER COLUMN regla_interaccion_id ADD GENERATED ALWAYS AS IDENTITY (
    SEQUENCE NAME validacion_clinica.reglas_interacciones_regla_interaccion_id_seq
    START WITH 1
    INCREMENT BY 1
    NO MINVALUE
    NO MAXVALUE
    CACHE 1
);


--
-- TOC entry 5213 (class 2606 OID 25536)
-- Name: auditorias_controlados auditorias_controlados_pkey; Type: CONSTRAINT; Schema: controlados; Owner: postgres
--

ALTER TABLE ONLY controlados.auditorias_controlados
    ADD CONSTRAINT auditorias_controlados_pkey PRIMARY KEY (auditoria_id);


--
-- TOC entry 5203 (class 2606 OID 25452)
-- Name: custodias custodias_pkey; Type: CONSTRAINT; Schema: controlados; Owner: postgres
--

ALTER TABLE ONLY controlados.custodias
    ADD CONSTRAINT custodias_pkey PRIMARY KEY (custodia_id);


--
-- TOC entry 5216 (class 2606 OID 25558)
-- Name: detalles_auditoria detalles_auditoria_pkey; Type: CONSTRAINT; Schema: controlados; Owner: postgres
--

ALTER TABLE ONLY controlados.detalles_auditoria
    ADD CONSTRAINT detalles_auditoria_pkey PRIMARY KEY (detalle_auditoria_id);


--
-- TOC entry 5208 (class 2606 OID 25478)
-- Name: libro_control libro_control_pkey; Type: CONSTRAINT; Schema: controlados; Owner: postgres
--

ALTER TABLE ONLY controlados.libro_control
    ADD CONSTRAINT libro_control_pkey PRIMARY KEY (registro_id);


--
-- TOC entry 5211 (class 2606 OID 25509)
-- Name: movimientos_controlados movimientos_controlados_pkey; Type: CONSTRAINT; Schema: controlados; Owner: postgres
--

ALTER TABLE ONLY controlados.movimientos_controlados
    ADD CONSTRAINT movimientos_controlados_pkey PRIMARY KEY (movimiento_controlado_id);


--
-- TOC entry 5174 (class 2606 OID 25111)
-- Name: canjes_vales canjes_vales_pkey; Type: CONSTRAINT; Schema: dispensacion; Owner: postgres
--

ALTER TABLE ONLY dispensacion.canjes_vales
    ADD CONSTRAINT canjes_vales_pkey PRIMARY KEY (canje_id);


--
-- TOC entry 5178 (class 2606 OID 25164)
-- Name: despachos despachos_pkey; Type: CONSTRAINT; Schema: dispensacion; Owner: postgres
--

ALTER TABLE ONLY dispensacion.despachos
    ADD CONSTRAINT despachos_pkey PRIMARY KEY (despacho_id);


--
-- TOC entry 5181 (class 2606 OID 25179)
-- Name: detalles_despacho detalles_despacho_pkey; Type: CONSTRAINT; Schema: dispensacion; Owner: postgres
--

ALTER TABLE ONLY dispensacion.detalles_despacho
    ADD CONSTRAINT detalles_despacho_pkey PRIMARY KEY (detalle_despacho_id);


--
-- TOC entry 5185 (class 2606 OID 25236)
-- Name: detalles_devolucion detalles_devolucion_pkey; Type: CONSTRAINT; Schema: dispensacion; Owner: postgres
--

ALTER TABLE ONLY dispensacion.detalles_devolucion
    ADD CONSTRAINT detalles_devolucion_pkey PRIMARY KEY (detalle_devolucion_id);


--
-- TOC entry 5165 (class 2606 OID 25049)
-- Name: detalles_dispensacion detalles_dispensacion_pkey; Type: CONSTRAINT; Schema: dispensacion; Owner: postgres
--

ALTER TABLE ONLY dispensacion.detalles_dispensacion
    ADD CONSTRAINT detalles_dispensacion_pkey PRIMARY KEY (detalle_dispensacion_id);


--
-- TOC entry 5159 (class 2606 OID 25004)
-- Name: detalles_receta detalles_receta_pkey; Type: CONSTRAINT; Schema: dispensacion; Owner: postgres
--

ALTER TABLE ONLY dispensacion.detalles_receta
    ADD CONSTRAINT detalles_receta_pkey PRIMARY KEY (detalle_receta_id);


--
-- TOC entry 5183 (class 2606 OID 25214)
-- Name: devoluciones devoluciones_pkey; Type: CONSTRAINT; Schema: dispensacion; Owner: postgres
--

ALTER TABLE ONLY dispensacion.devoluciones
    ADD CONSTRAINT devoluciones_pkey PRIMARY KEY (devolucion_id);


--
-- TOC entry 5162 (class 2606 OID 25029)
-- Name: dispensaciones dispensaciones_pkey; Type: CONSTRAINT; Schema: dispensacion; Owner: postgres
--

ALTER TABLE ONLY dispensacion.dispensaciones
    ADD CONSTRAINT dispensaciones_pkey PRIMARY KEY (dispensacion_id);


--
-- TOC entry 5155 (class 2606 OID 24985)
-- Name: recetas recetas_folio_key; Type: CONSTRAINT; Schema: dispensacion; Owner: postgres
--

ALTER TABLE ONLY dispensacion.recetas
    ADD CONSTRAINT recetas_folio_key UNIQUE (folio);


--
-- TOC entry 5157 (class 2606 OID 24983)
-- Name: recetas recetas_pkey; Type: CONSTRAINT; Schema: dispensacion; Owner: postgres
--

ALTER TABLE ONLY dispensacion.recetas
    ADD CONSTRAINT recetas_pkey PRIMARY KEY (receta_id);


--
-- TOC entry 5176 (class 2606 OID 25142)
-- Name: solicitudes_urgentes solicitudes_urgentes_pkey; Type: CONSTRAINT; Schema: dispensacion; Owner: postgres
--

ALTER TABLE ONLY dispensacion.solicitudes_urgentes
    ADD CONSTRAINT solicitudes_urgentes_pkey PRIMARY KEY (solicitud_urgente_id);


--
-- TOC entry 5168 (class 2606 OID 25093)
-- Name: vales vales_codigo_barras_key; Type: CONSTRAINT; Schema: dispensacion; Owner: postgres
--

ALTER TABLE ONLY dispensacion.vales
    ADD CONSTRAINT vales_codigo_barras_key UNIQUE (codigo_barras);


--
-- TOC entry 5170 (class 2606 OID 25091)
-- Name: vales vales_folio_key; Type: CONSTRAINT; Schema: dispensacion; Owner: postgres
--

ALTER TABLE ONLY dispensacion.vales
    ADD CONSTRAINT vales_folio_key UNIQUE (folio);


--
-- TOC entry 5172 (class 2606 OID 25089)
-- Name: vales vales_pkey; Type: CONSTRAINT; Schema: dispensacion; Owner: postgres
--

ALTER TABLE ONLY dispensacion.vales
    ADD CONSTRAINT vales_pkey PRIMARY KEY (vale_id);


--
-- TOC entry 5151 (class 2606 OID 24954)
-- Name: validaciones_derecho validaciones_derecho_pkey; Type: CONSTRAINT; Schema: dispensacion; Owner: postgres
--

ALTER TABLE ONLY dispensacion.validaciones_derecho
    ADD CONSTRAINT validaciones_derecho_pkey PRIMARY KEY (validacion_id);


--
-- TOC entry 5139 (class 2606 OID 24876)
-- Name: almacenes almacenes_pkey; Type: CONSTRAINT; Schema: inventario; Owner: postgres
--

ALTER TABLE ONLY inventario.almacenes
    ADD CONSTRAINT almacenes_pkey PRIMARY KEY (almacen_id);


--
-- TOC entry 5225 (class 2606 OID 25640)
-- Name: bitacora_intermodular bitacora_intermodular_pkey; Type: CONSTRAINT; Schema: inventario; Owner: postgres
--

ALTER TABLE ONLY inventario.bitacora_intermodular
    ADD CONSTRAINT bitacora_intermodular_pkey PRIMARY KEY (bitacora_id);


--
-- TOC entry 5218 (class 2606 OID 25593)
-- Name: condiciones_almacenamiento condiciones_almacenamiento_pkey; Type: CONSTRAINT; Schema: inventario; Owner: postgres
--

ALTER TABLE ONLY inventario.condiciones_almacenamiento
    ADD CONSTRAINT condiciones_almacenamiento_pkey PRIMARY KEY (lectura_id);


--
-- TOC entry 5143 (class 2606 OID 24898)
-- Name: existencias existencias_pkey; Type: CONSTRAINT; Schema: inventario; Owner: postgres
--

ALTER TABLE ONLY inventario.existencias
    ADD CONSTRAINT existencias_pkey PRIMARY KEY (existencia_id);


--
-- TOC entry 5135 (class 2606 OID 24852)
-- Name: lotes lotes_pkey; Type: CONSTRAINT; Schema: inventario; Owner: postgres
--

ALTER TABLE ONLY inventario.lotes
    ADD CONSTRAINT lotes_pkey PRIMARY KEY (lote_id);


--
-- TOC entry 5130 (class 2606 OID 24836)
-- Name: medicamentos medicamentos_clave_institucional_key; Type: CONSTRAINT; Schema: inventario; Owner: postgres
--

ALTER TABLE ONLY inventario.medicamentos
    ADD CONSTRAINT medicamentos_clave_institucional_key UNIQUE (clave_institucional);


--
-- TOC entry 5132 (class 2606 OID 24834)
-- Name: medicamentos medicamentos_pkey; Type: CONSTRAINT; Schema: inventario; Owner: postgres
--

ALTER TABLE ONLY inventario.medicamentos
    ADD CONSTRAINT medicamentos_pkey PRIMARY KEY (medicamento_id);


--
-- TOC entry 5149 (class 2606 OID 24928)
-- Name: movimientos_inventario movimientos_inventario_pkey; Type: CONSTRAINT; Schema: inventario; Owner: postgres
--

ALTER TABLE ONLY inventario.movimientos_inventario
    ADD CONSTRAINT movimientos_inventario_pkey PRIMARY KEY (movimiento_id);


--
-- TOC entry 5223 (class 2606 OID 25619)
-- Name: solicitudes_resurtido solicitudes_resurtido_pkey; Type: CONSTRAINT; Schema: inventario; Owner: postgres
--

ALTER TABLE ONLY inventario.solicitudes_resurtido
    ADD CONSTRAINT solicitudes_resurtido_pkey PRIMARY KEY (solicitud_id);


--
-- TOC entry 5141 (class 2606 OID 24878)
-- Name: almacenes uq_almacen_nombre_ubicacion; Type: CONSTRAINT; Schema: inventario; Owner: postgres
--

ALTER TABLE ONLY inventario.almacenes
    ADD CONSTRAINT uq_almacen_nombre_ubicacion UNIQUE (nombre, ubicacion);


--
-- TOC entry 5146 (class 2606 OID 24900)
-- Name: existencias uq_existencia_lote_almacen; Type: CONSTRAINT; Schema: inventario; Owner: postgres
--

ALTER TABLE ONLY inventario.existencias
    ADD CONSTRAINT uq_existencia_lote_almacen UNIQUE (lote_id, almacen_id);


--
-- TOC entry 5137 (class 2606 OID 24854)
-- Name: lotes uq_lote_medicamento; Type: CONSTRAINT; Schema: inventario; Owner: postgres
--

ALTER TABLE ONLY inventario.lotes
    ADD CONSTRAINT uq_lote_medicamento UNIQUE (medicamento_id, numero_lote);


--
-- TOC entry 5196 (class 2606 OID 25358)
-- Name: alertas_lasa alertas_lasa_pkey; Type: CONSTRAINT; Schema: validacion_clinica; Owner: postgres
--

ALTER TABLE ONLY validacion_clinica.alertas_lasa
    ADD CONSTRAINT alertas_lasa_pkey PRIMARY KEY (alerta_lasa_id);


--
-- TOC entry 5198 (class 2606 OID 25387)
-- Name: alternativas_terapeuticas alternativas_terapeuticas_pkey; Type: CONSTRAINT; Schema: validacion_clinica; Owner: postgres
--

ALTER TABLE ONLY validacion_clinica.alternativas_terapeuticas
    ADD CONSTRAINT alternativas_terapeuticas_pkey PRIMARY KEY (alternativa_id);


--
-- TOC entry 5193 (class 2606 OID 25334)
-- Name: evaluaciones_clinicas evaluaciones_clinicas_pkey; Type: CONSTRAINT; Schema: validacion_clinica; Owner: postgres
--

ALTER TABLE ONLY validacion_clinica.evaluaciones_clinicas
    ADD CONSTRAINT evaluaciones_clinicas_pkey PRIMARY KEY (evaluacion_id);


--
-- TOC entry 5201 (class 2606 OID 25416)
-- Name: reacciones_adversas reacciones_adversas_pkey; Type: CONSTRAINT; Schema: validacion_clinica; Owner: postgres
--

ALTER TABLE ONLY validacion_clinica.reacciones_adversas
    ADD CONSTRAINT reacciones_adversas_pkey PRIMARY KEY (reaccion_id);


--
-- TOC entry 5191 (class 2606 OID 25303)
-- Name: reglas_dosis_maximas reglas_dosis_maximas_pkey; Type: CONSTRAINT; Schema: validacion_clinica; Owner: postgres
--

ALTER TABLE ONLY validacion_clinica.reglas_dosis_maximas
    ADD CONSTRAINT reglas_dosis_maximas_pkey PRIMARY KEY (regla_dosis_id);


--
-- TOC entry 5188 (class 2606 OID 25275)
-- Name: reglas_interacciones reglas_interacciones_pkey; Type: CONSTRAINT; Schema: validacion_clinica; Owner: postgres
--

ALTER TABLE ONLY validacion_clinica.reglas_interacciones
    ADD CONSTRAINT reglas_interacciones_pkey PRIMARY KEY (regla_interaccion_id);


--
-- TOC entry 5214 (class 1259 OID 25578)
-- Name: idx_auditorias_controlados_fecha; Type: INDEX; Schema: controlados; Owner: postgres
--

CREATE INDEX idx_auditorias_controlados_fecha ON controlados.auditorias_controlados USING btree (fecha_auditoria);


--
-- TOC entry 5204 (class 1259 OID 25574)
-- Name: idx_custodias_almacen; Type: INDEX; Schema: controlados; Owner: postgres
--

CREATE INDEX idx_custodias_almacen ON controlados.custodias USING btree (almacen_id);


--
-- TOC entry 5205 (class 1259 OID 25576)
-- Name: idx_libro_control_fecha; Type: INDEX; Schema: controlados; Owner: postgres
--

CREATE INDEX idx_libro_control_fecha ON controlados.libro_control USING btree (fecha_registro);


--
-- TOC entry 5206 (class 1259 OID 25575)
-- Name: idx_libro_control_medicamento; Type: INDEX; Schema: controlados; Owner: postgres
--

CREATE INDEX idx_libro_control_medicamento ON controlados.libro_control USING btree (medicamento_id);


--
-- TOC entry 5209 (class 1259 OID 25577)
-- Name: idx_movimientos_controlados_fecha; Type: INDEX; Schema: controlados; Owner: postgres
--

CREATE INDEX idx_movimientos_controlados_fecha ON controlados.movimientos_controlados USING btree (fecha_movimiento);


--
-- TOC entry 5179 (class 1259 OID 25255)
-- Name: idx_despachos_estado; Type: INDEX; Schema: dispensacion; Owner: postgres
--

CREATE INDEX idx_despachos_estado ON dispensacion.despachos USING btree (estado);


--
-- TOC entry 5160 (class 1259 OID 25252)
-- Name: idx_detalles_receta; Type: INDEX; Schema: dispensacion; Owner: postgres
--

CREATE INDEX idx_detalles_receta ON dispensacion.detalles_receta USING btree (receta_id);


--
-- TOC entry 5163 (class 1259 OID 25253)
-- Name: idx_dispensaciones_receta; Type: INDEX; Schema: dispensacion; Owner: postgres
--

CREATE INDEX idx_dispensaciones_receta ON dispensacion.dispensaciones USING btree (receta_id);


--
-- TOC entry 5152 (class 1259 OID 25251)
-- Name: idx_recetas_estado; Type: INDEX; Schema: dispensacion; Owner: postgres
--

CREATE INDEX idx_recetas_estado ON dispensacion.recetas USING btree (estado);


--
-- TOC entry 5153 (class 1259 OID 25250)
-- Name: idx_recetas_paciente; Type: INDEX; Schema: dispensacion; Owner: postgres
--

CREATE INDEX idx_recetas_paciente ON dispensacion.recetas USING btree (paciente_referencia);


--
-- TOC entry 5166 (class 1259 OID 25254)
-- Name: idx_vales_estado; Type: INDEX; Schema: dispensacion; Owner: postgres
--

CREATE INDEX idx_vales_estado ON dispensacion.vales USING btree (estado);


--
-- TOC entry 5226 (class 1259 OID 25644)
-- Name: idx_bitacora_fecha; Type: INDEX; Schema: inventario; Owner: postgres
--

CREATE INDEX idx_bitacora_fecha ON inventario.bitacora_intermodular USING btree (fecha DESC);


--
-- TOC entry 5219 (class 1259 OID 25641)
-- Name: idx_condiciones_almacen_fecha; Type: INDEX; Schema: inventario; Owner: postgres
--

CREATE INDEX idx_condiciones_almacen_fecha ON inventario.condiciones_almacenamiento USING btree (almacen_id, fecha_hora DESC);


--
-- TOC entry 5144 (class 1259 OID 25248)
-- Name: idx_existencias_almacen; Type: INDEX; Schema: inventario; Owner: postgres
--

CREATE INDEX idx_existencias_almacen ON inventario.existencias USING btree (almacen_id);


--
-- TOC entry 5133 (class 1259 OID 25247)
-- Name: idx_lotes_medicamento; Type: INDEX; Schema: inventario; Owner: postgres
--

CREATE INDEX idx_lotes_medicamento ON inventario.lotes USING btree (medicamento_id);


--
-- TOC entry 5147 (class 1259 OID 25249)
-- Name: idx_movimientos_fecha; Type: INDEX; Schema: inventario; Owner: postgres
--

CREATE INDEX idx_movimientos_fecha ON inventario.movimientos_inventario USING btree (fecha_movimiento);


--
-- TOC entry 5220 (class 1259 OID 25642)
-- Name: idx_resurtidos_estado; Type: INDEX; Schema: inventario; Owner: postgres
--

CREATE INDEX idx_resurtidos_estado ON inventario.solicitudes_resurtido USING btree (estado);


--
-- TOC entry 5221 (class 1259 OID 25643)
-- Name: idx_resurtidos_medicamento; Type: INDEX; Schema: inventario; Owner: postgres
--

CREATE INDEX idx_resurtidos_medicamento ON inventario.solicitudes_resurtido USING btree (medicamento_id);


--
-- TOC entry 5194 (class 1259 OID 25434)
-- Name: idx_evaluaciones_receta; Type: INDEX; Schema: validacion_clinica; Owner: postgres
--

CREATE INDEX idx_evaluaciones_receta ON validacion_clinica.evaluaciones_clinicas USING btree (receta_id);


--
-- TOC entry 5186 (class 1259 OID 25432)
-- Name: idx_interacciones_medicamento; Type: INDEX; Schema: validacion_clinica; Owner: postgres
--

CREATE INDEX idx_interacciones_medicamento ON validacion_clinica.reglas_interacciones USING btree (medicamento_id);


--
-- TOC entry 5199 (class 1259 OID 25435)
-- Name: idx_reacciones_estado; Type: INDEX; Schema: validacion_clinica; Owner: postgres
--

CREATE INDEX idx_reacciones_estado ON validacion_clinica.reacciones_adversas USING btree (estado);


--
-- TOC entry 5189 (class 1259 OID 25433)
-- Name: idx_reglas_dosis_medicamento; Type: INDEX; Schema: validacion_clinica; Owner: postgres
--

CREATE INDEX idx_reglas_dosis_medicamento ON validacion_clinica.reglas_dosis_maximas USING btree (medicamento_id);


--
-- TOC entry 5267 (class 2606 OID 25537)
-- Name: auditorias_controlados fk_auditoria_almacen; Type: FK CONSTRAINT; Schema: controlados; Owner: postgres
--

ALTER TABLE ONLY controlados.auditorias_controlados
    ADD CONSTRAINT fk_auditoria_almacen FOREIGN KEY (almacen_id) REFERENCES inventario.almacenes(almacen_id);


--
-- TOC entry 5261 (class 2606 OID 25453)
-- Name: custodias fk_custodia_almacen; Type: FK CONSTRAINT; Schema: controlados; Owner: postgres
--

ALTER TABLE ONLY controlados.custodias
    ADD CONSTRAINT fk_custodia_almacen FOREIGN KEY (almacen_id) REFERENCES inventario.almacenes(almacen_id);


--
-- TOC entry 5268 (class 2606 OID 25559)
-- Name: detalles_auditoria fk_detalle_auditoria; Type: FK CONSTRAINT; Schema: controlados; Owner: postgres
--

ALTER TABLE ONLY controlados.detalles_auditoria
    ADD CONSTRAINT fk_detalle_auditoria FOREIGN KEY (auditoria_id) REFERENCES controlados.auditorias_controlados(auditoria_id);


--
-- TOC entry 5269 (class 2606 OID 25569)
-- Name: detalles_auditoria fk_detalle_auditoria_lote; Type: FK CONSTRAINT; Schema: controlados; Owner: postgres
--

ALTER TABLE ONLY controlados.detalles_auditoria
    ADD CONSTRAINT fk_detalle_auditoria_lote FOREIGN KEY (lote_id) REFERENCES inventario.lotes(lote_id);


--
-- TOC entry 5270 (class 2606 OID 25564)
-- Name: detalles_auditoria fk_detalle_auditoria_medicamento; Type: FK CONSTRAINT; Schema: controlados; Owner: postgres
--

ALTER TABLE ONLY controlados.detalles_auditoria
    ADD CONSTRAINT fk_detalle_auditoria_medicamento FOREIGN KEY (medicamento_id) REFERENCES inventario.medicamentos(medicamento_id);


--
-- TOC entry 5262 (class 2606 OID 25489)
-- Name: libro_control fk_libro_almacen; Type: FK CONSTRAINT; Schema: controlados; Owner: postgres
--

ALTER TABLE ONLY controlados.libro_control
    ADD CONSTRAINT fk_libro_almacen FOREIGN KEY (almacen_id) REFERENCES inventario.almacenes(almacen_id);


--
-- TOC entry 5263 (class 2606 OID 25484)
-- Name: libro_control fk_libro_lote; Type: FK CONSTRAINT; Schema: controlados; Owner: postgres
--

ALTER TABLE ONLY controlados.libro_control
    ADD CONSTRAINT fk_libro_lote FOREIGN KEY (lote_id) REFERENCES inventario.lotes(lote_id);


--
-- TOC entry 5264 (class 2606 OID 25479)
-- Name: libro_control fk_libro_medicamento; Type: FK CONSTRAINT; Schema: controlados; Owner: postgres
--

ALTER TABLE ONLY controlados.libro_control
    ADD CONSTRAINT fk_libro_medicamento FOREIGN KEY (medicamento_id) REFERENCES inventario.medicamentos(medicamento_id);


--
-- TOC entry 5265 (class 2606 OID 25515)
-- Name: movimientos_controlados fk_movimiento_custodia; Type: FK CONSTRAINT; Schema: controlados; Owner: postgres
--

ALTER TABLE ONLY controlados.movimientos_controlados
    ADD CONSTRAINT fk_movimiento_custodia FOREIGN KEY (custodia_id) REFERENCES controlados.custodias(custodia_id);


--
-- TOC entry 5266 (class 2606 OID 25510)
-- Name: movimientos_controlados fk_movimiento_libro; Type: FK CONSTRAINT; Schema: controlados; Owner: postgres
--

ALTER TABLE ONLY controlados.movimientos_controlados
    ADD CONSTRAINT fk_movimiento_libro FOREIGN KEY (registro_id) REFERENCES controlados.libro_control(registro_id);


--
-- TOC entry 5240 (class 2606 OID 25117)
-- Name: canjes_vales fk_canje_dispensacion; Type: FK CONSTRAINT; Schema: dispensacion; Owner: postgres
--

ALTER TABLE ONLY dispensacion.canjes_vales
    ADD CONSTRAINT fk_canje_dispensacion FOREIGN KEY (dispensacion_id) REFERENCES dispensacion.dispensaciones(dispensacion_id);


--
-- TOC entry 5241 (class 2606 OID 25112)
-- Name: canjes_vales fk_canje_vale; Type: FK CONSTRAINT; Schema: dispensacion; Owner: postgres
--

ALTER TABLE ONLY dispensacion.canjes_vales
    ADD CONSTRAINT fk_canje_vale FOREIGN KEY (vale_id) REFERENCES dispensacion.vales(vale_id);


--
-- TOC entry 5243 (class 2606 OID 25195)
-- Name: detalles_despacho fk_despacho_almacen; Type: FK CONSTRAINT; Schema: dispensacion; Owner: postgres
--

ALTER TABLE ONLY dispensacion.detalles_despacho
    ADD CONSTRAINT fk_despacho_almacen FOREIGN KEY (almacen_id) REFERENCES inventario.almacenes(almacen_id);


--
-- TOC entry 5244 (class 2606 OID 25190)
-- Name: detalles_despacho fk_despacho_lote; Type: FK CONSTRAINT; Schema: dispensacion; Owner: postgres
--

ALTER TABLE ONLY dispensacion.detalles_despacho
    ADD CONSTRAINT fk_despacho_lote FOREIGN KEY (lote_id) REFERENCES inventario.lotes(lote_id);


--
-- TOC entry 5245 (class 2606 OID 25185)
-- Name: detalles_despacho fk_despacho_medicamento; Type: FK CONSTRAINT; Schema: dispensacion; Owner: postgres
--

ALTER TABLE ONLY dispensacion.detalles_despacho
    ADD CONSTRAINT fk_despacho_medicamento FOREIGN KEY (medicamento_id) REFERENCES inventario.medicamentos(medicamento_id);


--
-- TOC entry 5246 (class 2606 OID 25180)
-- Name: detalles_despacho fk_detalle_despacho; Type: FK CONSTRAINT; Schema: dispensacion; Owner: postgres
--

ALTER TABLE ONLY dispensacion.detalles_despacho
    ADD CONSTRAINT fk_detalle_despacho FOREIGN KEY (despacho_id) REFERENCES dispensacion.despachos(despacho_id);


--
-- TOC entry 5248 (class 2606 OID 25237)
-- Name: detalles_devolucion fk_detalle_devolucion; Type: FK CONSTRAINT; Schema: dispensacion; Owner: postgres
--

ALTER TABLE ONLY dispensacion.detalles_devolucion
    ADD CONSTRAINT fk_detalle_devolucion FOREIGN KEY (devolucion_id) REFERENCES dispensacion.devoluciones(devolucion_id);


--
-- TOC entry 5235 (class 2606 OID 25050)
-- Name: detalles_dispensacion fk_detalle_dispensacion; Type: FK CONSTRAINT; Schema: dispensacion; Owner: postgres
--

ALTER TABLE ONLY dispensacion.detalles_dispensacion
    ADD CONSTRAINT fk_detalle_dispensacion FOREIGN KEY (dispensacion_id) REFERENCES dispensacion.dispensaciones(dispensacion_id);


--
-- TOC entry 5236 (class 2606 OID 25065)
-- Name: detalles_dispensacion fk_detalle_dispensacion_almacen; Type: FK CONSTRAINT; Schema: dispensacion; Owner: postgres
--

ALTER TABLE ONLY dispensacion.detalles_dispensacion
    ADD CONSTRAINT fk_detalle_dispensacion_almacen FOREIGN KEY (almacen_id) REFERENCES inventario.almacenes(almacen_id);


--
-- TOC entry 5237 (class 2606 OID 25060)
-- Name: detalles_dispensacion fk_detalle_dispensacion_lote; Type: FK CONSTRAINT; Schema: dispensacion; Owner: postgres
--

ALTER TABLE ONLY dispensacion.detalles_dispensacion
    ADD CONSTRAINT fk_detalle_dispensacion_lote FOREIGN KEY (lote_id) REFERENCES inventario.lotes(lote_id);


--
-- TOC entry 5238 (class 2606 OID 25055)
-- Name: detalles_dispensacion fk_detalle_receta_dispensado; Type: FK CONSTRAINT; Schema: dispensacion; Owner: postgres
--

ALTER TABLE ONLY dispensacion.detalles_dispensacion
    ADD CONSTRAINT fk_detalle_receta_dispensado FOREIGN KEY (detalle_receta_id) REFERENCES dispensacion.detalles_receta(detalle_receta_id);


--
-- TOC entry 5232 (class 2606 OID 25010)
-- Name: detalles_receta fk_detalles_medicamento; Type: FK CONSTRAINT; Schema: dispensacion; Owner: postgres
--

ALTER TABLE ONLY dispensacion.detalles_receta
    ADD CONSTRAINT fk_detalles_medicamento FOREIGN KEY (medicamento_id) REFERENCES inventario.medicamentos(medicamento_id);


--
-- TOC entry 5233 (class 2606 OID 25005)
-- Name: detalles_receta fk_detalles_receta; Type: FK CONSTRAINT; Schema: dispensacion; Owner: postgres
--

ALTER TABLE ONLY dispensacion.detalles_receta
    ADD CONSTRAINT fk_detalles_receta FOREIGN KEY (receta_id) REFERENCES dispensacion.recetas(receta_id);


--
-- TOC entry 5247 (class 2606 OID 25215)
-- Name: devoluciones fk_devolucion_dispensacion; Type: FK CONSTRAINT; Schema: dispensacion; Owner: postgres
--

ALTER TABLE ONLY dispensacion.devoluciones
    ADD CONSTRAINT fk_devolucion_dispensacion FOREIGN KEY (dispensacion_id) REFERENCES dispensacion.dispensaciones(dispensacion_id);


--
-- TOC entry 5249 (class 2606 OID 25242)
-- Name: detalles_devolucion fk_devolucion_lote; Type: FK CONSTRAINT; Schema: dispensacion; Owner: postgres
--

ALTER TABLE ONLY dispensacion.detalles_devolucion
    ADD CONSTRAINT fk_devolucion_lote FOREIGN KEY (lote_id) REFERENCES inventario.lotes(lote_id);


--
-- TOC entry 5234 (class 2606 OID 25030)
-- Name: dispensaciones fk_dispensaciones_recetas; Type: FK CONSTRAINT; Schema: dispensacion; Owner: postgres
--

ALTER TABLE ONLY dispensacion.dispensaciones
    ADD CONSTRAINT fk_dispensaciones_recetas FOREIGN KEY (receta_id) REFERENCES dispensacion.recetas(receta_id);


--
-- TOC entry 5242 (class 2606 OID 25143)
-- Name: solicitudes_urgentes fk_urgente_medicamento; Type: FK CONSTRAINT; Schema: dispensacion; Owner: postgres
--

ALTER TABLE ONLY dispensacion.solicitudes_urgentes
    ADD CONSTRAINT fk_urgente_medicamento FOREIGN KEY (medicamento_id) REFERENCES inventario.medicamentos(medicamento_id);


--
-- TOC entry 5239 (class 2606 OID 25094)
-- Name: vales fk_vales_detalle_receta; Type: FK CONSTRAINT; Schema: dispensacion; Owner: postgres
--

ALTER TABLE ONLY dispensacion.vales
    ADD CONSTRAINT fk_vales_detalle_receta FOREIGN KEY (detalle_receta_id) REFERENCES dispensacion.detalles_receta(detalle_receta_id);


--
-- TOC entry 5271 (class 2606 OID 25594)
-- Name: condiciones_almacenamiento fk_condiciones_almacen; Type: FK CONSTRAINT; Schema: inventario; Owner: postgres
--

ALTER TABLE ONLY inventario.condiciones_almacenamiento
    ADD CONSTRAINT fk_condiciones_almacen FOREIGN KEY (almacen_id) REFERENCES inventario.almacenes(almacen_id);


--
-- TOC entry 5228 (class 2606 OID 24906)
-- Name: existencias fk_existencias_almacenes; Type: FK CONSTRAINT; Schema: inventario; Owner: postgres
--

ALTER TABLE ONLY inventario.existencias
    ADD CONSTRAINT fk_existencias_almacenes FOREIGN KEY (almacen_id) REFERENCES inventario.almacenes(almacen_id);


--
-- TOC entry 5229 (class 2606 OID 24901)
-- Name: existencias fk_existencias_lotes; Type: FK CONSTRAINT; Schema: inventario; Owner: postgres
--

ALTER TABLE ONLY inventario.existencias
    ADD CONSTRAINT fk_existencias_lotes FOREIGN KEY (lote_id) REFERENCES inventario.lotes(lote_id);


--
-- TOC entry 5227 (class 2606 OID 24855)
-- Name: lotes fk_lotes_medicamentos; Type: FK CONSTRAINT; Schema: inventario; Owner: postgres
--

ALTER TABLE ONLY inventario.lotes
    ADD CONSTRAINT fk_lotes_medicamentos FOREIGN KEY (medicamento_id) REFERENCES inventario.medicamentos(medicamento_id);


--
-- TOC entry 5230 (class 2606 OID 24934)
-- Name: movimientos_inventario fk_movimientos_almacenes; Type: FK CONSTRAINT; Schema: inventario; Owner: postgres
--

ALTER TABLE ONLY inventario.movimientos_inventario
    ADD CONSTRAINT fk_movimientos_almacenes FOREIGN KEY (almacen_id) REFERENCES inventario.almacenes(almacen_id);


--
-- TOC entry 5231 (class 2606 OID 24929)
-- Name: movimientos_inventario fk_movimientos_lotes; Type: FK CONSTRAINT; Schema: inventario; Owner: postgres
--

ALTER TABLE ONLY inventario.movimientos_inventario
    ADD CONSTRAINT fk_movimientos_lotes FOREIGN KEY (lote_id) REFERENCES inventario.lotes(lote_id);


--
-- TOC entry 5272 (class 2606 OID 25620)
-- Name: solicitudes_resurtido fk_resurtido_medicamento; Type: FK CONSTRAINT; Schema: inventario; Owner: postgres
--

ALTER TABLE ONLY inventario.solicitudes_resurtido
    ADD CONSTRAINT fk_resurtido_medicamento FOREIGN KEY (medicamento_id) REFERENCES inventario.medicamentos(medicamento_id);


--
-- TOC entry 5256 (class 2606 OID 25393)
-- Name: alternativas_terapeuticas fk_alternativa_medicamento; Type: FK CONSTRAINT; Schema: validacion_clinica; Owner: postgres
--

ALTER TABLE ONLY validacion_clinica.alternativas_terapeuticas
    ADD CONSTRAINT fk_alternativa_medicamento FOREIGN KEY (medicamento_alternativo_id) REFERENCES inventario.medicamentos(medicamento_id);


--
-- TOC entry 5257 (class 2606 OID 25388)
-- Name: alternativas_terapeuticas fk_alternativa_origen; Type: FK CONSTRAINT; Schema: validacion_clinica; Owner: postgres
--

ALTER TABLE ONLY validacion_clinica.alternativas_terapeuticas
    ADD CONSTRAINT fk_alternativa_origen FOREIGN KEY (medicamento_origen_id) REFERENCES inventario.medicamentos(medicamento_id);


--
-- TOC entry 5253 (class 2606 OID 25335)
-- Name: evaluaciones_clinicas fk_evaluacion_receta; Type: FK CONSTRAINT; Schema: validacion_clinica; Owner: postgres
--

ALTER TABLE ONLY validacion_clinica.evaluaciones_clinicas
    ADD CONSTRAINT fk_evaluacion_receta FOREIGN KEY (receta_id) REFERENCES dispensacion.recetas(receta_id);


--
-- TOC entry 5254 (class 2606 OID 25359)
-- Name: alertas_lasa fk_lasa_medicamento; Type: FK CONSTRAINT; Schema: validacion_clinica; Owner: postgres
--

ALTER TABLE ONLY validacion_clinica.alertas_lasa
    ADD CONSTRAINT fk_lasa_medicamento FOREIGN KEY (medicamento_id) REFERENCES inventario.medicamentos(medicamento_id);


--
-- TOC entry 5255 (class 2606 OID 25364)
-- Name: alertas_lasa fk_lasa_medicamento_similar; Type: FK CONSTRAINT; Schema: validacion_clinica; Owner: postgres
--

ALTER TABLE ONLY validacion_clinica.alertas_lasa
    ADD CONSTRAINT fk_lasa_medicamento_similar FOREIGN KEY (medicamento_similar_id) REFERENCES inventario.medicamentos(medicamento_id);


--
-- TOC entry 5258 (class 2606 OID 25422)
-- Name: reacciones_adversas fk_reaccion_lote; Type: FK CONSTRAINT; Schema: validacion_clinica; Owner: postgres
--

ALTER TABLE ONLY validacion_clinica.reacciones_adversas
    ADD CONSTRAINT fk_reaccion_lote FOREIGN KEY (lote_id) REFERENCES inventario.lotes(lote_id);


--
-- TOC entry 5259 (class 2606 OID 25417)
-- Name: reacciones_adversas fk_reaccion_medicamento; Type: FK CONSTRAINT; Schema: validacion_clinica; Owner: postgres
--

ALTER TABLE ONLY validacion_clinica.reacciones_adversas
    ADD CONSTRAINT fk_reaccion_medicamento FOREIGN KEY (medicamento_id) REFERENCES inventario.medicamentos(medicamento_id);


--
-- TOC entry 5260 (class 2606 OID 25427)
-- Name: reacciones_adversas fk_reaccion_receta; Type: FK CONSTRAINT; Schema: validacion_clinica; Owner: postgres
--

ALTER TABLE ONLY validacion_clinica.reacciones_adversas
    ADD CONSTRAINT fk_reaccion_receta FOREIGN KEY (receta_id) REFERENCES dispensacion.recetas(receta_id);


--
-- TOC entry 5252 (class 2606 OID 25304)
-- Name: reglas_dosis_maximas fk_regla_dosis_medicamento; Type: FK CONSTRAINT; Schema: validacion_clinica; Owner: postgres
--

ALTER TABLE ONLY validacion_clinica.reglas_dosis_maximas
    ADD CONSTRAINT fk_regla_dosis_medicamento FOREIGN KEY (medicamento_id) REFERENCES inventario.medicamentos(medicamento_id);


--
-- TOC entry 5250 (class 2606 OID 25281)
-- Name: reglas_interacciones fk_regla_interactuante; Type: FK CONSTRAINT; Schema: validacion_clinica; Owner: postgres
--

ALTER TABLE ONLY validacion_clinica.reglas_interacciones
    ADD CONSTRAINT fk_regla_interactuante FOREIGN KEY (medicamento_interactuante_id) REFERENCES inventario.medicamentos(medicamento_id);


--
-- TOC entry 5251 (class 2606 OID 25276)
-- Name: reglas_interacciones fk_regla_medicamento; Type: FK CONSTRAINT; Schema: validacion_clinica; Owner: postgres
--

ALTER TABLE ONLY validacion_clinica.reglas_interacciones
    ADD CONSTRAINT fk_regla_medicamento FOREIGN KEY (medicamento_id) REFERENCES inventario.medicamentos(medicamento_id);


-- Completed on 2026-12-08 23:35:32

-- Extensiones del módulo de Farmacia para CDU-22 y CDU-29.
ALTER TABLE inventario.bitacora_intermodular
    ADD COLUMN IF NOT EXISTS acuse_por character varying(100),
    ADD COLUMN IF NOT EXISTS estado_envio character varying(20),
    ADD COLUMN IF NOT EXISTS fecha_transito timestamp with time zone;

ALTER TABLE dispensacion.despachos DROP CONSTRAINT IF EXISTS chk_tipo_despacho;
ALTER TABLE dispensacion.despachos ADD CONSTRAINT chk_tipo_despacho
    CHECK (tipo_despacho IN ('SDU', 'KIT_QUIRURGICO', 'CARRO_ROJO', 'BOTIQUIN', 'IMAGENOLOGIA', 'BANCO_SANGRE', 'URGENTE'));

CREATE TABLE IF NOT EXISTS inventario.auditorias_inventario (
    auditoria_id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    folio character varying(80) NOT NULL UNIQUE,
    almacen_id bigint NOT NULL REFERENCES inventario.almacenes(almacen_id),
    ubicacion_fisica character varying(100),
    estado character varying(20) NOT NULL DEFAULT 'ABIERTA',
    creado_por character varying(100),
    fecha_inicio timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP,
    fecha_cierre timestamp with time zone
);

CREATE TABLE IF NOT EXISTS inventario.detalles_auditoria_inventario (
    detalle_auditoria_id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    auditoria_id bigint NOT NULL REFERENCES inventario.auditorias_inventario(auditoria_id),
    existencia_id bigint NOT NULL REFERENCES inventario.existencias(existencia_id),
    lote_id bigint NOT NULL REFERENCES inventario.lotes(lote_id),
    cantidad_teorica integer NOT NULL CHECK (cantidad_teorica >= 0),
    cantidad_fisica integer CHECK (cantidad_fisica >= 0),
    diferencia integer,
    justificacion text,
    UNIQUE (auditoria_id, existencia_id)
);

CREATE INDEX IF NOT EXISTS ix_auditorias_inventario_almacen_estado
    ON inventario.auditorias_inventario (almacen_id, estado);

--
-- PostgreSQL database dump complete
--

\unrestrict xltSpq7y8pf9AT9obmnZdc3bmrgEoulgoGnBR1QcFscubGC09kCQslsQPll86rS

