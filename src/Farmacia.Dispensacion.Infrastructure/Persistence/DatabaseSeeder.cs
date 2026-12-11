using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Domain.Entities.Inventario;
using Farmacia.Dispensacion.Domain.Entities.ValidacionClinica;
using Farmacia.Dispensacion.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Farmacia.Dispensacion.Infrastructure.Persistence;

/// <summary>
/// Sembrado inicial de catálogo, almacenes y lotes PEPS para pruebas locales y en memoria.
/// </summary>
public static class DatabaseSeeder
{
    public static async Task SeedAsync(IWriteDbContext db, CancellationToken cancellationToken = default)
    {
        if (await db.Medicamentos.AnyAsync(cancellationToken))
        {
            await SeedReglasInteraccionesAsync(db, cancellationToken);
            return;
        }

        var almacenCentral = new Almacen
        {
            Nombre = "Farmacia Central",
            Tipo = "CENTRAL",
            Ubicacion = "Planta Baja - Área A",
            Descripcion = "Dispensario principal de Consulta Externa y Hospitalización",
            Activo = true
        };

        var subalmacenUrgencias = new Almacen
        {
            Nombre = "Subalmacén Urgencias",
            Tipo = "SUBALMACEN",
            Ubicacion = "Área de Choque - Urgencias",
            Descripcion = "Stock crítico para Carro Rojo y Urgencias STAT",
            Activo = true
        };

        var subalmacenQuirofano = new Almacen
        {
            Nombre = "Subalmacén Quirófano",
            Tipo = "SUBALMACEN",
            Ubicacion = "Bloque Quirúrgico - Salas 01 a 04",
            Descripcion = "Kits quirúrgicos y anestésicos para cirugías programadas y urgentes",
            Activo = true
        };

        db.Almacenes.AddRange(almacenCentral, subalmacenUrgencias, subalmacenQuirofano);

        var metformina = new Medicamento
        {
            ClaveInstitucional = "010000104200",
            DenominacionGenerica = "Metformina",
            Concentracion = "850 mg",
            Presentacion = "Tableta",
            ViasAdministracion = ["ORAL"],
            GrupoTerapeutico = "Endocrinología",
            RequiereRedFria = false,
            AltoRiesgo = false,
            Activo = true
        };

        var paracetamol = new Medicamento
        {
            ClaveInstitucional = "010000010400",
            DenominacionGenerica = "Paracetamol",
            Concentracion = "500 mg",
            Presentacion = "Tableta",
            ViasAdministracion = ["ORAL"],
            GrupoTerapeutico = "Analgesia",
            RequiereRedFria = false,
            AltoRiesgo = false,
            Activo = true
        };

        var epinefrina = new Medicamento
        {
            ClaveInstitucional = "010000061100",
            DenominacionGenerica = "Epinefrina",
            Concentracion = "1 mg / 1 mL",
            Presentacion = "Solución Inyectable",
            ViasAdministracion = ["INTRAVENOSA", "INTRAMUSCULAR"],
            GrupoTerapeutico = "Cardiología / Reanimación",
            RequiereRedFria = false,
            AltoRiesgo = true,
            Activo = true
        };

        var insulina = new Medicamento
        {
            ClaveInstitucional = "010000415000",
            DenominacionGenerica = "Insulina Glargina",
            Concentracion = "100 UI / mL",
            Presentacion = "Pluma Prellenada",
            ViasAdministracion = ["SUBCUTANEA"],
            GrupoTerapeutico = "Endocrinología",
            RequiereRedFria = true,
            AltoRiesgo = true,
            Activo = true
        };

        var propofol = new Medicamento
        {
            ClaveInstitucional = "010000024200",
            DenominacionGenerica = "Propofol",
            Concentracion = "200 mg / 20 mL",
            Presentacion = "Emulsión Inyectable",
            ViasAdministracion = ["INTRAVENOSA"],
            GrupoTerapeutico = "Anestesiología",
            RequiereRedFria = false,
            AltoRiesgo = true,
            Activo = true
        };

        var iohexol = new Medicamento
        {
            ClaveInstitucional = "010000412200",
            DenominacionGenerica = "Iohexol (Medio de Contraste)",
            Concentracion = "300 mg I / mL",
            Presentacion = "Frasco Ámpula 50 mL",
            ViasAdministracion = ["INTRAVENOSA"],
            GrupoTerapeutico = "Imagenología / Medios de Contraste",
            RequiereRedFria = false,
            AltoRiesgo = false,
            Activo = true
        };

        var albumina = new Medicamento
        {
            ClaveInstitucional = "010000382000",
            DenominacionGenerica = "Albúmina Humana",
            Concentracion = "20%",
            Presentacion = "Frasco 50 mL",
            ViasAdministracion = ["INTRAVENOSA"],
            GrupoTerapeutico = "Hematología / Banco de Sangre",
            RequiereRedFria = true,
            AltoRiesgo = false,
            Activo = true
        };

        // Estupefaciente de Fracción II para el Libro Oficial de Narcóticos (CDU-13)
        var morfina = new Medicamento
        {
            ClaveInstitucional = "010000210200",
            DenominacionGenerica = "Morfina (Sulfato)",
            Concentracion = "10 mg / 1 mL",
            Presentacion = "Solución Inyectable",
            ViasAdministracion = ["INTRAVENOSA", "INTRAMUSCULAR", "SUBCUTANEA"],
            GrupoTerapeutico = "Analgesia / Estupefacientes",
            FraccionControlada = "II",
            RequiereRedFria = false,
            AltoRiesgo = true,
            Activo = true
        };

        // Opioide de nombre parecido a Morfina para la alerta LASA (CDU-11); solo catálogo, sin lotes
        var hidromorfona = new Medicamento
        {
            ClaveInstitucional = "010000213200",
            DenominacionGenerica = "Hidromorfona",
            Concentracion = "2 mg / 1 mL",
            Presentacion = "Solución Inyectable",
            ViasAdministracion = ["INTRAVENOSA", "SUBCUTANEA"],
            GrupoTerapeutico = "Analgesia / Estupefacientes",
            FraccionControlada = "II",
            RequiereRedFria = false,
            AltoRiesgo = true,
            Activo = true
        };

        db.Medicamentos.AddRange(metformina, paracetamol, epinefrina, insulina, propofol, iohexol, albumina, morfina, hidromorfona);
        await db.SaveChangesAsync(cancellationToken);

        var hoy = DateOnly.FromDateTime(DateTime.Today);

        var loteMetforminaViejo = new Lote
        {
            MedicamentoId = metformina.MedicamentoId,
            NumeroLote = "LOT-MET-2026A",
            FechaFabricacion = hoy.AddMonths(-6),
            FechaCaducidad = hoy.AddMonths(8),
            Estado = EstadoLote.Activo
        };

        var loteMetforminaNuevo = new Lote
        {
            MedicamentoId = metformina.MedicamentoId,
            NumeroLote = "LOT-MET-2026B",
            FechaFabricacion = hoy.AddMonths(-1),
            FechaCaducidad = hoy.AddMonths(18),
            Estado = EstadoLote.Activo
        };

        var loteParacetamol = new Lote
        {
            MedicamentoId = paracetamol.MedicamentoId,
            NumeroLote = "LOT-PAR-2026A",
            FechaFabricacion = hoy.AddMonths(-2),
            FechaCaducidad = hoy.AddMonths(16),
            Estado = EstadoLote.Activo
        };

        var loteEpinefrina = new Lote
        {
            MedicamentoId = epinefrina.MedicamentoId,
            NumeroLote = "LOT-EPI-2026A",
            FechaFabricacion = hoy.AddMonths(-1),
            FechaCaducidad = hoy.AddMonths(12),
            Estado = EstadoLote.Activo
        };

        var lotePropofol = new Lote
        {
            MedicamentoId = propofol.MedicamentoId,
            NumeroLote = "LOT-PRO-2026A",
            FechaFabricacion = hoy.AddMonths(-1),
            FechaCaducidad = hoy.AddMonths(10),
            Estado = EstadoLote.Activo
        };

        var loteIohexol = new Lote
        {
            MedicamentoId = iohexol.MedicamentoId,
            NumeroLote = "LOT-IOH-2026A",
            FechaFabricacion = hoy.AddMonths(-2),
            FechaCaducidad = hoy.AddMonths(14),
            Estado = EstadoLote.Activo
        };

        var loteAlbumina = new Lote
        {
            MedicamentoId = albumina.MedicamentoId,
            NumeroLote = "LOT-ALB-2026A",
            FechaFabricacion = hoy.AddMonths(-1),
            FechaCaducidad = hoy.AddMonths(9),
            Estado = EstadoLote.Activo
        };

        var loteMorfina = new Lote
        {
            MedicamentoId = morfina.MedicamentoId,
            NumeroLote = "LOT-MOR-2026A",
            FechaFabricacion = hoy.AddMonths(-2),
            FechaCaducidad = hoy.AddMonths(14),
            Estado = EstadoLote.Activo
        };

        // Insulina intencionalmente con stock 0 para probar emisión de vales por desabasto (CDU-05)
        db.Lotes.AddRange(
            loteMetforminaViejo,
            loteMetforminaNuevo,
            loteParacetamol,
            loteEpinefrina,
            lotePropofol,
            loteIohexol,
            loteAlbumina,
            loteMorfina);
        await db.SaveChangesAsync(cancellationToken);

        db.Existencias.AddRange(
            new Existencia
            {
                LoteId = loteMetforminaViejo.LoteId,
                AlmacenId = almacenCentral.AlmacenId,
                CantidadExistente = 60,
                CantidadReservada = 0,
                CantidadMinima = 20,
                UbicacionFisica = "Anaquel A-01"
            },
            new Existencia
            {
                LoteId = loteMetforminaNuevo.LoteId,
                AlmacenId = almacenCentral.AlmacenId,
                CantidadExistente = 150,
                CantidadReservada = 0,
                CantidadMinima = 20,
                UbicacionFisica = "Anaquel A-02"
            },
            new Existencia
            {
                LoteId = loteParacetamol.LoteId,
                AlmacenId = almacenCentral.AlmacenId,
                CantidadExistente = 200,
                CantidadReservada = 0,
                CantidadMinima = 30,
                UbicacionFisica = "Anaquel B-04"
            },
            new Existencia
            {
                LoteId = loteEpinefrina.LoteId,
                AlmacenId = subalmacenUrgencias.AlmacenId,
                CantidadExistente = 40,
                CantidadReservada = 0,
                CantidadMinima = 10,
                UbicacionFisica = "Carro Rojo 1"
            },
            new Existencia
            {
                LoteId = lotePropofol.LoteId,
                AlmacenId = subalmacenQuirofano.AlmacenId,
                CantidadExistente = 50,
                CantidadReservada = 0,
                CantidadMinima = 10,
                UbicacionFisica = "Anestésicos QX-01"
            },
            new Existencia
            {
                LoteId = loteIohexol.LoteId,
                AlmacenId = almacenCentral.AlmacenId,
                CantidadExistente = 30,
                CantidadReservada = 0,
                CantidadMinima = 8,
                UbicacionFisica = "Medios Contraste C-01"
            },
            new Existencia
            {
                LoteId = loteAlbumina.LoteId,
                AlmacenId = almacenCentral.AlmacenId,
                CantidadExistente = 20,
                CantidadReservada = 0,
                CantidadMinima = 5,
                UbicacionFisica = "Red Fría RF-02"
            },
            new Existencia
            {
                LoteId = loteMorfina.LoteId,
                AlmacenId = almacenCentral.AlmacenId,
                CantidadExistente = 25,
                CantidadReservada = 0,
                CantidadMinima = 5,
                UbicacionFisica = "Bóveda Controlados B-01"
            });

        await db.SaveChangesAsync(cancellationToken);
        await SeedReglasInteraccionesAsync(db, cancellationToken);
        await SeedReglasPrescripcionAsync(db, cancellationToken);
    }

    /// <summary>
    /// Datos extra para la demostración, solo al arrancar la API (las pruebas no los usan):
    /// una insulina NPH con existencia, alternativa de la glargina que no tiene, y dos lotes por caducar
    /// para que el semáforo muestre rojo y amarillo. Se puede llamar varias veces sin duplicar nada.
    /// </summary>
    public static async Task SembrarEscenarioDemoAsync(IWriteDbContext db, CancellationToken cancellationToken = default)
    {
        var almacen = await db.Almacenes.FirstOrDefaultAsync(a => a.Nombre == "Farmacia Central", cancellationToken);
        if (almacen is null || await db.Lotes.AnyAsync(l => l.NumeroLote == "LOT-NPH-2026A", cancellationToken))
        {
            return;
        }

        var hoy = DateOnly.FromDateTime(DateTime.Today);
        var insulinaNph = await db.Medicamentos.FirstOrDefaultAsync(m => m.ClaveInstitucional == "010000105000", cancellationToken);
        if (insulinaNph is null)
        {
            insulinaNph = new Medicamento
            {
                ClaveInstitucional = "010000105000",
                DenominacionGenerica = "Insulina Humana NPH",
                Concentracion = "100 UI / mL",
                Presentacion = "Frasco ámpula 10 mL",
                ViasAdministracion = ["SUBCUTANEA"],
                GrupoTerapeutico = "Endocrinología",
                RequiereRedFria = true,
                AltoRiesgo = true,
                Activo = true
            };
            db.Medicamentos.Add(insulinaNph);
            await db.SaveChangesAsync(cancellationToken);
        }

        var claves = new[] { "010000010400", "010000104200", "010000061100" };
        var medicamentos = await db.Medicamentos
            .Where(m => claves.Contains(m.ClaveInstitucional))
            .ToDictionaryAsync(m => m.ClaveInstitucional, m => m.MedicamentoId, cancellationToken);

        var lotes = new List<(Lote Lote, int Cantidad, string Ubicacion)>
        {
            (new Lote
            {
                MedicamentoId = insulinaNph.MedicamentoId,
                NumeroLote = "LOT-NPH-2026A",
                FechaFabricacion = hoy.AddMonths(-2),
                FechaCaducidad = hoy.AddMonths(10),
                Estado = EstadoLote.Activo
            }, 25, "Refrigerador RF-01")
        };

        if (medicamentos.TryGetValue("010000010400", out var paracetamolId))
        {
            lotes.Add((new Lote
            {
                MedicamentoId = paracetamolId,
                NumeroLote = "LOT-PAR-2025R",
                FechaFabricacion = hoy.AddMonths(-22),
                FechaCaducidad = hoy.AddMonths(2),
                Estado = EstadoLote.Activo
            }, 30, "Anaquel A-02"));
        }

        if (medicamentos.TryGetValue("010000104200", out var metforminaId))
        {
            lotes.Add((new Lote
            {
                MedicamentoId = metforminaId,
                NumeroLote = "LOT-MET-2025Y",
                FechaFabricacion = hoy.AddMonths(-19),
                FechaCaducidad = hoy.AddMonths(5),
                Estado = EstadoLote.Activo
            }, 40, "Anaquel A-01"));
        }

        db.Lotes.AddRange(lotes.Select(l => l.Lote));
        await db.SaveChangesAsync(cancellationToken);

        // Epinefrina también en Farmacia Central, para reponer el carro rojo y hacer traspasos a Urgencias.
        if (medicamentos.TryGetValue("010000061100", out var epinefrinaId))
        {
            var loteEpinefrina = await db.Lotes.FirstOrDefaultAsync(
                l => l.MedicamentoId == epinefrinaId && l.NumeroLote == "LOT-EPI-2026A", cancellationToken);
            if (loteEpinefrina is not null && !await db.Existencias.AnyAsync(
                    e => e.LoteId == loteEpinefrina.LoteId && e.AlmacenId == almacen.AlmacenId, cancellationToken))
            {
                lotes.Add((loteEpinefrina, 30, "Anaquel C-01"));
            }
        }

        db.Existencias.AddRange(lotes.Select(l => new Existencia
        {
            LoteId = l.Lote.LoteId,
            AlmacenId = almacen.AlmacenId,
            CantidadExistente = l.Cantidad,
            CantidadReservada = 0,
            CantidadMinima = 5,
            UbicacionFisica = l.Ubicacion
        }));
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Reglas de ejemplo de dosis máxima y LASA para la validación de prescripción (CDU-11).
    /// </summary>
    private static async Task SeedReglasPrescripcionAsync(IWriteDbContext db, CancellationToken cancellationToken)
    {
        if (await db.ReglasDosisMaximas.AnyAsync(cancellationToken) || await db.AlertasLasa.AnyAsync(cancellationToken))
        {
            return;
        }

        var medsPorClave = await db.Medicamentos
            .Where(m => m.Activo)
            .ToDictionaryAsync(m => m.ClaveInstitucional, m => m.MedicamentoId, cancellationToken);

        void Dosis(string clave, string grupo, decimal maxima, string unidad, string periodo, string observacion)
        {
            if (medsPorClave.TryGetValue(clave, out var id))
            {
                db.ReglasDosisMaximas.Add(new ReglaDosisMaxima
                {
                    MedicamentoId = id,
                    GrupoEtario = grupo,
                    DosisMaxima = maxima,
                    UnidadMedida = unidad,
                    PeriodoReferencia = periodo,
                    Observaciones = observacion,
                    Activa = true
                });
            }
        }

        Dosis("010000010400", GrupoEtario.Adulto, 1000m, "mg", PeriodoDosis.Dosis, "Paracetamol: máximo 1 g por toma.");
        Dosis("010000010400", GrupoEtario.Adulto, 4000m, "mg", PeriodoDosis.Dia, "Paracetamol: máximo 4 g en 24 horas.");
        Dosis("010000010400", GrupoEtario.Pediatrico, 500m, "mg", PeriodoDosis.Dosis, "Paracetamol pediátrico: tope por toma (ajustar a 15 mg/kg).");
        Dosis("010000104200", GrupoEtario.Adulto, 1000m, "mg", PeriodoDosis.Dosis, "Metformina: máximo 1 g por toma.");
        Dosis("010000104200", GrupoEtario.Adulto, 2550m, "mg", PeriodoDosis.Dia, "Metformina: máximo 2.55 g en 24 horas.");
        Dosis("010000061100", GrupoEtario.Adulto, 1m, "mg", PeriodoDosis.Dosis, "Epinefrina: máximo 1 mg por dosis.");
        Dosis("010000210200", GrupoEtario.Adulto, 15m, "mg", PeriodoDosis.Dosis, "Morfina parenteral: máximo 15 mg por dosis.");

        if (medsPorClave.TryGetValue("010000210200", out var morfinaId) && medsPorClave.TryGetValue("010000213200", out var hidromorfonaId))
        {
            db.AlertasLasa.Add(new AlertaLasa
            {
                MedicamentoId = morfinaId,
                MedicamentoSimilarId = hidromorfonaId,
                TipoSimilitud = "FONETICA",
                Descripcion = "Morfina e Hidromorfona tienen nombres parecidos; la Hidromorfona es varias veces más potente.",
                MedidaPrevencion = "Separar ubicaciones en bóveda, usar letras mayúsculas resaltadas (MORfina / HIDROmorfona) y doble verificación.",
                Activa = true
            });
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private static async Task SeedReglasInteraccionesAsync(IWriteDbContext db, CancellationToken cancellationToken)
    {
        if (await db.ReglasInteracciones.AnyAsync(cancellationToken))
        {
            return;
        }

        var medsPorClave = await db.Medicamentos
            .Where(m => m.Activo)
            .ToDictionaryAsync(m => m.ClaveInstitucional, m => m.MedicamentoId, cancellationToken);

        var reglas = new List<ReglaInteraccion>();

        void Agregar(string claveA, string claveB, string severidad, string descripcion, string recomendacion)
        {
            if (medsPorClave.TryGetValue(claveA, out var idA) && medsPorClave.TryGetValue(claveB, out var idB) && idA != idB)
            {
                reglas.Add(new ReglaInteraccion
                {
                    MedicamentoId = idA,
                    MedicamentoInteractuanteId = idB,
                    NivelSeveridad = severidad,
                    Descripcion = descripcion,
                    Recomendacion = recomendacion,
                    Activa = true
                });
            }
        }

        Agregar(
            "010000104200",
            "010000412200",
            SeveridadInteraccion.Grave,
            "Riesgo de acidosis láctica por coadministración de Metformina con medio de contraste yodado (Iohexol).",
            "Suspender Metformina antes y durante 48 horas posteriores al estudio contrastado previa evaluación renal.");

        Agregar(
            "010000024200",
            "010000061100",
            SeveridadInteraccion.Moderada,
            "Posible inestabilidad hemodinámica y arritmias al asociar Propofol con Epinefrina.",
            "Mantener monitoreo electrocardiográfico y titulación continua en sala.");

        Agregar(
            "010000210200",
            "010000024200",
            SeveridadInteraccion.Grave,
            "Depresión respiratoria e hipotensión aditivas entre Morfina y Propofol.",
            "Ajustar dosis analgésica/anestésica y vigilar saturación y frecuencia respiratoria.");

        if (reglas.Count > 0)
        {
            db.ReglasInteracciones.AddRange(reglas);
            await db.SaveChangesAsync(cancellationToken);
        }
    }
}
