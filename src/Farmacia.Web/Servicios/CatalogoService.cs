using System.Reflection;
using Farmacia.Web.Configuracion;
using Farmacia.Web.Modelos;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace Farmacia.Web.Servicios;

/// <summary>
/// Listas para los formularios: el catálogo de medicamentos (FAR-1), los lotes con existencia y los almacenes.
/// El catálogo cambia poco, así que se guarda 5 minutos en memoria.
/// </summary>
public sealed class CatalogoService(FarmaciaApiClient api, IMemoryCache cache, IOptions<OpcionesCatalogos> catalogos)
{
    private const string LlaveMedicamentos = "catalogo-medicamentos";

    public async Task<IReadOnlyList<MedicamentoCatalogo>> MedicamentosAsync(CancellationToken cancelacion = default)
    {
        if (cache.TryGetValue(LlaveMedicamentos, out IReadOnlyList<MedicamentoCatalogo>? guardados) && guardados is not null)
        {
            return guardados;
        }

        var resultado = await api.GetAsync<List<MedicamentoCatalogo>>("api/medicamentos", cancelacion);
        if (!resultado.Exito || resultado.Datos is null)
        {
            return [];
        }

        var medicamentos = resultado.Datos.OrderBy(m => m.DenominacionGenerica).ToList();
        cache.Set(LlaveMedicamentos, (IReadOnlyList<MedicamentoCatalogo>)medicamentos, TimeSpan.FromMinutes(5));
        return medicamentos;
    }

    /// <summary>Olvida el catálogo guardado para que la siguiente consulta traiga los cambios recientes.</summary>
    public void InvalidarMedicamentos() => cache.Remove(LlaveMedicamentos);

    /// <summary>Lotes con existencia (del semáforo de caducidades). Si el rol no puede verlos, regresa una lista vacía.</summary>
    public async Task<IReadOnlyList<LoteSemaforo>> LotesAsync(CancellationToken cancelacion = default)
    {
        var resultado = await api.GetAsync<List<LoteSemaforo>>("api/caducidades/semaforo", cancelacion);
        return resultado.Exito && resultado.Datos is not null ? resultado.Datos : [];
    }

    public IReadOnlyList<string> Almacenes => catalogos.Value.Almacenes;

    public async Task<List<SelectListItem>> OpcionesMedicamentosAsync(bool soloControlados = false, CancellationToken cancelacion = default) =>
        (await MedicamentosAsync(cancelacion))
            .Where(m => !soloControlados || m.EsControlado)
            .Select(m => new SelectListItem(m.Descripcion, m.ClaveMedicamento))
            .ToList();

    public List<SelectListItem> OpcionesAlmacenes() => Almacenes.Select(a => new SelectListItem(a, a)).ToList();

    /// <summary>Valores de un catálogo del dominio (las constantes de una clase de HospitalEnums).</summary>
    public static List<SelectListItem> Opciones(Type catalogo, params string[] excluir) =>
        Opciones(catalogo.GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral && f.FieldType == typeof(string))
            .Select(f => (string)f.GetRawConstantValue()!)
            .Where(v => !excluir.Contains(v)));

    /// <summary>Opciones a partir de una lista de valores (por ejemplo, los conjuntos <c>Valores</c> del dominio).</summary>
    public static List<SelectListItem> Opciones(IEnumerable<string> valores) =>
        valores.Select(v => new SelectListItem(Formato.Texto(v), v)).ToList();
}
