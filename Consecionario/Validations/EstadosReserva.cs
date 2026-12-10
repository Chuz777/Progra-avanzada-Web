namespace ConcesionarioN.Validations
{
    // HU-26/CA-01: estados posibles de una reserva
    public static class EstadosReserva
    {
        public const string Activa = "Activa";
        public const string EnProceso = "En proceso";
        public const string Vencida = "Vencida";
        public const string Cancelada = "Cancelada";
        public const string Concretada = "Concretada";

        public static readonly string[] Todos = { Activa, EnProceso, Vencida, Cancelada, Concretada };

        // Estados que el Dependiente puede elegir al actualizar (HU-27)
        public static readonly string[] Editables = { Activa, EnProceso };

        public static bool EsVigente(string estado) => estado == Activa || estado == EnProceso;
    }
}
