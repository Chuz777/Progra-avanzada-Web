using System.Security.Claims;
using System.Text.Json;
using ConcesionarioN.Data.Context;
using ConcesionarioN.DTOs;
using ConcesionarioN.Services;
using ConcesionarioN.Validations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ConcesionarioN.Controllers
{
    public class ItemCarrito
    {
        public int AccesorioId { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public string Categoria { get; set; } = string.Empty;
        public decimal Precio { get; set; }
        public int Cantidad { get; set; }
    }

    // Carrito de accesorios estilo tienda. Para comprar hay que tener cuenta (rol Cliente).
    public class CarritoController : Controller
    {
        private const string SessionKey = "CarritoAccesorios";
        private readonly ConcesionarioNDbContext _context;
        private readonly IVentaService _ventas;

        public CarritoController(ConcesionarioNDbContext context, IVentaService ventas)
        {
            _context = context;
            _ventas = ventas;
        }

        private List<ItemCarrito> ObtenerCarrito()
        {
            var json = HttpContext.Session.GetString(SessionKey);
            if (string.IsNullOrEmpty(json)) return new List<ItemCarrito>();
            return JsonSerializer.Deserialize<List<ItemCarrito>>(json) ?? new List<ItemCarrito>();
        }

        private void GuardarCarrito(List<ItemCarrito> items)
        {
            HttpContext.Session.SetString(SessionKey, JsonSerializer.Serialize(items));
        }

        private int IdActual() =>
            int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;

        private bool EsPersonal() => User.IsInRole(RolesSistema.Admin) || User.IsInRole(RolesSistema.Dependiente);

        // Sin sesión se manda al registro; el personal vende desde el módulo de Ventas
        private IActionResult? ExigirCuenta()
        {
            if (User.Identity?.IsAuthenticated != true)
            {
                TempData["Error"] = "Debes registrarte o iniciar sesión para comprar accesorios.";
                return RedirectToAction("Registro", "Account", new { returnUrl = Url.Action("Index", "Accesorios") });
            }

            if (EsPersonal())
            {
                TempData["Error"] = "El carrito es para clientes. Para vender accesorios usa Ventas → Vender accesorios.";
                return RedirectToAction("Index", "Accesorios");
            }

            return null;
        }

        [AllowAnonymous]
        public IActionResult Index()
        {
            var redir = ExigirCuenta();
            if (redir != null) return redir;

            ViewBag.Metodos = MetodosPago.Todos;
            return View(ObtenerCarrito());
        }

        [AllowAnonymous]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Agregar(int accesorioId, int cantidad = 1)
        {
            var redir = ExigirCuenta();
            if (redir != null) return redir;

            if (cantidad < 1) cantidad = 1;

            var accesorio = await _context.Accesorios.AsNoTracking().FirstOrDefaultAsync(a => a.Id == accesorioId);
            if (accesorio == null) return NotFound();

            if (accesorio.Stock <= 0)
            {
                TempData["Error"] = "Este accesorio no tiene stock disponible.";
                return RedirectToAction("Index", "Accesorios");
            }

            var carrito = ObtenerCarrito();
            var existente = carrito.FirstOrDefault(x => x.AccesorioId == accesorio.Id);
            var nuevaCantidad = (existente?.Cantidad ?? 0) + cantidad;

            if (nuevaCantidad > accesorio.Stock)
            {
                TempData["Error"] = $"Solo hay {accesorio.Stock} unidad(es) disponibles de {accesorio.Nombre}.";
                return RedirectToAction("Index", "Accesorios");
            }

            if (existente != null)
            {
                existente.Cantidad = nuevaCantidad;
            }
            else
            {
                carrito.Add(new ItemCarrito
                {
                    AccesorioId = accesorio.Id,
                    Nombre = accesorio.Nombre,
                    Categoria = accesorio.Categoria,
                    Precio = accesorio.Precio,
                    Cantidad = cantidad
                });
            }

            GuardarCarrito(carrito);
            TempData["Exito"] = $"Se agregó '{accesorio.Nombre}' al carrito.";
            return RedirectToAction(nameof(Index));
        }

        // Cambia la cantidad de un producto ya agregado
        [AllowAnonymous]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Actualizar(int accesorioId, int cantidad)
        {
            var redir = ExigirCuenta();
            if (redir != null) return redir;

            var carrito = ObtenerCarrito();
            var item = carrito.FirstOrDefault(x => x.AccesorioId == accesorioId);
            if (item == null) return RedirectToAction(nameof(Index));

            if (cantidad < 1)
            {
                TempData["Error"] = "La cantidad debe ser al menos 1. Usa el botón de la papelera para quitar el producto.";
                return RedirectToAction(nameof(Index));
            }

            var stock = await _context.Accesorios.AsNoTracking()
                .Where(a => a.Id == accesorioId).Select(a => (int?)a.Stock).FirstOrDefaultAsync();
            if (stock == null)
            {
                carrito.Remove(item);
                GuardarCarrito(carrito);
                TempData["Error"] = "El accesorio ya no existe y se quitó del carrito.";
                return RedirectToAction(nameof(Index));
            }

            if (cantidad > stock.Value)
            {
                TempData["Error"] = $"Solo hay {stock.Value} unidad(es) disponibles de {item.Nombre}.";
                return RedirectToAction(nameof(Index));
            }

            item.Cantidad = cantidad;
            GuardarCarrito(carrito);
            return RedirectToAction(nameof(Index));
        }

        [AllowAnonymous]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Quitar(int accesorioId)
        {
            var redir = ExigirCuenta();
            if (redir != null) return redir;

            var carrito = ObtenerCarrito();
            carrito.RemoveAll(x => x.AccesorioId == accesorioId);
            GuardarCarrito(carrito);
            TempData["Exito"] = "Producto eliminado del carrito.";
            return RedirectToAction(nameof(Index));
        }

        // La compra se registra como una venta (HU-14): descuenta stock y aparece en "Mis compras" y en el dashboard
        [AllowAnonymous]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> FinalizarCompra(string? metodoPago)
        {
            var redir = ExigirCuenta();
            if (redir != null) return redir;

            var carrito = ObtenerCarrito();
            if (!carrito.Any())
            {
                TempData["Error"] = "Tu carrito está vacío.";
                return RedirectToAction(nameof(Index));
            }

            var dto = new VentaAccesoriosDto
            {
                ClienteId = IdActual(),
                MetodoPago = metodoPago ?? string.Empty,
                Notas = "Compra en línea desde el carrito.",
                Lineas = carrito.Select(i => new LineaAccesorioDto { AccesorioId = i.AccesorioId, Cantidad = i.Cantidad }).ToList()
            };

            // Sin vendedor: la compra la hace el propio cliente
            var resultado = await _ventas.RegistrarAccesoriosAsync(dto, null);
            if (!resultado.Exito)
            {
                TempData["Error"] = string.Join(" ", resultado.Errores.Select(e => e.Mensaje).Distinct());
                return RedirectToAction(nameof(Index));
            }

            HttpContext.Session.Remove(SessionKey);
            TempData["Exito"] = "¡Compra realizada con éxito! Aquí está el detalle de tu compra.";
            return RedirectToAction("Detalles", "Ventas", new { id = resultado.VentaId });
        }
    }
}
