using System.Data;
using Dapper;
using Microsoft.Data.SqlClient;
using Turnos.Api.Datos;
using Turnos.Api.Dominio;

namespace Turnos.Api.Endpoints;

public static class TurnosEndpoints
{
    private const string Columnas = "Id, ProfesionalId, PacienteId, Inicio, Fin, Estado, CanceladoEn";

    public static void MapTurnos(this IEndpointRouteBuilder app)
    {
        var grupo = app.MapGroup("/turnos").WithTags("Turnos");

        grupo.MapPost("/", async (NuevaReserva? pedido, Conexiones db, Reloj reloj, CancellationToken ct) =>
        {
            var errores = Validaciones.ValidarReserva(pedido);
            if (errores.Count > 0)
            {
                return Results.ValidationProblem(errores);
            }

            var parametros = new DynamicParameters();
            parametros.Add("ProfesionalId", pedido!.ProfesionalId);
            parametros.Add("PacienteId", pedido.PacienteId);
            parametros.Add("Inicio", pedido.Inicio, DbType.DateTime2);
            parametros.Add("Ahora", reloj.AhoraLocal(), DbType.DateTime2);
            parametros.Add("TurnoId", dbType: DbType.Int32, direction: ParameterDirection.Output);

            await using var conexion = await db.AbrirAsync(ct);
            try
            {
                await conexion.ExecuteAsync(new CommandDefinition(
                    "dbo.ReservarTurno", parametros, commandType: CommandType.StoredProcedure, cancellationToken: ct));
            }
            catch (SqlException ex) when (ErroresDeNegocio.EsDeNegocio(ex))
            {
                return ErroresDeNegocio.ComoRespuesta(ex);
            }
            catch (SqlException ex) when (ErroresDeNegocio.EsDuplicado(ex))
            {
                // El índice único filtrado atajó una carrera que el procedimiento no vio.
                return ErroresDeNegocio.Problema(StatusCodes.Status409Conflict, "PROFESIONAL_OCUPADO", "El profesional ya tiene un turno en ese horario.");
            }

            var turno = await BuscarAsync(conexion, parametros.Get<int>("TurnoId"), ct);
            return Results.Created($"/turnos/{turno!.Id}", turno);
        })
        .WithSummary("Reserva un turno. La hora va en hora local del consultorio.");

        grupo.MapGet("/{id:int}", async (int id, Conexiones db, CancellationToken ct) =>
        {
            await using var conexion = await db.AbrirAsync(ct);
            var turno = await BuscarAsync(conexion, id, ct);
            return turno is null
                ? ErroresDeNegocio.Problema(StatusCodes.Status404NotFound, "TURNO_INEXISTENTE", "El turno no existe.")
                : Results.Ok(turno);
        })
        .WithSummary("Devuelve un turno.");

        grupo.MapGet("/", async (int? profesionalId, DateOnly? fecha, Conexiones db, CancellationToken ct) =>
        {
            if (profesionalId is null || fecha is null)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["agenda"] = ["Indicá profesionalId y fecha: /turnos?profesionalId=1&fecha=2027-03-15"],
                });
            }

            var desde = fecha.Value.ToDateTime(TimeOnly.MinValue);
            await using var conexion = await db.AbrirAsync(ct);
            var turnos = await conexion.QueryAsync<Turno>(new CommandDefinition(
                $"""
                SELECT {Columnas}
                FROM dbo.Turnos
                WHERE ProfesionalId = @profesionalId AND Inicio >= @desde AND Inicio < @hasta
                ORDER BY Inicio
                """,
                new { profesionalId, desde, hasta = desde.AddDays(1) },
                cancellationToken: ct));
            return Results.Ok(turnos);
        })
        .WithSummary("Agenda de un profesional en un día (incluye cancelados).");

        grupo.MapPost("/{id:int}/cancelacion", async (int id, Conexiones db, Reloj reloj, CancellationToken ct) =>
        {
            await using var conexion = await db.AbrirAsync(ct);
            try
            {
                await conexion.ExecuteAsync(new CommandDefinition(
                    "dbo.CancelarTurno",
                    new { TurnoId = id, Ahora = reloj.AhoraLocal() },
                    commandType: CommandType.StoredProcedure,
                    cancellationToken: ct));
            }
            catch (SqlException ex) when (ErroresDeNegocio.EsDeNegocio(ex))
            {
                return ErroresDeNegocio.ComoRespuesta(ex);
            }

            return Results.Ok(await BuscarAsync(conexion, id, ct));
        })
        .WithSummary("Cancela un turno con al menos 2 horas de anticipación.");
    }

    private static Task<Turno?> BuscarAsync(SqlConnection conexion, int id, CancellationToken ct) =>
        conexion.QuerySingleOrDefaultAsync<Turno>(new CommandDefinition(
            $"SELECT {Columnas} FROM dbo.Turnos WHERE Id = @id",
            new { id },
            cancellationToken: ct));
}
