using System.Security.Claims;
using ConcesionarioN.DTOs;
using ConcesionarioN.Services;
using ConcesionarioN.Validations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace ConcesionarioN.Controllers
{
    [Authorize]
    public class ReservasController : Controller
    {
        private readonly IReservaService _reservas;

        public ReservasController(IReservaService reservas)
        {
            _reservas = reservas;
        }

        private int IdActual() =>
            int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;

        private bool EsPersonal() => User.IsInRole(RolesSistema.Admin) || User.IsInRole(RolesSistema.Dependiente);

        // ---------- HU-26: listado. El Cliente solo ve sus reservas ----------

        public async Task<IActionResult> Index(FiltroReservasDto filtro)
        {
            var soloCliente = User.IsInRole(RolesSistema.Cliente) ? IdActual() : (int?)null;
            if (soloCliente.HasValue) filtro.Cliente = null;

            ViewBag.Filtro = filtro;
            ViewBag.EsPersonal = EsPersonal();
            ViewBag.Estados = EstadosReserva.Todos;
            return View(await _reservas.ListarAsync(filtro, soloCliente));
        }

        public async Task<IActionResult> Detalles(int? id)
        {
            if (id == null) return NotFound();
            var reserva = await _reservas.ObtenerAsync(id.Value);
            if (reserva == null) return NotFound();

            if (User.IsInRole(RolesSistema.Cliente) && reserva.ClienteId != IdActual()) return NotFound();

            ViewBag.VentaId = reserva.EstadoReserva == EstadosReserva.Concretada
                ? await _reservas.VentaIdDeReservaAsync(reserva.Id)
                : null;
            ViewBag.EsPersonal = EsPersonal();
            return View(reserva);
        }

        // ---------- HU-25: crear ----------

        private async Task CargarListasCrearAsync()
        {
            // Solo Admin y Dependiente cargan el catálogo de clientes; para Cliente se inicializa vacía para evitar nulls en la vista
            if (EsPersonal())
            {
                var clientes = await _reservas.ClientesActivosAsync();
                ViewBag.Clientes = clientes.Select(c => new SelectListItem($"{c.Nombre} ({c.Email})", c.Id.ToString())).ToList();
            }
            else
            {
                ViewBag.Clientes = new List<SelectListItem>();
            }

            ViewBag.EsPersonal = EsPersonal();
            ViewBag.Vehiculos = await _reservas.VehiculosDisponiblesAsync();
        }

        // Habilitado para todo usuario autenticado (incluye rol Cliente al reservar desde el catálogo)
        [HttpGet]
        public async Task<IActionResult> Crear(int? vehiculoId)
        {
            await CargarListasCrearAsync();
            return View(new ReservaCrearDto
            {
                // Si el usuario es Cliente, se preasigna automáticamente su propio ID
                ClienteId = User.IsInRole(RolesSistema.Cliente) ? IdActual() : null,
                VehiculoId = vehiculoId,
                FechaLimite = DateTime.Today.AddDays(7)
            });
        }

        // Habilitado para todo usuario autenticado; fuerza el ClienteId del usuario actual si es Cliente
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Crear(ReservaCrearDto dto)
        {
            // Los errores de enlace (texto en el monto, por ejemplo) se reemplazan por los del servicio
            ModelState.Clear();

            // Seguridad: evita que un Cliente suplante o envíe el ID de otro usuario
            if (User.IsInRole(RolesSistema.Cliente))
            {
                dto.ClienteId = IdActual();
            }

            var resultado = await _reservas.CrearAsync(dto);
            if (!resultado.Exito)
            {
                foreach (var e in resultado.Errores) ModelState.AddModelError(e.Campo, e.Mensaje);
                await CargarListasCrearAsync();
                return View(dto);
            }

            TempData["Exito"] = "Reserva creada. La unidad quedó como Reservada.";
            return RedirectToAction(nameof(Detalles), new { id = resultado.ReservaId });
        }

        // ---------- HU-27: extender plazo o cambiar estado ----------

        [Authorize(Roles = "Admin,Dependiente")]
        [HttpGet]
        public async Task<IActionResult> Editar(int? id)
        {
            if (id == null) return NotFound();
            var reserva = await _reservas.ObtenerAsync(id.Value);
            if (reserva == null) return NotFound();

            if (!EstadosReserva.EsVigente(reserva.EstadoReserva))
            {
                TempData["Error"] = $"Una reserva {reserva.EstadoReserva.ToLower()} ya no se puede modificar.";
                return RedirectToAction(nameof(Detalles), new { id });
            }
            return View(reserva);
        }

        [Authorize(Roles = "Admin,Dependiente")]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Editar(int id, DateTime? fechaLimite, string? estado)
        {
            var resultado = await _reservas.EditarAsync(id, fechaLimite, estado);
            if (!resultado.Exito)
            {
                var reserva = await _reservas.ObtenerAsync(id);
                if (reserva == null) return NotFound();

                ModelState.AddModelError(resultado.Campo ?? string.Empty, resultado.Mensaje ?? "No se pudo actualizar la reserva.");
                ViewBag.FechaIngresada = fechaLimite;
                ViewBag.EstadoIngresado = estado;
                return View(reserva);
            }

            TempData["Exito"] = resultado.Mensaje;
            return RedirectToAction(nameof(Index));
        }

        // ---------- HU-28: cancelar y vencer ----------

        [Authorize(Roles = "Admin,Dependiente")]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Cancelar(int id)
        {
            var resultado = await _reservas.CancelarAsync(id);
            if (resultado.Exito) TempData["Exito"] = resultado.Mensaje;
            else TempData["Error"] = resultado.Mensaje;
            return RedirectToAction(nameof(Detalles), new { id });
        }

        // Ejecuta a mano el mismo proceso que corre solo cada 5 minutos
        [Authorize(Roles = "Admin,Dependiente")]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ActualizarVencidas()
        {
            var cantidad = await _reservas.VencerVencidasAsync();
            TempData["Exito"] = cantidad == 0
                ? "No hay reservas vencidas por actualizar."
                : $"Se marcaron {cantidad} reserva(s) como vencidas y sus unidades volvieron a Disponible.";
            return RedirectToAction(nameof(Index));
        }

        // ---------- HU-29: concretar venta ----------

        [Authorize(Roles = "Admin,Dependiente")]
        [HttpGet]
        public async Task<IActionResult> Concretar(int? id)
        {
            if (id == null) return NotFound();
            var reserva = await _reservas.ObtenerAsync(id.Value);
            if (reserva == null) return NotFound();

            if (!EstadosReserva.EsVigente(reserva.EstadoReserva))
            {
                TempData["Error"] = $"Una reserva {reserva.EstadoReserva.ToLower()} no se puede concretar.";
                return RedirectToAction(nameof(Detalles), new { id });
            }

            ViewBag.Metodos = MetodosPago.Todos;
            return View(reserva);
        }

        [Authorize(Roles = "Admin,Dependiente")]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Concretar(int id, string? metodoPago)
        {
            var resultado = await _reservas.ConcretarAsync(id, metodoPago, IdActual());
            if (!resultado.Exito)
            {
                var reserva = await _reservas.ObtenerAsync(id);
                if (reserva == null) return NotFound();

                foreach (var e in resultado.Errores) ModelState.AddModelError(e.Campo, e.Mensaje);
                ViewBag.Metodos = MetodosPago.Todos;
                ViewBag.MetodoIngresado = metodoPago;
                return View(reserva);
            }

            TempData["Exito"] = "Venta concretada desde la reserva. La unidad quedó como Vendida.";
            return RedirectToAction("Detalles", "Ventas", new { id = resultado.VentaId });
        }
    }
}