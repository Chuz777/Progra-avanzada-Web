using System.Security.Claims;
using ConcesionarioN.Data.Context;
using ConcesionarioN.DTOs;
using ConcesionarioN.Models;
using ConcesionarioN.Services;
using ConcesionarioN.Validations;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ConcesionarioN.Controllers
{
    [AllowAnonymous]
    public class AccountController : Controller
    {
        private const string EsquemaGoogleExterno = "ExternalGoogleCookie";
        private readonly IUsuarioService _usuarios;
        private readonly ConcesionarioNDbContext _context;
        private readonly PasswordHasher<Usuario> _hasher = new();

        public AccountController(IUsuarioService usuarios, ConcesionarioNDbContext context)
        {
            _usuarios = usuarios;
            _context = context;
        }

        // HU-01
        [HttpGet]
        public IActionResult Login(string? returnUrl = null, string? errorGoogle = null)
        {
            if (User.Identity?.IsAuthenticated == true)
                return RedirectToAction("Index", "Home");

            if (!string.IsNullOrEmpty(errorGoogle))
                TempData["Error"] = "Se canceló el inicio de sesión con Google.";

            ViewData["ReturnUrl"] = returnUrl;
            return View(new LoginDto());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(LoginDto dto, string? returnUrl = null)
        {
            ViewData["ReturnUrl"] = returnUrl;
            if (!ModelState.IsValid) return View(dto);

            var usuario = await _usuarios.AutenticarAsync(dto.Email, dto.Password);
            if (usuario == null)
            {
                ModelState.AddModelError(string.Empty, "Correo o contraseña incorrectos");
                dto.Password = string.Empty;
                return View(dto);
            }

            await IniciarSesionCookieAsync(usuario);

            if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
                return LocalRedirect(returnUrl);

            return RedirectToAction("Index", "Home");
        }

        [HttpGet]
        public IActionResult LoginGoogle(string? returnUrl = null)
        {
            var redirectUrl = Url.Action(nameof(GoogleCallback), "Account", new { returnUrl });
            var propiedades = new AuthenticationProperties { RedirectUri = redirectUrl };
            return Challenge(propiedades, GoogleDefaults.AuthenticationScheme);
        }

        [HttpGet]
        public async Task<IActionResult> GoogleCallback(string? returnUrl = null)
        {
            var resultadoExterno = await HttpContext.AuthenticateAsync(EsquemaGoogleExterno);
            if (!resultadoExterno.Succeeded || resultadoExterno.Principal == null)
            {
                TempData["Error"] = "No se pudo completar el inicio de sesión con Google.";
                return RedirectToAction(nameof(Login), new { returnUrl });
            }

            var email = resultadoExterno.Principal.FindFirstValue(ClaimTypes.Email)?.Trim().ToLowerInvariant();
            var nombre = resultadoExterno.Principal.FindFirstValue(ClaimTypes.Name)?.Trim();

            await HttpContext.SignOutAsync(EsquemaGoogleExterno);

            if (string.IsNullOrWhiteSpace(email))
            {
                TempData["Error"] = "La cuenta de Google no proporcionó un correo electrónico.";
                return RedirectToAction(nameof(Login), new { returnUrl });
            }

            var usuario = await _context.Usuarios.FirstOrDefaultAsync(u => u.Email.ToLower() == email);

            if (usuario != null)
            {
                if (!usuario.Activo)
                {
                    TempData["Error"] = "Correo o contraseña incorrectos";
                    return RedirectToAction(nameof(Login), new { returnUrl });
                }

                if (string.IsNullOrWhiteSpace(usuario.Cedula))
                {
                    TempData["GoogleEmail"] = usuario.Email;
                    TempData["GoogleNombre"] = usuario.Nombre;
                    TempData["GoogleTelefono"] = usuario.Telefono;
                    TempData["GoogleReturnUrl"] = returnUrl;
                    return RedirectToAction(nameof(CompletarGoogle));
                }

                await IniciarSesionCookieAsync(usuario);
                if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
                    return LocalRedirect(returnUrl);

                return RedirectToAction("Index", "Home");
            }

            TempData["GoogleEmail"] = email;
            TempData["GoogleNombre"] = string.IsNullOrWhiteSpace(nombre) ? email : nombre;
            TempData["GoogleReturnUrl"] = returnUrl;

            return RedirectToAction(nameof(CompletarGoogle));
        }

        [HttpGet]
        public IActionResult CompletarGoogle()
        {
            var email = TempData.Peek("GoogleEmail") as string;
            var nombre = TempData.Peek("GoogleNombre") as string;
            var telefono = TempData.Peek("GoogleTelefono") as string;

            if (string.IsNullOrWhiteSpace(email))
                return RedirectToAction(nameof(Login));

            return View(new RegistroDto
            {
                Email = email,
                Nombre = nombre ?? email,
                Telefono = telefono
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CompletarGoogle(RegistroDto dto)
        {
            var emailSesion = TempData["GoogleEmail"] as string;
            var returnUrl = TempData["GoogleReturnUrl"] as string;

            if (string.IsNullOrWhiteSpace(emailSesion))
                return RedirectToAction(nameof(Login));

            var correoNormalizado = emailSesion.Trim().ToLowerInvariant();
            dto.Email = correoNormalizado;
            dto.Nombre = dto.Nombre?.Trim() ?? string.Empty;
            dto.Cedula = dto.Cedula?.Trim() ?? string.Empty;
            dto.Telefono = string.IsNullOrWhiteSpace(dto.Telefono) ? null : dto.Telefono.Trim();

            if (string.IsNullOrWhiteSpace(dto.Nombre))
                ModelState.AddModelError(nameof(dto.Nombre), "El nombre es obligatorio.");

            if (string.IsNullOrWhiteSpace(dto.Cedula))
                ModelState.AddModelError(nameof(dto.Cedula), "La cédula es obligatoria.");

            if (string.IsNullOrWhiteSpace(dto.Password) || dto.Password.Length < 8 || !dto.Password.Any(char.IsDigit))
                ModelState.AddModelError(nameof(dto.Password), "La contraseña debe tener al menos 8 caracteres e incluir un número.");

            if (!ModelState.IsValid)
            {
                TempData["GoogleEmail"] = correoNormalizado;
                TempData["GoogleNombre"] = dto.Nombre;
                TempData["GoogleTelefono"] = dto.Telefono;
                TempData["GoogleReturnUrl"] = returnUrl;
                return View(dto);
            }

            var usuarioExistente = await _context.Usuarios.FirstOrDefaultAsync(u => u.Email.ToLower() == correoNormalizado);
            if (usuarioExistente != null)
            {
                usuarioExistente.Nombre = dto.Nombre;
                usuarioExistente.Cedula = dto.Cedula;
                usuarioExistente.Telefono = dto.Telefono;
                usuarioExistente.PasswordHash = _hasher.HashPassword(usuarioExistente, dto.Password!);
                await _context.SaveChangesAsync();
                await IniciarSesionCookieAsync(usuarioExistente);
            }
            else
            {
                var nuevoUsuario = new Usuario
                {
                    Nombre = dto.Nombre,
                    Email = correoNormalizado,
                    Cedula = dto.Cedula,
                    Telefono = dto.Telefono,
                    Rol = RolesSistema.Cliente,
                    Activo = true,
                    FechaCreacion = DateTime.Now
                };
                nuevoUsuario.PasswordHash = _hasher.HashPassword(nuevoUsuario, dto.Password!);
                _context.Usuarios.Add(nuevoUsuario);
                await _context.SaveChangesAsync();
                await IniciarSesionCookieAsync(nuevoUsuario);
            }

            if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
                return LocalRedirect(returnUrl);

            return RedirectToAction("Index", "Home");
        }

        private async Task IniciarSesionCookieAsync(Usuario usuario)
        {
            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, usuario.Id.ToString()),
                new(ClaimTypes.Name, usuario.Nombre),
                new(ClaimTypes.Email, usuario.Email),
                new(ClaimTypes.Role, usuario.Rol)
            };
            var identidad = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            await HttpContext.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                new ClaimsPrincipal(identidad));
        }

        // HU-02
        [HttpGet]
        public IActionResult Registro()
        {
            if (User.Identity?.IsAuthenticated == true)
                return RedirectToAction("Index", "Home");

            return View(new RegistroDto());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Registro(RegistroDto dto)
        {
            if (!ModelState.IsValid) return View(dto);

            var resultado = await _usuarios.RegistrarClienteAsync(dto);
            if (!resultado.Exito)
            {
                ModelState.AddModelError(resultado.Campo ?? string.Empty, resultado.Mensaje ?? "No se pudo crear la cuenta.");
                return View(dto);
            }

            TempData["Exito"] = resultado.Mensaje;
            return RedirectToAction(nameof(Login));
        }

        [Authorize]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return RedirectToAction(nameof(Login));
        }

        // HU-03/CA-02: mensaje "Acceso denegado"
        [HttpGet]
        public IActionResult AccessDenied()
        {
            Response.StatusCode = StatusCodes.Status403Forbidden;
            return View();
        }
    }
}