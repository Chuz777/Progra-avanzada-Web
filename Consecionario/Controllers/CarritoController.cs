using System.Text.Json;
using ConcesionarioN.Data.Context;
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

    public class CarritoController : Controller
    {
        private const string SessionKey = "CarritoAccesorios";
        private readonly ConcesionarioNDbContext _context;

        public CarritoController(ConcesionarioNDbContext context)
        {
            _context = context;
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

        private IActionResult? ExigirCuenta()
        {
            if (User.Identity?.IsAuthenticated != true)
            {
                TempData["Error"] = "Debes registrarte o iniciar sesión para comprar accesorios.";
                return RedirectToAction("Registro", "Account", new { returnUrl = Url.Action("Index", "Accesorios") });
            }
            return null;
        }

        [AllowAnonymous]
        public IActionResult Index()
        {
            var redir = ExigirCuenta();
            if (redir != null) return redir;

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

        [AllowAnonymous]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> FinalizarCompra()
        {
            var redir = ExigirCuenta();
            if (redir != null) return redir;

            var carrito = ObtenerCarrito();
            if (!carrito.Any())
            {
                TempData["Error"] = "Tu carrito está vacío.";
                return RedirectToAction(nameof(Index));
            }

            foreach (var item in carrito)
            {
                var acc = await _context.Accesorios.FirstOrDefaultAsync(a => a.Id == item.AccesorioId);
                if (acc == null || acc.Stock < item.Cantidad)
                {
                    TempData["Error"] = $"Stock insuficiente para '{item.Nombre}'.";
                    return RedirectToAction(nameof(Index));
                }
                acc.Stock -= item.Cantidad;
            }

            await _context.SaveChangesAsync();
            HttpContext.Session.Remove(SessionKey);

            TempData["Exito"] = "¡Compra realizada con éxito!";
            return RedirectToAction("Index", "Accesorios");
        }
    }
}