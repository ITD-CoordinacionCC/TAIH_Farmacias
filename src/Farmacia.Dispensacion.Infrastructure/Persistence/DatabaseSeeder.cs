using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Domain.Entities.Inventario;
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

        db.Almacenes.AddRange(almacenCentral, subalmacenUrgencias);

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

        db.Medicamentos.AddRange(metformina, paracetamol, epinefrina, insulina);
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

        // Insulina intencionalmente con stock 0 para probar emisión de vales por desabasto (CDU-05)
        db.Lotes.AddRange(loteMetforminaViejo, loteMetforminaNuevo, loteParacetamol, loteEpinefrina);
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
            });

        await db.SaveChangesAsync(cancellationToken);
    }
}
