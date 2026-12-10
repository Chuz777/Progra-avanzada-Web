using System.Globalization;
using ConcesionarioN.Data.Context;
using ConcesionarioN.DTOs;
using ConcesionarioN.Models;
using ConcesionarioN.Validations;
using Microsoft.EntityFrameworkCore;

namespace ConcesionarioN.Services
{
    public class ReservaService : IReservaService
    {
        private static readonly CultureInfo Dolares = new("en-US");

        private readonly ConcesionarioNDbContext _context;

        public ReservaService(ConcesionarioNDbContext context)
        {
            _context = context;
        }

        // ---------- Datos para los formularios ----------

        public Task<List<Usuario>> ClientesActivosAsync() =>
            _context.Usuarios.AsNoTracking()
                .Where(u => u.Rol == RolesSistema.Cliente && u.Activo)
                .OrderBy(u => u.Nombre)
                .ToListAsync();

        public Task<List<Vehiculo>> VehiculosDisponiblesAsync() =>
            _context.Vehiculos.AsNoTracking()
                .Where(v => v.Estado == "Disponible")
                .OrderBy(v => v.Marca).ThenBy(v => v.Modelo)
                .ToListAsync();

        // ---------- HU-28/CA-02: vencimiento automático ----------

        public async Task<int> VencerVencidasAsync()
        {
            var hoy = DateTime.Today;
            var vencidas = await _context.Reservas
                .Include(r => r.Vehiculo)
                .Where(r => (r.EstadoReserva == EstadosReserva.Activa || r.EstadoReserva == EstadosReserva.EnProceso)
                            && r.FechaLimiteFinanciamiento < hoy)
                .ToListAsync();

            if (vencidas.Count == 0) return 0;

            foreach (var reserva in vencidas)
            {
                reserva.EstadoReserva = EstadosReserva.Vencida;
                await LiberarUnidadAsync(reserva);
            }

            await _context.SaveChangesAsync();
            return vencidas.Count;
        }

        // La unidad vuelve a Disponible solo si estaba Reservada y ninguna otra reserva vigente la retiene
        private async Task LiberarUnidadAsync(Reserva reserva)
        {
            var vehiculo = reserva.Vehiculo ?? await _context.Vehiculos.FirstOrDefaultAsync(v => v.Id == reserva.VehiculoId);
            if (vehiculo == null || vehiculo.Estado != "Reservado") return;

            var otraVigente = await _context.Reservas.AnyAsync(r =>
                r.VehiculoId == reserva.VehiculoId
                && r.Id != reserva.Id
                && (r.EstadoReserva == EstadosReserva.Activa || r.EstadoReserva == EstadosReserva.EnProceso));

            if (!otraVigente) vehiculo.Estado = "Disponible";
        }

        // ---------- HU-25: crear reserva ----------

        public async Task<ResultadoReserva> CrearAsync(ReservaCrearDto dto)
        {
            await VencerVencidasAsync();

            var errores = new List<ErrorCampo>();

            var cliente = dto.ClienteId.HasValue
                ? await _context.Usuarios.FirstOrDefaultAsync(u => u.Id == dto.ClienteId && u.Rol == RolesSistema.Cliente && u.Activo)
                : null;
            if (cliente == null) errores.Add(new ErrorCampo(nameof(dto.ClienteId), "Seleccione un cliente registrado."));

            Vehiculo? vehiculo = null;
            if (!dto.VehiculoId.HasValue)
            {
                errores.Add(new ErrorCampo(nameof(dto.VehiculoId), "Seleccione una unidad."));
            }
            else
            {
                vehiculo = await _context.Vehiculos.FirstOrDefaultAsync(v => v.Id == dto.VehiculoId);
                if (vehiculo == null)
                {
                    errores.Add(new ErrorCampo(nameof(dto.VehiculoId), "La unidad seleccionada no existe."));
                }
                else if (vehiculo.Estado != "Disponible")
                {
                    // HU-25/CA-02: solo se reservan unidades disponibles
                    errores.Add(new ErrorCampo(nameof(dto.VehiculoId), $"La unidad no está disponible para reservar (estado actual: {vehiculo.Estado})."));
                }
                else if (await _context.Reservas.AnyAsync(r => r.VehiculoId == vehiculo.Id
                         && (r.EstadoReserva == EstadosReserva.Activa || r.EstadoReserva == EstadosReserva.EnProceso)))
                {
                    errores.Add(new ErrorCampo(nameof(dto.VehiculoId), "La unidad ya tiene una reserva vigente."));
                }
            }

            // HU-25/CA-02: el apartado debe ser mayor que 0 y no superar el precio
            if (!dto.MontoApartado.HasValue || dto.MontoApartado.Value <= 0)
            {
                errores.Add(new ErrorCampo(nameof(dto.MontoApartado), "El monto del apartado debe ser mayor que cero."));
            }
            else if (vehiculo != null && dto.MontoApartado.Value > vehiculo.Precio)
            {
                errores.Add(new ErrorCampo(nameof(dto.MontoApartado),
                    $"El monto del apartado no puede ser mayor al precio de la unidad ({vehiculo.Precio.ToString("C2", Dolares)})."));
            }

            if (!dto.FechaLimite.HasValue)
                errores.Add(new ErrorCampo(nameof(dto.FechaLimite), "La fecha límite es obligatoria."));
            else if (dto.FechaLimite.Value.Date < DateTime.Today)
                errores.Add(new ErrorCampo(nameof(dto.FechaLimite), "La fecha límite no puede ser anterior a hoy."));

            if (errores.Count > 0) return new ResultadoReserva { Errores = errores };

            // HU-25/CA-01: queda Activa y la unidad pasa a Reservado
            var reserva = new Reserva
            {
                VehiculoId = vehiculo!.Id,
                ClienteId = cliente!.Id,
                ClienteNombre = cliente.Nombre,
                MontoAdelanto = dto.MontoApartado!.Value,
                EstadoReserva = EstadosReserva.Activa,
                FechaReserva = DateTime.Now,
                FechaLimiteFinanciamiento = dto.FechaLimite!.Value.Date
            };
            vehiculo.Estado = "Reservado";

            _context.Reservas.Add(reserva);
            await _context.SaveChangesAsync();
            return new ResultadoReserva { ReservaId = reserva.Id };
        }

        // ---------- HU-26: consultar ----------

        public async Task<List<Reserva>> ListarAsync(FiltroReservasDto filtro, int? soloClienteId)
        {
            await VencerVencidasAsync();

            var consulta = _context.Reservas.AsNoTracking().Include(r => r.Vehiculo).AsQueryable();

            // HU-26/CA-02: el Cliente solo ve sus reservas
            if (soloClienteId.HasValue)
            {
                consulta = consulta.Where(r => r.ClienteId == soloClienteId.Value);
            }
            else if (!string.IsNullOrWhiteSpace(filtro.Cliente))
            {
                var texto = filtro.Cliente.Trim();
                consulta = consulta.Where(r => r.ClienteNombre.Contains(texto));
            }

            if (!string.IsNullOrWhiteSpace(filtro.Estado))
                consulta = consulta.Where(r => r.EstadoReserva == filtro.Estado);

            return await consulta.OrderByDescending(r => r.FechaReserva).ToListAsync();
        }

        public async Task<Reserva?> ObtenerAsync(int id)
        {
            await VencerVencidasAsync();
            return await _context.Reservas.AsNoTracking()
                .Include(r => r.Vehiculo)
                .FirstOrDefaultAsync(r => r.Id == id);
        }

        public async Task<int?> VentaIdDeReservaAsync(int reservaId) =>
            await _context.Ventas.AsNoTracking()
                .Where(v => v.ReservaId == reservaId)
                .Select(v => (int?)v.Id)
                .FirstOrDefaultAsync();

        // ---------- HU-27: extender plazo o cambiar estado ----------

        public async Task<ResultadoOperacion> EditarAsync(int id, DateTime? fechaLimite, string? estado)
        {
            await VencerVencidasAsync();

            var reserva = await _context.Reservas.FirstOrDefaultAsync(r => r.Id == id);
            if (reserva == null) return ResultadoOperacion.Error("La reserva no existe.");

            if (!EstadosReserva.EsVigente(reserva.EstadoReserva))
                return ResultadoOperacion.Error($"Una reserva {reserva.EstadoReserva.ToLower()} ya no se puede modificar.");

            if (!fechaLimite.HasValue)
                return ResultadoOperacion.Error("La fecha límite es obligatoria.", "FechaLimite");

            // HU-27/CA-02: no se acepta una fecha anterior a hoy; la fecha previa se conserva
            if (fechaLimite.Value.Date < DateTime.Today)
                return ResultadoOperacion.Error("La fecha límite no puede ser anterior a hoy.", "FechaLimite");

            if (estado == null || !EstadosReserva.Editables.Contains(estado))
                return ResultadoOperacion.Error("Seleccione un estado válido.", "Estado");

            // HU-27/CA-01
            reserva.FechaLimiteFinanciamiento = fechaLimite.Value.Date;
            reserva.EstadoReserva = estado;
            await _context.SaveChangesAsync();
            return ResultadoOperacion.Ok("Reserva actualizada.");
        }

        // ---------- HU-28/CA-01: cancelar ----------

        public async Task<ResultadoOperacion> CancelarAsync(int id)
        {
            await VencerVencidasAsync();

            var reserva = await _context.Reservas.Include(r => r.Vehiculo).FirstOrDefaultAsync(r => r.Id == id);
            if (reserva == null) return ResultadoOperacion.Error("La reserva no existe.");

            if (!EstadosReserva.EsVigente(reserva.EstadoReserva))
                return ResultadoOperacion.Error($"Una reserva {reserva.EstadoReserva.ToLower()} no se puede cancelar.");

            reserva.EstadoReserva = EstadosReserva.Cancelada;
            await LiberarUnidadAsync(reserva);
            await _context.SaveChangesAsync();
            return ResultadoOperacion.Ok("Reserva cancelada. La unidad volvió a Disponible.");
        }

        // ---------- HU-29: concretar venta ----------

        public async Task<ResultadoVenta> ConcretarAsync(int id, string? metodoPago, int vendedorId)
        {
            await VencerVencidasAsync();

            var reserva = await _context.Reservas.Include(r => r.Vehiculo).FirstOrDefaultAsync(r => r.Id == id);
            if (reserva == null) return ResultadoVenta.Fallo(string.Empty, "La reserva no existe.");

            if (!EstadosReserva.EsVigente(reserva.EstadoReserva))
                return ResultadoVenta.Fallo(string.Empty, $"Una reserva {reserva.EstadoReserva.ToLower()} no se puede concretar.");

            if (string.IsNullOrEmpty(metodoPago) || !MetodosPago.Todos.Contains(metodoPago))
                return ResultadoVenta.Fallo("metodoPago", "Seleccione el método de pago.");

            var vehiculo = reserva.Vehiculo;
            if (vehiculo == null) return ResultadoVenta.Fallo(string.Empty, "La unidad de la reserva no existe.");

            if (vehiculo.Estado != "Reservado")
                return ResultadoVenta.Fallo(string.Empty, $"La unidad no está reservada (estado actual: {vehiculo.Estado}).");

            // HU-29/CA-01: saldo pendiente = precio - apartado
            var saldo = Math.Max(0, vehiculo.Precio - reserva.MontoAdelanto);

            var venta = new Venta
            {
                FechaVenta = DateTime.Now,
                Tipo = "Vehiculo",
                ClienteId = reserva.ClienteId,
                ClienteNombre = reserva.ClienteNombre,
                VendedorId = vendedorId,
                VehiculoId = vehiculo.Id,
                Descripcion = $"{vehiculo.Marca} {vehiculo.Modelo} {vehiculo.Anio}" + (string.IsNullOrEmpty(vehiculo.Placa) ? "" : $" ({vehiculo.Placa})"),
                MetodoPago = metodoPago,
                Notas = $"Venta concretada desde la reserva #{reserva.Id}.",
                TotalVenta = vehiculo.Precio,
                MontoApartado = reserva.MontoAdelanto,
                SaldoPendiente = saldo,
                ReservaId = reserva.Id
            };

            vehiculo.Estado = "Vendido";
            reserva.EstadoReserva = EstadosReserva.Concretada;

            _context.Ventas.Add(venta);
            await _context.SaveChangesAsync();
            return new ResultadoVenta { VentaId = venta.Id };
        }
    }
}
