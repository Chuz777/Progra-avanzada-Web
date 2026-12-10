namespace ConcesionarioN.DTOs
{
    // HU-25: datos para crear una reserva
    public class ReservaCrearDto
    {
        public int? ClienteId { get; set; }
        public int? VehiculoId { get; set; }
        public decimal? MontoApartado { get; set; }
        public DateTime? FechaLimite { get; set; }
    }

    // HU-26: filtros del listado
    public class FiltroReservasDto
    {
        public string? Estado { get; set; }
        public string? Cliente { get; set; }
    }

    // Resultado de crear una reserva: errores por campo o el id creado
    public class ResultadoReserva
    {
        public bool Exito => Errores.Count == 0 && ReservaId.HasValue;
        public int? ReservaId { get; set; }
        public List<ErrorCampo> Errores { get; set; } = new();
    }
}
