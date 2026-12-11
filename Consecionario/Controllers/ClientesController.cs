using ConcesionarioN.Data.Context;
using ConcesionarioN.Models;
using ConcesionarioN.Validations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ConcesionarioN.Controllers
{
    public class ClienteRapidoDto
    {
        public string Nombre { get; set; } = string.Empty;
        public string? Cedula { get; set; }
        public string Email { get; set; } = string.Empty;
        public string? Telefono { get; set; }
    }

    // Permite a Admin y Dependiente registrar clientes de facturación sin contraseña
    [Authorize(Roles = $"{RolesSistema.Admin},{RolesSistema.Dependiente}")]
    public class ClientesController : Controller
    {
        private readonly ConcesionarioNDbContext _context;

        public ClientesController(ConcesionarioNDbContext context)
        {
            _context = context;
        }

        [HttpGet]
        public IActionResult Crear(string? returnUrl = null)
        {
            ViewBag.ReturnUrl = returnUrl;
            return View(new ClienteRapidoDto());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Crear(ClienteRapidoDto dto, string? returnUrl = null)
        {
            ViewBag.ReturnUrl = returnUrl;

            dto.Nombre = dto.Nombre?.Trim() ?? string.Empty;
            dto.Cedula = string.IsNullOrWhiteSpace(dto.Cedula) ? null : dto.Cedula.Trim();
            dto.Email = dto.Email?.Trim() ?? string.Empty;
            dto.Telefono = string.IsNullOrWhiteSpace(dto.Telefono) ? null : dto.Telefono.Trim();

            if (string.IsNullOrWhiteSpace(dto.Nombre))
                ModelState.AddModelError(nameof(dto.Nombre), "El nombre completo es obligatorio.");

            if (string.IsNullOrWhiteSpace(dto.Cedula))
                ModelState.AddModelError(nameof(dto.Cedula), "La cédula es obligatoria para facturación.");

            if (string.IsNullOrWhiteSpace(dto.Email))
                ModelState.AddModelError(nameof(dto.Email), "El correo electrónico es obligatorio.");
            else if (await _context.Usuarios.AnyAsync(u => u.Email.ToLower() == dto.Email.ToLower()))
                ModelState.AddModelError(nameof(dto.Email), "Ya existe un usuario o cliente con ese correo electrónico.");

            if (!ModelState.IsValid)
                return View(dto);

            // Se asigna directamente a Usuario.Cedula y se genera un hash interno sin contraseña requerida
            var cliente = new Usuario
            {
                Nombre = dto.Nombre,
                Cedula = dto.Cedula,
                Email = dto.Email,
                Telefono = dto.Telefono,
                Rol = RolesSistema.Cliente,
                Activo = true,
                PasswordHash = Guid.NewGuid().ToString("N")
            };

            _context.Usuarios.Add(cliente);
            await _context.SaveChangesAsync();

            TempData["Exito"] = $"Cliente '{cliente.Nombre}' registrado correctamente.";

            if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
                return Redirect(returnUrl);

            return RedirectToAction("CrearUnidad", "Ventas");
        }
    }
}