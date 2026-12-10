using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ConcesionarioN.Validations;

namespace ConcesionarioN.Models
{
    // Reserva de un vehículo a nombre de un cliente (HU-25 a HU-29)
    public class Reserva
    {
        [Key]
        public int Id { get; set; }

        [Required]
        public int VehiculoId { get; set; }
        public Vehiculo? Vehiculo { get; set; }

        // Cliente registrado (rol Cliente); nulo solo en reservas antiguas
        public int? ClienteId { get; set; }
        public Usuario? Cliente { get; set; }

        [Required]
        public string ClienteNombre { get; set; } = string.Empty;

        // Monto de apartado (HU-25)
        [Column(TypeName = "decimal(18,2)")]
        public decimal MontoAdelanto { get; set; }

        // Activa, En proceso, Vencida, Cancelada o Concretada
        public string EstadoReserva { get; set; } = EstadosReserva.Activa;

        public DateTime FechaReserva { get; set; } = DateTime.Now;

        // Plazo para cerrar la compra
        [Required]
        public DateTime FechaLimiteFinanciamiento { get; set; }

        // HU-26: días que le quedan a una reserva vigente 
        [NotMapped]
        public int? DiasRestantes =>
            EstadosReserva.EsVigente(EstadoReserva)
                ? (int)(FechaLimiteFinanciamiento.Date - DateTime.Today).TotalDays
                : null;
    }
}
