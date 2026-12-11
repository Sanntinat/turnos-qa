using Microsoft.Data.SqlClient;

namespace Turnos.Api.Dominio;

/// <summary>
/// Traduce los THROW de los stored procedures a respuestas HTTP con un
/// código estable, que es lo que miran los tests de Postman.
/// </summary>
public static class ErroresDeNegocio
{
    private static readonly Dictionary<int, (int Status, string Codigo)> Mapa = new()
    {
        [50001] = (StatusCodes.Status422UnprocessableEntity, "PROFESIONAL_NO_DISPONIBLE"),
        [50002] = (StatusCodes.Status422UnprocessableEntity, "TURNO_EN_EL_PASADO"),
        [50003] = (StatusCodes.Status422UnprocessableEntity, "FUERA_DE_HORARIO"),
        [50004] = (StatusCodes.Status409Conflict, "PROFESIONAL_OCUPADO"),
        [50005] = (StatusCodes.Status409Conflict, "PACIENTE_OCUPADO"),
        [50006] = (StatusCodes.Status422UnprocessableEntity, "PACIENTE_INEXISTENTE"),
        [50007] = (StatusCodes.Status422UnprocessableEntity, "FUERA_DE_GRILLA"),
        [50010] = (StatusCodes.Status404NotFound, "TURNO_INEXISTENTE"),
        [50011] = (StatusCodes.Status409Conflict, "TURNO_NO_CANCELABLE"),
        [50012] = (StatusCodes.Status422UnprocessableEntity, "CANCELACION_TARDIA"),
    };

    public static bool EsDeNegocio(SqlException ex) => Mapa.ContainsKey(ex.Number);

    public static IResult ComoRespuesta(SqlException ex)
    {
        var (status, codigo) = Mapa[ex.Number];
        return Problema(status, codigo, ex.Message);
    }

    public static IResult Problema(int status, string codigo, string detalle) =>
        Results.Problem(
            statusCode: status,
            title: codigo,
            detail: detalle,
            extensions: new Dictionary<string, object?> { ["codigo"] = codigo });

    /// <summary>2627 = violación de UNIQUE constraint, 2601 = de índice único.</summary>
    public static bool EsDuplicado(SqlException ex) => ex.Number is 2627 or 2601;
}
