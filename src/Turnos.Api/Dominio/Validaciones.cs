using System.Text.RegularExpressions;

namespace Turnos.Api.Dominio;

/// <summary>
/// Validaciones de forma (lo que se puede chequear sin ir a la base).
/// Las reglas que dependen de datos guardados viven en los stored procedures.
/// Devuelven el formato de errores de ValidationProblemDetails.
/// </summary>
public static partial class Validaciones
{
    [GeneratedRegex(@"^\d{7,8}$")]
    private static partial Regex DniRegex();

    // Simple a propósito: el objetivo es atajar errores de tipeo, no validar RFC 5322.
    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$")]
    private static partial Regex EmailRegex();

    public static Dictionary<string, string[]> ValidarPaciente(NuevoPaciente? paciente)
    {
        var errores = new Dictionary<string, string[]>();
        if (paciente is null)
        {
            errores["body"] = ["Falta el cuerpo del pedido."];
            return errores;
        }

        if (string.IsNullOrWhiteSpace(paciente.Dni))
        {
            errores["dni"] = ["El DNI es obligatorio."];
        }
        else if (!DniRegex().IsMatch(paciente.Dni))
        {
            errores["dni"] = ["El DNI tiene que tener 7 u 8 dígitos, sin puntos."];
        }

        var nombre = paciente.Nombre?.Trim();
        if (string.IsNullOrEmpty(nombre))
        {
            errores["nombre"] = ["El nombre es obligatorio."];
        }
        else if (nombre.Length is < 2 or > 120)
        {
            errores["nombre"] = ["El nombre tiene que tener entre 2 y 120 caracteres."];
        }

        if (paciente.Email is not null && (paciente.Email.Length > 254 || !EmailRegex().IsMatch(paciente.Email)))
        {
            errores["email"] = ["El email no tiene un formato válido."];
        }

        return errores;
    }

    public static Dictionary<string, string[]> ValidarReserva(NuevaReserva? reserva)
    {
        var errores = new Dictionary<string, string[]>();
        if (reserva is null)
        {
            errores["body"] = ["Falta el cuerpo del pedido."];
            return errores;
        }

        if (reserva.ProfesionalId is null or <= 0)
        {
            errores["profesionalId"] = ["Indicá un profesional válido."];
        }

        if (reserva.PacienteId is null or <= 0)
        {
            errores["pacienteId"] = ["Indicá un paciente válido."];
        }

        if (reserva.Inicio is null)
        {
            errores["inicio"] = ["Indicá la fecha y hora del turno."];
        }
        else if (reserva.Inicio.Value.Kind == DateTimeKind.Utc)
        {
            errores["inicio"] = ["Mandá la hora local del consultorio, sin zona horaria (por ejemplo 2027-03-15T10:30:00)."];
        }
        else if (reserva.Inicio.Value.Second != 0 || reserva.Inicio.Value.Millisecond != 0)
        {
            errores["inicio"] = ["Los turnos empiezan en minutos exactos, sin segundos."];
        }

        return errores;
    }

    public static string NormalizarNombre(string nombre) => Regex.Replace(nombre.Trim(), @"\s+", " ");
}
