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

        db.Medicamentos.AddRange(metformina, paracetamol, epinefrina, insulina, propofol, iohexol, albumina, morfina);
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
