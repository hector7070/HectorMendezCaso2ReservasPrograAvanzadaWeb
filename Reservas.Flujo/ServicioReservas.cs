using Reservas.Abstracciones;

namespace Reservas.Flujo;

public class ServicioReservas : IServicioReservas
{
    // Evita que dos peticiones simultáneas pasen la validación de traslape a la vez.
    private static readonly object _candadoCreacion = new();

    private readonly IRepositorioReservas _reservas;
    private readonly IRepositorioSalas _salas;
    private readonly TimeProvider _reloj;

    public ServicioReservas(IRepositorioReservas reservas, IRepositorioSalas salas, TimeProvider reloj)
    {
        _reservas = reservas;
        _salas = salas;
        _reloj = reloj;
    }

    public IReadOnlyList<Sala> ListarSalas() => _salas.ObtenerTodas();

    public Reserva Obtener(int id, string correoUsuario, bool esAdmin)
    {
        var reserva = _reservas.ObtenerPorId(id)
            ?? throw new NoEncontradoException("Reserva", id);

        if (!esAdmin && !string.Equals(reserva.UsuarioCorreo, correoUsuario, StringComparison.OrdinalIgnoreCase))
            throw new AccesoDenegadoException();

        return reserva;
    }

    public Reserva Crear(NuevaReservaDto dto, string correoUsuario)
    {
        if (string.IsNullOrWhiteSpace(correoUsuario))
            throw new ReglaNegocioException("No se pudo identificar al usuario.");

        var motivo = dto.Motivo?.Trim() ?? string.Empty;
        if (motivo.Length < 3 || motivo.Length > 200)
            throw new ReglaNegocioException("El motivo debe tener entre 3 y 200 caracteres.");

        var sala = _salas.ObtenerPorId(dto.SalaId)
            ?? throw new ReglaNegocioException("La sala seleccionada no existe.");

        if (!sala.Activa)
            throw new ReglaNegocioException("La sala no está disponible para reservas.");

        if (dto.Fin <= dto.Inicio)
            throw new ReglaNegocioException("La hora de fin debe ser posterior a la hora de inicio.");

        if (dto.Inicio < _reloj.GetLocalNow().DateTime)
            throw new ReglaNegocioException("No se puede reservar en una fecha u hora pasada.");

        lock (_candadoCreacion)
        {
            var traslapa = _reservas.ObtenerTodas().Any(r =>
                r.SalaId == dto.SalaId
                && r.Estado == EstadoReserva.Confirmada
                && dto.Inicio < r.Fin
                && dto.Fin > r.Inicio);

            if (traslapa)
                throw new ReglaNegocioException("La sala ya está reservada en ese horario.");

            var reserva = new Reserva
            {
                SalaId = dto.SalaId,
                UsuarioCorreo = correoUsuario,
                Inicio = dto.Inicio,
                Fin = dto.Fin,
                Motivo = motivo,
                Estado = EstadoReserva.Confirmada
            };
            _reservas.Agregar(reserva);
            return reserva;
        }
    }

    public void Cancelar(int id, string correoUsuario, bool esAdmin)
    {
        var reserva = Obtener(id, correoUsuario, esAdmin);
        reserva.Estado = EstadoReserva.Cancelada;
        _reservas.Actualizar(reserva);
    }

    public IReadOnlyList<Reserva> MisReservas(string correo) =>
        _reservas.ObtenerPorUsuario(correo).OrderBy(r => r.Inicio).ToList();

    public IReadOnlyList<Reserva> Todas() => _reservas.ObtenerTodas().OrderBy(r => r.Inicio).ToList();
}
