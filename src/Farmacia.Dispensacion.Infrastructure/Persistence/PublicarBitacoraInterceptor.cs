using System.Data.Common;
using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Domain.Entities.Inventario;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;

namespace Farmacia.Dispensacion.Infrastructure.Persistence;

/// <summary>
/// Publica en tiempo real cada registro nuevo de la bitácora intermodular, solo cuando ya es definitivo en la base.
/// Así ninguna feature tiene que avisar por su cuenta: basta con que agregue su registro a la bitácora.
/// <list type="bullet">
/// <item>Guardado sin transacción explícita: se publica al terminar SaveChanges.</item>
/// <item>Dentro de <c>ExecuteInTransactionAsync</c>: se espera al COMMIT; si hay ROLLBACK no se publica nada.</item>
/// </list>
/// Un fallo al publicar se registra y no afecta la operación, que ya quedó guardada.
/// </summary>
public sealed class PublicarBitacoraInterceptor(
    INotificadorEventos notificador,
    ILogger<PublicarBitacoraInterceptor> logger) : SaveChangesInterceptor, IDbTransactionInterceptor
{
    // Registros que van a guardarse en el SaveChanges en curso.
    private List<BitacoraIntermodular> _porGuardar = [];

    // Eventos ya guardados dentro de una transacción que aún no hace COMMIT.
    private List<EventoFarmacia> _esperandoCommit = [];

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        CapturarPorGuardar(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        CapturarPorGuardar(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        var eventos = Guardados(eventData.Context);
        if (eventos.Count > 0)
        {
            PublicarAsync(eventos).GetAwaiter().GetResult();
        }

        return base.SavedChanges(eventData, result);
    }

    public override async ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData,
        int result,
        CancellationToken cancellationToken = default)
    {
        var eventos = Guardados(eventData.Context);
        if (eventos.Count > 0)
        {
            await PublicarAsync(eventos);
        }

        return await base.SavedChangesAsync(eventData, result, cancellationToken);
    }

    public override void SaveChangesFailed(DbContextErrorEventData eventData)
    {
        _porGuardar = [];
        base.SaveChangesFailed(eventData);
    }

    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        _porGuardar = [];
        return base.SaveChangesFailedAsync(eventData, cancellationToken);
    }

    public override void SaveChangesCanceled(DbContextEventData eventData)
    {
        _porGuardar = [];
        base.SaveChangesCanceled(eventData);
    }

    public override Task SaveChangesCanceledAsync(DbContextEventData eventData, CancellationToken cancellationToken = default)
    {
        _porGuardar = [];
        return base.SaveChangesCanceledAsync(eventData, cancellationToken);
    }

    public void TransactionCommitted(DbTransaction transaction, TransactionEndEventData eventData)
    {
        var eventos = TomarEsperandoCommit();
        if (eventos.Count > 0)
        {
            PublicarAsync(eventos).GetAwaiter().GetResult();
        }
    }

    public async Task TransactionCommittedAsync(
        DbTransaction transaction,
        TransactionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        var eventos = TomarEsperandoCommit();
        if (eventos.Count > 0)
        {
            await PublicarAsync(eventos);
        }
    }

    public void TransactionRolledBack(DbTransaction transaction, TransactionEndEventData eventData) =>
        _esperandoCommit = [];

    public Task TransactionRolledBackAsync(
        DbTransaction transaction,
        TransactionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        _esperandoCommit = [];
        return Task.CompletedTask;
    }

    public void TransactionFailed(DbTransaction transaction, TransactionErrorEventData eventData) =>
        _esperandoCommit = [];

    public Task TransactionFailedAsync(
        DbTransaction transaction,
        TransactionErrorEventData eventData,
        CancellationToken cancellationToken = default)
    {
        _esperandoCommit = [];
        return Task.CompletedTask;
    }

    private void CapturarPorGuardar(DbContext? contexto)
    {
        _porGuardar = contexto is null
            ? []
            : contexto.ChangeTracker.Entries<BitacoraIntermodular>()
                .Where(e => e.State == EntityState.Added)
                .Select(e => e.Entity)
                .ToList();
    }

    /// <summary>
    /// Eventos que se pueden publicar ya. Si el guardado ocurrió dentro de una transacción abierta, se guardan para
    /// el COMMIT y se regresa una lista vacía.
    /// </summary>
    private List<EventoFarmacia> Guardados(DbContext? contexto)
    {
        // El id lo asigna la base al guardar, por eso se arma el evento hasta este punto.
        var eventos = _porGuardar
            .Select(b => new EventoFarmacia(b.BitacoraId, b.TipoOperacion, b.ModuloOrigen, b.ModuloDestino, b.ReferenciaId, b.Fecha))
            .ToList();
        _porGuardar = [];

        if (eventos.Count > 0 && contexto?.Database.CurrentTransaction is not null)
        {
            _esperandoCommit.AddRange(eventos);
            return [];
        }

        return eventos;
    }

    private List<EventoFarmacia> TomarEsperandoCommit()
    {
        var eventos = _esperandoCommit;
        _esperandoCommit = [];
        return eventos;
    }

    // Sin token de cancelación: el guardado ya ocurrió y el aviso no debe convertir la operación en un error.
    private async Task PublicarAsync(List<EventoFarmacia> eventos)
    {
        try
        {
            await notificador.PublicarAsync(eventos);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "No se pudieron publicar {Cantidad} eventos de la bitácora en tiempo real.", eventos.Count);
        }
    }
}

/// <summary>Notificador por omisión: no publica nada (pruebas, o hosts sin SignalR).</summary>
public sealed class NotificadorEventosNulo : INotificadorEventos
{
    public Task PublicarAsync(IReadOnlyList<EventoFarmacia> eventos, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;
}
