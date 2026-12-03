using Microsoft.AspNetCore.Mvc;
using Reservas.Abstracciones;
using Reservas.Web.Models;

namespace Reservas.Web.Controllers;

public class ReservasController : Controller
{
    private readonly IServicioReservas _servicio;

    public ReservasController(IServicioReservas servicio) => _servicio = servicio;

    public IActionResult Index() => View(Mapear(_servicio.MisReservas(User.Identity!.Name!)));

    [HttpGet]
    public IActionResult Crear(int? salaId)
    {
        CargarSalas();
        var inicio = DateTime.Now.AddDays(1).Date.AddHours(9);
        return View(new NuevaReservaVm { SalaId = salaId ?? 0, Inicio = inicio, Fin = inicio.AddHours(1) });
    }

    [HttpPost]
    public IActionResult Crear(NuevaReservaVm vm)
    {
        if (!ModelState.IsValid)
        {
            CargarSalas();
            return View(vm);
        }

        try
        {
            // El usuario siempre sale de la sesión, nunca del formulario.
            var dto = new NuevaReservaDto(vm.SalaId, vm.Inicio!.Value, vm.Fin!.Value, vm.Motivo);
            _servicio.Crear(dto, User.Identity!.Name!);
        }
        catch (ReglaNegocioException ex)
        {
            ModelState.AddModelError(string.Empty, ex.Message);
            CargarSalas();
            return View(vm);
        }

        TempData["Exito"] = "Reserva creada.";
        return RedirectToAction(nameof(Index));
    }

    public IActionResult Detalle(int id)
    {
        var reserva = _servicio.Obtener(id);
        return View(MapearUna(reserva));
    }

    [HttpPost]
    public IActionResult Cancelar(int id)
    {
        _servicio.Cancelar(id);
        TempData["Exito"] = "Reserva cancelada.";
        return RedirectToAction(nameof(Index));
    }

    private void CargarSalas() =>
        ViewBag.Salas = _servicio.ListarSalas().Where(s => s.Activa).ToList();

    private ReservaVm MapearUna(Reserva r)
    {
        var sala = _servicio.ListarSalas().FirstOrDefault(s => s.Id == r.SalaId);
        return new ReservaVm
        {
            Id = r.Id,
            SalaNombre = sala?.Nombre ?? "Sala desconocida",
            UsuarioCorreo = r.UsuarioCorreo,
            Inicio = r.Inicio,
            Fin = r.Fin,
            Motivo = r.Motivo,
            Estado = r.Estado.ToString()
        };
    }

    private List<ReservaVm> Mapear(IEnumerable<Reserva> reservas) => reservas.Select(MapearUna).ToList();
}
