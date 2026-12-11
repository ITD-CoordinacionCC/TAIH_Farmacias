using Farmacia.Web.Navegacion;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Farmacia.Web.Pages;

public sealed class IndexModel : PageModel
{
    public IReadOnlyList<IGrouping<string, OpcionMenu>> Grupos { get; private set; } = [];

    public void OnGet() => Grupos = Menu.Para(User).GroupBy(o => o.Grupo).ToList();
}
