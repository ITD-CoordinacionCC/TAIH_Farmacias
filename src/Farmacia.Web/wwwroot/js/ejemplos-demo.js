// Ejemplos para la demostración: el botón "Ejemplos" llena el formulario de la pantalla con datos que funcionan
// contra los datos de demostración de la API. Solo se carga cuando Demo:Ejemplos=true (Development).
// Marcadores: {hhmmss}, {hoy}, {ahora}, {hoy+12m}, {hoy-2m}, {claveNueva} y {folio:nombre}, que toma el último
// folio que regresó la API (por ejemplo {folio:folioReceta}).
(() => {
    'use strict';

    const PACIENTE = '3fa85f64-5717-4562-b3fc-2c963f66afa6';
    // Médico que Trabajo Social (en modo simulado) reconoce con cédula.
    const MEDICO = 'afcfc87c-6389-4d72-8916-a13ec498d5b3';
    // personalUuid del usuario de prueba "auxiliar" (appsettings.Development.json de la Web).
    const AUXILIAR = '668d98d4-6014-49e2-b057-06a24b89c005';

    const EJEMPLOS = {
        '/dispensacion/derechos': [
            {
                titulo: 'CDU-01 · Paciente con derechos vigentes', rol: 'auxiliar', boton: 'Validar vigencia en Trabajo Social',
                esperado: 'Resultado "Autorizado" con la cobertura vigente (Trabajo Social está en modo simulado).',
                campos: { 'Formulario.PacienteUuid': PACIENTE, 'Formulario.NumeroCedulaTrabajoSocial': 'TS-2026-00412' }
            }
        ],
        '/dispensacion/ventanilla': [
            {
                titulo: 'CDU-02 · Receta ordinaria (paracetamol)', rol: 'auxiliar', boton: 'Procesar receta y apartar stock PEPS',
                esperado: 'Folio FAR-REC-… en estado "Lista para recoger". Después usa "CDU-04 · Entregar la última receta".',
                campos: {
                    'NuevaReceta.ModuloOrigen': 'CE', 'NuevaReceta.TipoReceta': 'ORDINARIA', 'NuevaReceta.PacienteUuid': PACIENTE,
                    'NuevaReceta.FolioReferencia': 'CE-DEMO-{hhmmss}', 'NuevaReceta.MedicoPersonalUuid': MEDICO,
                    'NuevaReceta.CedulaMedico': '12345678', 'NuevaReceta.AlergiasValidadas': true,
                    'NuevaReceta.Partidas[0].ClaveMedicamento': '010000010400', 'NuevaReceta.Partidas[0].Dosis': '500 mg',
                    'NuevaReceta.Partidas[0].ViaAdministracion': 'ORAL', 'NuevaReceta.Partidas[0].CantidadSolicitada': 2
                }
            },
            {
                titulo: 'CDU-03 · Receta resurtible de metformina (3 entregas)', rol: 'auxiliar', boton: 'Procesar receta y apartar stock PEPS',
                esperado: 'Folio FAR-REC-… resurtible con la primera entrega apartada. En Resurtibles se ve 1 de 3 y la fecha de la siguiente (30 días después).',
                campos: {
                    'NuevaReceta.ModuloOrigen': 'CE', 'NuevaReceta.TipoReceta': 'RESURTIBLE', 'NuevaReceta.EntregasAutorizadas': 3,
                    'NuevaReceta.PacienteUuid': PACIENTE, 'NuevaReceta.FolioReferencia': 'CE-RES-{hhmmss}',
                    'NuevaReceta.MedicoPersonalUuid': MEDICO, 'NuevaReceta.CedulaMedico': '12345678',
                    'NuevaReceta.AlergiasValidadas': true, 'NuevaReceta.Partidas[0].ClaveMedicamento': '010000104200',
                    'NuevaReceta.Partidas[0].Dosis': '850 mg', 'NuevaReceta.Partidas[0].ViaAdministracion': 'ORAL',
                    'NuevaReceta.Partidas[0].CantidadSolicitada': 2
                }
            },
            {
                titulo: 'CDU-05 · Receta de insulina glargina (genera vale)', rol: 'auxiliar', boton: 'Procesar receta y apartar stock PEPS',
                pasos: 'Hazlo antes de recibir glargina (CDU-26): si ya hay existencia, la receta se surte completa y no sale vale. Pulsa «Procesar receta y apartar stock PEPS».',
                esperado: 'La glargina no tiene existencia: la receta queda "Parcial con vale" y se genera un folio FAR-VAL-….',
                campos: {
                    'NuevaReceta.ModuloOrigen': 'CE', 'NuevaReceta.TipoReceta': 'ORDINARIA', 'NuevaReceta.PacienteUuid': PACIENTE,
                    'NuevaReceta.FolioReferencia': 'CE-VAL-{hhmmss}', 'NuevaReceta.MedicoPersonalUuid': MEDICO,
                    'NuevaReceta.CedulaMedico': '12345678', 'NuevaReceta.AlergiasValidadas': true,
                    'NuevaReceta.Partidas[0].ClaveMedicamento': '010000415000', 'NuevaReceta.Partidas[0].Dosis': '10 UI',
                    'NuevaReceta.Partidas[0].ViaAdministracion': 'SUBCUTANEA', 'NuevaReceta.Partidas[0].CantidadSolicitada': 1
                }
            },
            {
                titulo: 'CDU-04 · Entregar la última receta', rol: 'auxiliar', boton: 'Confirmar entrega física al paciente',
                url: '?folio={folio:folioReceta}',
                esperado: 'La receta pasa a "Entregada".',
                campos: { 'Entrega.IdentidadConfirmada': true, 'Entrega.Observaciones': 'Recoge el paciente con identificación oficial' }
            },
            {
                titulo: 'CDU-16 · Existencias de insulina glargina (con alternativa)', rol: 'auxiliar', boton: 'Ver stock',
                esperado: 'Sin existencia de glargina; si ya registraste la alternativa (CDU-25), aparece la insulina NPH.',
                campos: { 'ClaveExistencia': '010000415000' }
            }
        ],
        '/dispensacion/resurtibles': [
            {
                titulo: 'CDU-03 · Intentar la siguiente entrega antes de tiempo', rol: 'auxiliar', boton: 'Registrar entrega',
                url: '?folio={folio:folioReceta}',
                pasos: 'Antes registra una receta resurtible (ejemplo CDU-03 en Ventanilla). Pulsa «Registrar entrega».',
                esperado: 'Farmacia no surte antes de tiempo: responde con la fecha programada de la siguiente entrega.',
                campos: {}
            }
        ],
        '/dispensacion/vales': [
            {
                titulo: 'CDU-06 · Canjear el último vale', rol: 'auxiliar', boton: 'Canjear vale contra stock',
                url: '?folio={folio:foliosVales}',
                pasos: 'Antes registra la recepción de insulina glargina (Abasto › Recepción de lotes). Pulsa «Canjear vale contra stock».',
                esperado: 'El vale pasa de "Pendiente" a "Canjeado".',
                campos: { 'Canje.CantidadAEntregar': 1 }
            }
        ],
        '/hospitalizacion/urgenciasstat': [
            {
                titulo: 'CDU-07 · Epinefrina urgente al carro rojo', rol: 'auxiliar', boton: 'Despachar suministro STAT',
                esperado: 'Folio de despacho STAT en estado "Despachado".',
                campos: {
                    'Formulario.ModuloOrigen': 'URG', 'Formulario.Prioridad': 'URGENTE', 'Formulario.UbicacionDestino': 'CARRO_ROJO_URG_01',
                    'Formulario.PacienteUuid': PACIENTE, 'Formulario.FolioReferencia': 'URG-STAT-{hhmmss}',
                    'Formulario.Motivo': 'Reposición urgente de la sala de choque',
                    'Formulario.Partidas[0].ClaveMedicamento': '010000061100', 'Formulario.Partidas[0].CantidadSolicitada': 2
                }
            }
        ],
        '/hospitalizacion/despachoshospitalarios': [
            {
                titulo: 'CDU-08 · Kit quirúrgico con propofol y morfina', rol: 'auxiliar', boton: 'Generar orden y reservar lotes',
                pasos: 'El anestesiólogo del kit es tu propio usuario: la API solo acepta la conciliación del anestesiólogo asignado y en la Web no hay usuario de anestesiología. Pulsa «Generar orden y reservar lotes».',
                esperado: 'Orden FAR-DSP-… en preparación. Después usa "Confirmar salida del último despacho" y "Conciliar el último kit".',
                campos: {
                    'Formulario.ModuloOrigen': 'QX', 'Formulario.TipoDespacho': 'KIT_QUIRURGICO', 'Formulario.CamaOSala': 'SALA-QX-02',
                    'Formulario.PacienteUuid': PACIENTE, 'Formulario.FolioReferencia': 'QX-DEMO-{hhmmss}', 'Formulario.AlergiasValidadas': true,
                    'Formulario.TipoIntervencion': 'Colecistectomía laparoscópica programada', 'Formulario.AnestesiologoUuid': AUXILIAR,
                    'Formulario.Partidas[0].ClaveMedicamento': '010000024200', 'Formulario.Partidas[0].Dosis': '200 mg',
                    'Formulario.Partidas[0].ViaAdministracion': 'INTRAVENOSA', 'Formulario.Partidas[0].CantidadSolicitada': 1,
                    'Formulario.Partidas[1].ClaveMedicamento': '010000210200', 'Formulario.Partidas[1].Dosis': '10 mg',
                    'Formulario.Partidas[1].ViaAdministracion': 'INTRAVENOSA', 'Formulario.Partidas[1].CantidadSolicitada': 2
                }
            },
            {
                titulo: 'CDU-08 · Confirmar salida del último despacho', rol: 'auxiliar', boton: 'Confirmar despacho físico a sala',
                url: '?folio={folio:/api/despachos-hospitalarios:folioDespacho}',
                esperado: 'El despacho queda "Despachado".',
                campos: { 'Salida.RecibidoPor': 'Enf. Laura Gómez' }
            },
            {
                titulo: 'CDU-08 · Conciliar el último kit', rol: 'auxiliar', boton: 'Conciliar hoja transoperatoria',
                url: '?folio={folio:/api/despachos-hospitalarios:folioDespacho}',
                pasos: 'Antes crea el kit y confirma su salida con los dos ejemplos anteriores. Pulsa «Conciliar hoja transoperatoria».',
                esperado: 'El consumo real de morfina queda conciliado contra la hoja transoperatoria.',
                campos: { 'ConciliacionKit.HojaConsumoReferencia': 'HOJA-QX-{hhmmss}', 'ConciliacionKit.Partidas[0].CantidadConsumida': 1 }
            },
            {
                titulo: 'CDU-08 · Dosis unitaria a piso (cama 204-B)', rol: 'auxiliar', boton: 'Generar orden y reservar lotes',
                esperado: 'Folio FAR-DSP-… de dosis unitaria.',
                campos: {
                    'Formulario.ModuloOrigen': 'HOS', 'Formulario.TipoDespacho': 'UNIDOSIS_SDU', 'Formulario.CamaOSala': '204-B',
                    'Formulario.PacienteUuid': PACIENTE, 'Formulario.FolioReferencia': 'HOS-SDU-{hhmmss}', 'Formulario.AlergiasValidadas': true,
                    'Formulario.Partidas[0].ClaveMedicamento': '010000010400', 'Formulario.Partidas[0].Dosis': '500 mg',
                    'Formulario.Partidas[0].ViaAdministracion': 'ORAL', 'Formulario.Partidas[0].CantidadSolicitada': 3,
                    'Formulario.Partidas[0].OrdenUuid': '9a8bc987-4a10-4a90-8d1f-012345678901'
                }
            }
        ],
        '/hospitalizacion/despachosespecializados': [
            {
                titulo: 'CDU-27 · Medio de contraste para tomografía', rol: 'auxiliar', boton: 'Registrar despacho',
                esperado: 'Despacho FAR-ESP-… listo para entrega. Después usa "Confirmar salida del último despacho".',
                campos: {
                    'Solicitud.ModuloOrigen': 'IMG', 'Solicitud.FolioReferencia': 'IMG-DEMO-{hhmmss}', 'Solicitud.PacienteUuid': PACIENTE,
                    'Solicitud.TipoInsumo': 'MEDIO_CONTRASTE', 'Solicitud.ClaveMedicamento': '010000412200', 'Solicitud.CantidadSolicitada': 1,
                    'Solicitud.Prioridad': 'NORMAL', 'Solicitud.Motivo': 'Tomografía contrastada de abdomen', 'Solicitud.FuncionRenalValidada': true
                }
            },
            {
                titulo: 'CDU-27 · Confirmar salida del último despacho', rol: 'auxiliar', boton: 'Confirmar salida',
                url: '?folio={folio:/api/despachos-especializados:folioDespacho}',
                esperado: 'El despacho queda "Despachado".',
                campos: { 'RecibidoPor': 'Téc. Radiólogo Carlos Ruiz' }
            }
        ],
        '/hospitalizacion/devoluciones': [
            {
                titulo: 'CDU-09 · Devolución de paracetamol sellado', rol: 'auxiliar', boton: 'Conciliar devolución',
                esperado: 'Folio FAR-DEV-…; el empaque íntegro reingresa al inventario.',
                campos: {
                    'Formulario.ModuloOrigen': 'HOS', 'Formulario.FolioReferencia': 'DEV-DEMO-{hhmmss}', 'Formulario.PacienteUuid': PACIENTE,
                    'Formulario.Motivo': 'Alta hospitalaria anticipada, empaque sellado',
                    'Formulario.Partidas[0].ClaveMedicamento': '010000010400', 'Formulario.Partidas[0].NumeroLote': 'LOT-PAR-2026A',
                    'Formulario.Partidas[0].CantidadDevuelta': 1, 'Formulario.Partidas[0].Condicion': 'INTEGRO'
                }
            }
        ],
        '/validacionclinica/interacciones': [
            {
                titulo: 'CDU-10 · Metformina con medio de contraste', rol: 'auxiliar', boton: 'Evaluar interacciones y duplicidades',
                esperado: 'Resultado con alerta de interacción (no bloquea la receta).',
                campos: {
                    'Formulario.PacienteUuid': PACIENTE, 'Formulario.FolioReceta': '{folio:folioReceta}',
                    'Formulario.Partidas[0].ClaveMedicamento': '010000104200', 'Formulario.Partidas[1].ClaveMedicamento': '010000412200'
                }
            }
        ],
        '/validacionclinica/prescripcion': [
            {
                titulo: 'CDU-11 · Morfina oral a dosis alta', rol: 'farmaceutico', boton: 'Validar',
                pasos: 'Usa el folio de una receta ya registrada (se llena con la última).',
                esperado: 'Alertas de vía no autorizada, dosis excedida, alto riesgo y LASA (morfina / hidromorfona).',
                campos: {
                    'Formulario.GrupoEtario': 'ADULTO', 'Formulario.PacienteUuid': PACIENTE, 'Formulario.FolioReceta': '{folio:folioReceta}',
                    'Formulario.Partidas[0].ClaveMedicamento': '010000210200', 'Formulario.Partidas[0].Dosis': '120 mg',
                    'Formulario.Partidas[0].ViaAdministracion': 'ORAL', 'Formulario.Partidas[0].FrecuenciaHoras': 8
                }
            }
        ],
        '/validacionclinica/ajusteposologico': [
            {
                titulo: 'CDU-12 · Falla renal con metformina', rol: 'farmaceutico', boton: 'Evaluar',
                pasos: 'Usa la última receta: funciona mejor si es la resurtible de metformina (ejemplo CDU-03 en Ventanilla). Pulsa «Evaluar».',
                esperado: 'Sugerencia FAR-AJP-… por TFG de 25 mL/min. Después usa "Decidir la última sugerencia".',
                campos: { 'Formulario.FolioReceta': '{folio:folioReceta}', 'Formulario.Tfg': 25, 'Formulario.CreatininaSerica': 2.8 }
            },
            {
                titulo: 'CDU-12 · Decidir la última sugerencia', rol: 'farmaceutico', boton: 'Aceptar sugerencia',
                url: '?folio={folio:folioAjuste}',
                esperado: 'Decisión registrada: aceptada.',
                campos: { 'Decision.Motivo': 'Se reduce la dosis por TFG menor a 30 mL/min' }
            }
        ],
        '/controlados/librocontrol': [
            {
                titulo: 'CDU-13 · Entrada de morfina (saldo inicial)', rol: 'responsable', boton: 'Registrar asiento',
                esperado: 'Asiento de entrada con saldo 20. Haz esto antes de la salida.',
                campos: {
                    'Formulario.ClaveMedicamento': '010000210200', 'Formulario.NumeroLote': 'LOT-MOR-2026A', 'Formulario.Cantidad': 20,
                    'Formulario.TipoRegistro': 'ENTRADA', 'Formulario.FolioReceta': 'REM-DEMO-{hhmmss}', 'Formulario.Almacen': 'Farmacia Central',
                    'Formulario.Observaciones': 'Saldo inicial del lote en el libro'
                }
            },
            {
                titulo: 'CDU-13 · Salida de morfina por receta', rol: 'responsable', boton: 'Registrar asiento',
                esperado: 'Asiento de salida; el saldo baja 2. Los asientos no se pueden editar ni borrar.',
                campos: {
                    'Formulario.ClaveMedicamento': '010000210200', 'Formulario.NumeroLote': 'LOT-MOR-2026A', 'Formulario.Cantidad': 2,
                    'Formulario.TipoRegistro': 'SALIDA', 'Formulario.FolioReceta': 'NAR-DEMO-{hhmmss}', 'Formulario.CedulaMedico': '12345678',
                    'Formulario.Almacen': 'Farmacia Central', 'Formulario.Observaciones': 'Salida por receta de dolor postoperatorio'
                }
            }
        ],
        '/controlados/resguardos': [
            {
                titulo: 'CDU-18 · Asignar custodio de la bóveda', rol: 'responsable', boton: 'Asignar',
                esperado: 'La bóveda de Farmacia Central queda con custodio. Hazlo antes del resguardo.',
                campos: { 'Custodia.Almacen': 'Farmacia Central', 'Custodia.Cargo': 'Responsable sanitario', 'Custodia.Observaciones': 'Custodia del turno matutino' }
            },
            {
                titulo: 'CDU-18 · Resguardar morfina en bóveda', rol: 'responsable', boton: 'Guardar resguardo',
                esperado: 'El lote de morfina queda resguardado en la bóveda B-01.',
                campos: {
                    'Resguardo.ClaveMedicamento': '010000210200', 'Resguardo.NumeroLote': 'LOT-MOR-2026A', 'Resguardo.Almacen': 'Farmacia Central',
                    'Resguardo.TipoResguardo': 'BOVEDA', 'Resguardo.UbicacionFisica': 'Bóveda B-01', 'Resguardo.Observaciones': 'Resguardo bajo llave doble'
                }
            }
        ],
        '/farmacovigilancia/reaccionesadversas': [
            {
                titulo: 'CDU-14 · Reacción adversa a metformina', rol: 'farmaceutico', boton: 'Registrar SRAM',
                esperado: 'Folio FAR-SRAM-… en sospecha. Después usa "Evaluar la última SRAM".',
                campos: {
                    'Registro.PacienteUuid': PACIENTE, 'Registro.FechaIncidente': '{ahora}', 'Registro.ClaveMedicamento': '010000104200',
                    'Registro.NumeroLote': 'LOT-MET-2026A', 'Registro.Gravedad': 'MODERADA',
                    'Registro.DescripcionClinica': 'Náusea intensa y malestar gastrointestinal después de la toma', 'Registro.Desenlace': 'En recuperación'
                }
            },
            {
                titulo: 'CDU-14 · Evaluar la última SRAM', rol: 'farmaceutico', boton: 'Confirmar SRAM',
                url: '?folio={folio:folioSram}',
                esperado: 'La SRAM queda confirmada con causalidad probable.',
                campos: { 'Evaluacion.Causalidad': 'PROBABLE', 'Evaluacion.Observaciones': 'Relación temporal compatible; mejora al suspender el medicamento' }
            }
        ],
        '/inventario/bloqueolotes': [
            {
                titulo: 'CDU-15 · Bloquear lote de albúmina', rol: 'supervisor', boton: 'Aplicar',
                esperado: 'El lote LOT-ALB-2026A queda "Bloqueado" y ya no se entrega.',
                campos: {
                    'Formulario.ClaveMedicamento': '010000382000', 'Formulario.NumeroLote': 'LOT-ALB-2026A', 'Formulario.Accion': 'BLOQUEAR',
                    'Formulario.Motivo': 'Alerta preventiva de COFEPRIS por revisión de etiqueta', 'Formulario.FolioAlertaSanitaria': 'COFEPRIS-2026-015'
                }
            },
            {
                titulo: 'CDU-15 · Liberar el lote de albúmina', rol: 'supervisor', boton: 'Aplicar',
                esperado: 'El lote vuelve a "Activo".',
                campos: {
                    'Formulario.ClaveMedicamento': '010000382000', 'Formulario.NumeroLote': 'LOT-ALB-2026A', 'Formulario.Accion': 'LIBERAR',
                    'Formulario.Motivo': 'COFEPRIS levanta la alerta preventiva', 'Formulario.FolioAlertaSanitaria': 'COFEPRIS-2026-015'
                }
            }
        ],
        '/inventario/catalogo': [
            {
                titulo: 'CDU-16 · Buscar insulinas', rol: 'cualquiera', boton: 'Buscar',
                esperado: 'Glargina sin existencia y NPH con existencia; con la alternativa registrada, la NPH aparece como sustituta.',
                campos: { 'Busqueda': 'Insulina' }
            }
        ],
        '/inventario/cadenafrio': [
            {
                titulo: 'CDU-17 · Refrigerador fuera de rango (10.5 °C)', rol: 'auxiliar', boton: 'Registrar lectura',
                esperado: 'Alarma de excursión térmica (fuera de 2 a 8 °C) y lista de lotes en riesgo.',
                campos: {
                    'Formulario.Almacen': 'Farmacia Central', 'Formulario.OrigenSensor': 'RF-02', 'Formulario.Temperatura': 10.5,
                    'Formulario.Humedad': 40, 'Formulario.Observaciones': 'Puerta del refrigerador abierta'
                }
            }
        ],
        '/inventario/condicionesambientales': [
            {
                titulo: 'CDU-18 · Lectura ambiental normal', rol: 'auxiliar', boton: 'Registrar lectura',
                esperado: 'Lectura "Conforme", sin desviaciones.',
                campos: {
                    'Lectura.Almacen': 'Farmacia Central', 'Lectura.OrigenSensor': 'AMB-01', 'Lectura.Temperatura': 22, 'Lectura.Humedad': 45,
                    'Lectura.Iluminacion': 300, 'Lectura.Observaciones': 'Lectura de rutina'
                }
            },
            {
                titulo: 'CDU-18 · Fotoprotección del medio de contraste', rol: 'auxiliar', boton: 'Registrar verificación',
                esperado: 'Verificación registrada para el lote de iohexol.',
                campos: {
                    'Fotoproteccion.ClaveMedicamento': '010000412200', 'Fotoproteccion.NumeroLote': 'LOT-IOH-2026A',
                    'Fotoproteccion.Almacen': 'Farmacia Central', 'Fotoproteccion.UbicacionFisica': 'Anaquel A-03',
                    'Fotoproteccion.IluminacionLux': 150, 'Fotoproteccion.ProteccionLuminica': true, 'Fotoproteccion.Observaciones': 'Caja ámbar cerrada'
                }
            }
        ],
        '/inventario/caducidades': [
            {
                titulo: 'CDU-19 · Lotes en rojo', rol: 'auxiliar', boton: 'Filtrar',
                esperado: 'El lote de paracetamol que caduca en menos de 3 meses. Prueba también AMARILLO (metformina, menos de 6 meses).',
                campos: { 'Color': 'ROJO' }
            }
        ],
        '/inventario/bajastecnicas': [
            {
                titulo: 'CDU-20 · Baja de un frasco roto de iohexol', rol: 'supervisor', boton: 'Dar de baja',
                esperado: 'Descuenta 1 pieza, genera el acta y un requerimiento de reposición (CDU-21).',
                campos: {
                    'Formulario.ClaveMedicamento': '010000412200', 'Formulario.NumeroLote': 'LOT-IOH-2026A', 'Formulario.Motivo': 'DANO_FISICO',
                    'Formulario.Cantidad': 1, 'Formulario.FolioReferencia': 'BAJ-DEMO-{hhmmss}', 'Formulario.Observaciones': 'Frasco roto durante el acomodo'
                }
            }
        ],
        '/abasto/requerimientos': [
            {
                titulo: 'CDU-21 · Requerimientos pendientes', rol: 'auxiliar', boton: 'Filtrar',
                esperado: 'Lista lo que Farmacia tiene que pedir (por ejemplo, la reposición de la baja técnica).',
                campos: { 'Estado': 'PENDIENTE' }
            },
            {
                titulo: 'CDU-23 · Abrir el último requerimiento', rol: 'supervisor', boton: 'Enviar requerimiento',
                url: '/Abasto/Requerimiento?folio={folio:folioRequerimiento}',
                esperado: 'Se abre el detalle; ahí usa "Ejemplos" otra vez para enviarlo y darle seguimiento.',
                campos: {}
            }
        ],
        '/abasto/requerimiento': [
            {
                titulo: 'CDU-23 · Enviar el requerimiento a Almacén', rol: 'supervisor', boton: 'Enviar requerimiento',
                url: '?folio={folio:folioRequerimiento}',
                esperado: 'Se envía a Almacén (simulado) y regresa su folio ALM-REQ-….',
                campos: {}
            },
            {
                titulo: 'CDU-24 · Seguimiento: pasar a "En proceso"', rol: 'supervisor', boton: 'Guardar',
                url: '?folio={folio:folioRequerimiento}',
                esperado: 'El requerimiento cambia a "En proceso" con tu observación.',
                campos: { 'Formulario.Estado': 'EN_PROCESO', 'Formulario.Observaciones': 'Se revisa con Almacén' }
            }
        ],
        '/abasto/bitacoraenvios': [
            {
                titulo: 'CDU-22 · Envíos en tránsito', rol: 'auxiliar', boton: 'Filtrar',
                esperado: 'Lista lo que Farmacia ya mandó a otros módulos y espera acuse.',
                campos: { 'Estado': 'EN_TRANSITO' }
            },
            {
                titulo: 'CDU-22 · Acuse del último despacho', rol: 'auxiliar', boton: 'Registrar acuse de recibo',
                url: '?estado=EN_TRANSITO&folio={folio:/api/bitacora-envios:folio|folioDespacho}',
                esperado: 'El envío queda recibido con el nombre de quien lo recibió.',
                campos: { 'Movimiento.Usuario': 'Enf. Laura Gómez', 'Movimiento.Observaciones': 'Recibido completo' }
            }
        ],
        '/abasto/recepcionlotes': [
            {
                titulo: 'CDU-26 · Recibir 15 plumas de insulina glargina', rol: 'auxiliar', boton: 'Registrar recepción',
                esperado: 'El lote entra al inventario y ya se puede canjear el vale de glargina (CDU-06).',
                campos: {
                    'Formulario.FolioSolicitud': 'SOL-DEMO-{hhmmss}', 'Formulario.FolioSalida': 'REM-DEMO-{hhmmss}',
                    'Formulario.Partidas[0].ClaveMedicamento': '010000415000', 'Formulario.Partidas[0].NumeroLote': 'LOT-INS-{hhmmss}',
                    'Formulario.Partidas[0].FechaCaducidad': '{hoy+12m}', 'Formulario.Partidas[0].FechaFabricacion': '{hoy-2m}',
                    'Formulario.Partidas[0].Cantidad': 15, 'Formulario.Partidas[0].TemperaturaArriboC': 4.5,
                    'Formulario.Partidas[0].EmpaqueIntegro': true, 'Formulario.Partidas[0].RegistroSanitarioVigente': true
                }
            }
        ],
        '/validacionclinica/alternativas': [
            {
                titulo: 'CDU-25 · NPH como alternativa de glargina', rol: 'farmaceutico', boton: 'Guardar',
                esperado: 'La equivalencia queda activa; la consulta de existencias de glargina ya muestra la NPH.',
                campos: {
                    'Equivalencia.ClaveOrigen': '010000415000', 'Equivalencia.ClaveAlternativa': '010000105000',
                    'Equivalencia.Justificacion': 'Insulina basal alternativa ante desabasto; el médico ajusta la dosis',
                    'Equivalencia.RequiereAutorizacionMedica': true, 'Equivalencia.Activa': true, 'Clave': '010000415000'
                }
            }
        ],
        '/inventario/administrarcatalogo': [
            {
                titulo: 'CDU-28 · Alta de ibuprofeno', rol: 'farmaceutico', boton: 'Dar de alta',
                esperado: 'La clave nueva aparece en el catálogo (Inventario › Catálogo).',
                campos: {
                    'Formulario.ClaveInstitucional': '{claveNueva}', 'Formulario.DenominacionGenerica': 'Ibuprofeno',
                    'Formulario.Concentracion': '400 mg', 'Formulario.Presentacion': 'Tableta', 'Formulario.GrupoTerapeutico': 'Analgesia',
                    'Formulario.FraccionControlada': '', 'Formulario.Vias': ['ORAL'], 'Formulario.Activo': true
                }
            }
        ],
        '/inventario/auditorias': [
            {
                titulo: 'CDU-29 · Auditoría del anaquel de epinefrina', rol: 'supervisor', boton: 'Generar hoja',
                esperado: 'Hoja ciega FAR-AUD-… con un renglón. Después usa "Contar la última hoja".',
                campos: { 'Nueva.Almacen': 'Farmacia Central', 'Nueva.UbicacionFisica': 'Anaquel C-01' }
            },
            {
                titulo: 'CDU-29 · Contar la última hoja', rol: 'supervisor', boton: 'Registrar conteo',
                url: '?folio={folio:/api/auditorias-inventario:folio}',
                esperado: 'Calcula la diferencia contra el teórico y ajusta el inventario.',
                campos: { 'Conteos[0].CantidadFisica': 29, 'Conteos[0].Justificacion': 'Conteo cíclico semanal: falta 1 ampolleta' }
            }
        ],
        '/validacionclinica/reglasclinicas': [
            {
                titulo: 'CDU-30 · Interacción morfina + propofol', rol: 'farmaceutico', boton: 'Guardar', url: '?tipo=interacciones',
                esperado: 'La regla queda activa y se aplica de inmediato en las validaciones.',
                campos: {
                    'Interaccion.ClaveA': '010000210200', 'Interaccion.ClaveB': '010000024200', 'Interaccion.Severidad': 'GRAVE',
                    'Interaccion.Descripcion': 'Depresión respiratoria aditiva entre opioide y sedante',
                    'Interaccion.Recomendacion': 'Vigilar saturación y frecuencia respiratoria', 'Interaccion.Activa': true
                }
            },
            {
                titulo: 'CDU-30 · Dosis máxima pediátrica de paracetamol', rol: 'farmaceutico', boton: 'Guardar', url: '?tipo=dosis',
                esperado: 'Regla de 60 mg/kg al día para pediatría.',
                campos: {
                    'ReglaDosis.ClaveMedicamento': '010000010400', 'ReglaDosis.GrupoEtario': 'PEDIATRICO', 'ReglaDosis.PeriodoReferencia': 'DIA',
                    'ReglaDosis.DosisMaxima': 60, 'ReglaDosis.UnidadMedida': 'mg/kg', 'ReglaDosis.Observaciones': 'Máximo diario en pediatría',
                    'ReglaDosis.Activa': true
                }
            },
            {
                titulo: 'CDU-30 · Alerta LASA entre insulinas', rol: 'farmaceutico', boton: 'Guardar', url: '?tipo=lasa',
                esperado: 'Alerta activa entre glargina y NPH.',
                campos: {
                    'AlertaLasa.ClaveA': '010000415000', 'AlertaLasa.ClaveB': '010000105000', 'AlertaLasa.TipoSimilitud': 'NOMBRE',
                    'AlertaLasa.Descripcion': 'Dos insulinas con nombre y presentación parecidos',
                    'AlertaLasa.MedidaPrevencion': 'Separar en el refrigerador y verificar el nombre en voz alta', 'AlertaLasa.Activa': true
                }
            }
        ],
        '/inventario/traspasos': [
            {
                titulo: 'CDU-31 · Traspaso de epinefrina a Urgencias', rol: 'auxiliar', boton: 'Traspasar',
                esperado: 'Descuenta 2 de Farmacia Central y los suma al Subalmacén Urgencias.',
                campos: {
                    'Traspaso.ClaveMedicamento': '010000061100', 'Traspaso.NumeroLote': 'LOT-EPI-2026A', 'Traspaso.Cantidad': 2,
                    'Traspaso.AlmacenOrigen': 'Farmacia Central', 'Traspaso.AlmacenDestino': 'Subalmacén Urgencias'
                }
            },
            {
                titulo: 'CDU-31 · Consumo del carro rojo de Urgencias', rol: 'auxiliar', boton: 'Registrar consumo',
                esperado: 'Registra el consumo y genera la reposición desde Farmacia Central.',
                campos: {
                    'Consumo.AlmacenDestino': 'Subalmacén Urgencias', 'Consumo.Partidas[0].ClaveMedicamento': '010000061100',
                    'Consumo.Partidas[0].Cantidad': 1
                }
            }
        ]
    };

    const PENDIENTE = 'farmacia-ejemplo-pendiente';
    const normalizar = texto => (texto ?? '').toString().normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase().trim();
    const dos = n => String(n).padStart(2, '0');
    const fecha = d => `${d.getFullYear()}-${dos(d.getMonth() + 1)}-${dos(d.getDate())}`;
    const rutaActual = () => normalizar(window.location.pathname).replace(/\/$/, '');
    const usaFolio = valor => typeof valor === 'string' && valor.includes('{folio:');

    /** Resuelve los marcadores; los folios que aún no existen se anotan en faltantes. */
    function resolver(valor, folios, faltantes) {
        if (typeof valor !== 'string') {
            return valor;
        }
        const ahora = new Date();
        return valor.replace(/\{([^{}]+)\}/g, (_, marcador) => {
            if (marcador.startsWith('folio:')) {
                const opciones = marcador.slice(6).split('|');
                const encontrado = opciones.map(o => folios[o]).find(Boolean);
                if (!encontrado) {
                    faltantes.push(opciones[opciones.length - 1].split(':').pop());
                }
                return encontrado ?? '';
            }
            const meses = /^hoy([+-]\d+)m$/.exec(marcador);
            if (meses) {
                const d = new Date(ahora);
                d.setMonth(d.getMonth() + Number(meses[1]));
                return fecha(d);
            }
            switch (marcador) {
                case 'hhmmss': return `${dos(ahora.getHours())}${dos(ahora.getMinutes())}${dos(ahora.getSeconds())}`;
                case 'hoy': return fecha(ahora);
                case 'ahora': return `${fecha(ahora)}T${dos(ahora.getHours())}:${dos(ahora.getMinutes())}`;
                case 'claveNueva': return `0100${dos(ahora.getHours())}${dos(ahora.getMinutes())}${dos(ahora.getSeconds())}00`;
                default: return '';
            }
        });
    }

    function elegirOpcion(select, valor) {
        const buscado = normalizar(valor);
        const opciones = Array.from(select.options);
        const opcion = opciones.find(o => normalizar(o.value) === buscado)
            ?? opciones.find(o => buscado && normalizar(o.text).includes(buscado));
        if (opcion) {
            select.value = opcion.value;
        }
    }

    function llenar(nombre, valor) {
        for (const el of document.getElementsByName(nombre)) {
            if (el.type === 'hidden') {
                continue;
            }
            if (el.type === 'checkbox' || el.type === 'radio') {
                el.checked = Array.isArray(valor)
                    ? valor.map(normalizar).includes(normalizar(el.value))
                    : valor === true || normalizar(el.value) === normalizar(valor);
            } else if (el.tagName === 'SELECT') {
                elegirOpcion(el, valor);
            } else {
                el.value = valor;
            }
            el.dispatchEvent(new Event('input', { bubbles: true }));
            el.dispatchEvent(new Event('change', { bubbles: true }));
        }
    }

    async function obtenerFolios() {
        try {
            const respuesta = await fetch('/Demo/Folios', { headers: { Accept: 'application/json' } });
            return respuesta.ok ? await respuesta.json() : {};
        } catch {
            return {};
        }
    }

    /** ¿La página ya está en la URL que pide el ejemplo (misma ruta y mismos parámetros)? */
    function estaEn(url) {
        const destino = new URL(url, window.location.href);
        if (normalizar(destino.pathname).replace(/\/$/, '') !== rutaActual()) {
            return false;
        }
        const actuales = new URLSearchParams(window.location.search);
        return Array.from(destino.searchParams).every(([clave, valor]) => normalizar(actuales.get(clave)) === normalizar(valor));
    }

    function aviso(ejemplo, faltantes) {
        document.getElementById('aviso-ejemplo')?.remove();
        const div = document.createElement('div');
        div.id = 'aviso-ejemplo';
        div.className = 'alert alert-info alert-dismissible small';
        div.setAttribute('role', 'status');
        const lineas = [
            `<strong>Ejemplo cargado:</strong> ${ejemplo.titulo}.`,
            ejemplo.pasos ? `<div>${ejemplo.pasos}</div>` : `<div>Pulsa <strong>«${ejemplo.boton}»</strong>.</div>`,
            `<div><strong>Resultado esperado:</strong> ${ejemplo.esperado}</div>`
        ];
        if (faltantes.length > 0) {
            lineas.push(`<div class="text-danger">Todavía no hay ${[...new Set(faltantes)].join(', ')}: primero crea ese registro con su ejemplo.</div>`);
        }
        div.innerHTML = lineas.join('') + '<button type="button" class="btn-close" data-bs-dismiss="alert" aria-label="Cerrar"></button>';
        document.querySelector('main')?.prepend(div);
        div.scrollIntoView({ behavior: 'smooth', block: 'start' });
    }

    async function cargar(ejemplo) {
        const necesitaFolios = usaFolio(ejemplo.url) || Object.values(ejemplo.campos).some(usaFolio);
        const folios = necesitaFolios ? await obtenerFolios() : {};
        const faltantes = [];

        if (ejemplo.url) {
            const url = resolver(ejemplo.url, folios, faltantes);
            if (faltantes.length > 0) {
                aviso(ejemplo, faltantes);
                return;
            }
            if (!estaEn(url)) {
                // Abre la pestaña o el folio que pide el ejemplo y lo llena al terminar de cargar.
                const destino = new URL(url, window.location.href);
                sessionStorage.setItem(PENDIENTE, JSON.stringify({ ruta: normalizar(destino.pathname).replace(/\/$/, ''), titulo: ejemplo.titulo }));
                window.location.assign(destino.toString());
                return;
            }
        }

        for (const [nombre, plantilla] of Object.entries(ejemplo.campos)) {
            const antes = faltantes.length;
            const valor = Array.isArray(plantilla) ? plantilla : resolver(plantilla, folios, faltantes);
            if (faltantes.length === antes) {
                llenar(nombre, valor);
            }
        }
        aviso(ejemplo, faltantes);
    }

    function iniciar() {
        const ejemplos = EJEMPLOS[rutaActual()];
        const contenedor = document.getElementById('ejemplos-demo');
        if (!contenedor || !ejemplos) {
            return;
        }

        const rolesUsuario = new Set((contenedor.dataset.roles ?? '').split(/\s+/).map(normalizar).filter(Boolean));
        const ejemplosVisibles = ejemplos.filter(ejemplo =>
            normalizar(ejemplo.rol) === 'cualquiera' || rolesUsuario.has(normalizar(ejemplo.rol)));
        const pendiente = JSON.parse(sessionStorage.getItem(PENDIENTE) ?? 'null');
        if (pendiente?.ruta === rutaActual()) {
            sessionStorage.removeItem(PENDIENTE);
        }
        if (ejemplosVisibles.length === 0) {
            return;
        }

        window.EJEMPLOS_DEMO = ejemplosVisibles;
        const lista = contenedor.querySelector('ul');
        for (const ejemplo of ejemplosVisibles) {
            const boton = document.createElement('button');
            boton.type = 'button';
            boton.className = 'dropdown-item';
            boton.innerHTML = `${ejemplo.titulo}<div class="small text-body-secondary">Rol: ${ejemplo.rol}</div>`;
            boton.addEventListener('click', () => cargar(ejemplo));
            const li = document.createElement('li');
            li.appendChild(boton);
            lista.appendChild(li);
        }
        contenedor.hidden = false;

        const ejemplo = pendiente?.ruta === rutaActual() ? ejemplosVisibles.find(e => e.titulo === pendiente.titulo) : null;
        if (ejemplo) {
            cargar(ejemplo);
        }
    }

    document.addEventListener('DOMContentLoaded', iniciar);
})();
