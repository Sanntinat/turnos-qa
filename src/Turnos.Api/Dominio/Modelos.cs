namespace Turnos.Api.Dominio;

public sealed record Profesional(int Id, string Nombre, string Especialidad, int DuracionTurnoMin, bool Activo);

public sealed record Paciente(int Id, string Dni, string Nombre, string? Email, DateTime CreadoEn);

public sealed record Turno(
    int Id,
    int ProfesionalId,
    int PacienteId,
    DateTime Inicio,
    DateTime Fin,
    string Estado,
    DateTime? CanceladoEn);

public sealed record HorarioLibre(DateTime Inicio, DateTime Fin);

public sealed record NuevoPaciente(string? Dni, string? Nombre, string? Email);

public sealed record NuevaReserva(int? ProfesionalId, int? PacienteId, DateTime? Inicio);
