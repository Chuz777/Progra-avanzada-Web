using ConcesionarioN.DTOs;
using ConcesionarioN.Models;

namespace ConcesionarioN.Services
{
    public interface IReservaService
    {
        // Datos para los formularios
        Task<List<Usuario>> ClientesActivosAsync();
        Task<List<Vehiculo>> VehiculosDisponiblesAsync();

        // HU-28/CA-02: marca como Vencidas las reservas vigentes con plazo cumplido y libera sus unidades
        Task<int> VencerVencidasAsync();

        // HU-25
        Task<ResultadoReserva> CrearAsync(ReservaCrearDto dto);

        // HU-26: soloClienteId limita el listado a las reservas de ese cliente (HU-26/CA-02)
        Task<List<Reserva>> ListarAsync(FiltroReservasDto filtro, int? soloClienteId);
        Task<Reserva?> ObtenerAsync(int id);
        Task<int?> VentaIdDeReservaAsync(int reservaId);

        // HU-27
        Task<ResultadoOperacion> EditarAsync(int id, DateTime? fechaLimite, string? estado);

        // HU-28
        Task<ResultadoOperacion> CancelarAsync(int id);

        // HU-29
        Task<ResultadoVenta> ConcretarAsync(int id, string? metodoPago, int vendedorId);
    }
}
