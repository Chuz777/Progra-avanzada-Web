namespace ConcesionarioN.Services
{
    // HU-28/CA-02: las reservas vencidas se marcan solas, sin que nadie abra el listado
    public class VencimientoReservasHostedService : BackgroundService
    {
        private static readonly TimeSpan Intervalo = TimeSpan.FromMinutes(5);

        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<VencimientoReservasHostedService> _logger;

        public VencimientoReservasHostedService(IServiceScopeFactory scopeFactory, ILogger<VencimientoReservasHostedService> logger)
        {
            _scopeFactory = scopeFactory;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            // Espera inicial para que la migración y la carga de datos terminen primero
            try { await Task.Delay(TimeSpan.FromSeconds(20), stoppingToken); }
            catch (OperationCanceledException) { return; }

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    var reservas = scope.ServiceProvider.GetRequiredService<IReservaService>();
                    var cantidad = await reservas.VencerVencidasAsync();
                    if (cantidad > 0)
                        _logger.LogInformation("Se marcaron {Cantidad} reservas como vencidas.", cantidad);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "No se pudo actualizar las reservas vencidas.");
                }

                try { await Task.Delay(Intervalo, stoppingToken); }
                catch (OperationCanceledException) { return; }
            }
        }
    }
}
